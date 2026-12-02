using System.Text;
using Renci.SshNet;
using Renci.SshNet.Common;

namespace TermDeck.Core.Ssh;

public sealed record HostKeyCheck(
    string Host, int Port, string KeyType, string Fingerprint, HostKeyStatus Status, string? PreviousFingerprint);

public sealed class SshCredentials
{
    public string Username { get; init; } = "";
    public string? Password { get; init; }
    public string? PrivateKeyText { get; init; }
    public string? Passphrase { get; init; }
}

/// <summary>
/// One interactive SSH shell. Output is decoded as UTF-8 on a background thread and delivered
/// through <see cref="Output"/>; callers marshal to the UI thread themselves.
/// </summary>
public sealed class SshTerminalSession : IDisposable
{
    private readonly KnownHostsStore _knownHosts;
    private SshClient? _client;
    private ShellStream? _shell;
    private Thread? _reader;
    private volatile bool _disposed;
    private int _closedRaised;

    public SshTerminalSession(KnownHostsStore knownHosts) => _knownHosts = knownHosts;

    /// <summary>Decoded terminal output (raised on a background thread).</summary>
    public event Action<string>? Output;

    /// <summary>The connection ended. Argument is an error message, or null for a normal logout.</summary>
    public event Action<string?>? Closed;

    /// <summary>Asked when the server's key is new or changed. Return true to trust and continue.</summary>
    public Func<HostKeyCheck, bool>? ConfirmHostKey { get; set; }

    /// <summary>Asked for keyboard-interactive prompts other than the password (e.g. a one-time code).</summary>
    public Func<string, bool, string?>? KeyboardInteractivePrompt { get; set; }

    public bool IsConnected => _client?.IsConnected == true && _shell is not null;

    public async Task ConnectAsync(string host, int port, SshCredentials credentials, uint cols, uint rows,
        CancellationToken cancellationToken = default)
    {
        var info = SshConnectionFactory.CreateConnectionInfo(host, port, credentials, KeyboardInteractivePrompt);
        var client = new SshClient(info) { KeepAliveInterval = TimeSpan.FromSeconds(30) };
        SshConnectionFactory.AttachHostKeyCheck(client, _knownHosts, host, port, ConfirmHostKey);
        client.ErrorOccurred += (_, e) => RaiseClosed(e.Exception.Message);
        _client = client;

        await client.ConnectAsync(cancellationToken).ConfigureAwait(false);

        var modes = new Dictionary<TerminalModes, uint> { [TerminalModes.ECHO] = 1 };
        _shell = client.CreateShellStream("xterm-256color", cols, rows, 0, 0, 64 * 1024, modes);

        _reader = new Thread(ReadLoop) { IsBackground = true, Name = $"ssh-read {host}" };
        _reader.Start();
    }

    public void Write(string text) => Write(Encoding.UTF8.GetBytes(text));

    public void Write(byte[] bytes)
    {
        var shell = _shell;
        if (shell is null || _disposed) return;
        try
        {
            shell.Write(bytes, 0, bytes.Length);
            shell.Flush();
        }
        catch (Exception ex) when (ex is ObjectDisposedException or SshException or IOException)
        {
            RaiseClosed(ex.Message);
        }
    }

    public void Resize(uint cols, uint rows)
    {
        try
        {
            _shell?.ChangeWindowSize(cols, rows, 0, 0);
        }
        catch (Exception ex) when (ex is ObjectDisposedException or SshException or InvalidOperationException)
        {
            // Window size changes are best-effort.
        }
    }

    private void ReadLoop()
    {
        var decoder = Encoding.UTF8.GetDecoder();
        var bytes = new byte[32 * 1024];
        var chars = new char[Encoding.UTF8.GetMaxCharCount(bytes.Length)];
        try
        {
            while (!_disposed)
            {
                var shell = _shell;
                if (shell is null) break;
                var n = shell.Read(bytes, 0, bytes.Length);
                if (n <= 0) break;
                var count = decoder.GetChars(bytes, 0, n, chars, 0, flush: false);
                if (count > 0) Output?.Invoke(new string(chars, 0, count));
            }
            RaiseClosed(null);
        }
        catch (Exception ex) when (ex is ObjectDisposedException or SshException or IOException)
        {
            RaiseClosed(_disposed ? null : ex.Message);
        }
    }

    private void RaiseClosed(string? error)
    {
        if (Interlocked.Exchange(ref _closedRaised, 1) == 0)
            Closed?.Invoke(error);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _shell?.Dispose(); } catch { /* closing anyway */ }
        try { _client?.Disconnect(); } catch { /* closing anyway */ }
        try { _client?.Dispose(); } catch { /* closing anyway */ }
        _shell = null;
        _client = null;
    }
}
