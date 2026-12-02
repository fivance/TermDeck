using Renci.SshNet;
using TermDeck.Core.Ssh;

namespace TermDeck.Core.Files;

/// <summary>An SFTP connection with host key checking, ready to use as an <see cref="IFileSystem"/>.</summary>
public sealed class SftpConnection : IDisposable
{
    private readonly KnownHostsStore _knownHosts;
    private SftpClient? _client;

    public SftpConnection(KnownHostsStore knownHosts) => _knownHosts = knownHosts;

    public Func<HostKeyCheck, bool>? ConfirmHostKey { get; set; }

    public Func<string, bool, string?>? KeyboardInteractivePrompt { get; set; }

    /// <summary>Raised (on a background thread) if the connection drops.</summary>
    public event Action<string>? Lost;

    public SftpFileSystem? FileSystem { get; private set; }

    public bool IsConnected => _client?.IsConnected == true;

    public async Task<SftpFileSystem> ConnectAsync(string host, int port, SshCredentials credentials, CancellationToken ct = default)
    {
        var info = SshConnectionFactory.CreateConnectionInfo(host, port, credentials, KeyboardInteractivePrompt);
        var client = new SftpClient(info)
        {
            KeepAliveInterval = TimeSpan.FromSeconds(30),
            OperationTimeout = TimeSpan.FromSeconds(60),
            BufferSize = 64 * 1024,
        };
        SshConnectionFactory.AttachHostKeyCheck(client, _knownHosts, host, port, ConfirmHostKey);
        client.ErrorOccurred += (_, e) => Lost?.Invoke(e.Exception.Message);
        _client = client;
        await client.ConnectAsync(ct).ConfigureAwait(false);
        FileSystem = new SftpFileSystem(client);
        return FileSystem;
    }

    public void Dispose()
    {
        try { _client?.Disconnect(); } catch { /* closing anyway */ }
        try { _client?.Dispose(); } catch { /* closing anyway */ }
        _client = null;
        FileSystem = null;
    }
}
