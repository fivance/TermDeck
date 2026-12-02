using System.Text;
using System.Windows;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TermDeck.App.Services;
using TermDeck.Core.Logging;
using TermDeck.Core.Models;
using TermDeck.Core.Ssh;

namespace TermDeck.App.ViewModels;

public enum TerminalState
{
    Starting,
    Connecting,
    Connected,
    Disconnected,
}

/// <summary>An SSH terminal tab: owns the SSH session and feeds output to the xterm.js view.</summary>
public sealed partial class TerminalTabViewModel : TabViewModel
{
    private readonly AppServices _services;
    private readonly CredentialProvider _credentials;
    private readonly Dispatcher _dispatcher;
    private readonly StringBuilder _pending = new();
    private bool _flushScheduled;
    private SshTerminalSession? _session;
    private uint _cols = 80, _rows = 24;
    private bool _disposed;

    public TerminalTabViewModel(Bookmark bookmark, AppServices services, Action<Bookmark> savePassword) : base(bookmark)
    {
        _services = services;
        _credentials = new CredentialProvider(services, savePassword);
        _dispatcher = Application.Current.Dispatcher;
    }

    /// <summary>Terminal output, raised on the UI thread in batches.</summary>
    public event Action<string>? Output;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDisconnected), nameof(StatusBrushKey))]
    [NotifyCanExecuteChangedFor(nameof(ReconnectCommand))]
    private TerminalState _state = TerminalState.Starting;

    [ObservableProperty]
    private string _statusMessage = "";

    public bool IsDisconnected => State == TerminalState.Disconnected;

    /// <summary>Folder to cd into once connected (used by the file browser's terminal panel).</summary>
    public string? StartDirectory { get; init; }

    /// <summary>Types a cd command for <paramref name="path"/> into the shell.</summary>
    public void ChangeDirectory(string path)
    {
        if (State != TerminalState.Connected || _session is null) return;
        _session.Write($" cd -- '{path.Replace("'", "'\\''")}'\r");
    }

    public override ConnectionType Type => ConnectionType.Ssh;

    public override string StatusBrushKey => State switch
    {
        TerminalState.Connected => "SshBrush",
        TerminalState.Disconnected => "DangerBrush",
        _ => "SftpBrush",
    };

    // ---------- Called by the view ----------

    public void OnTerminalReady(uint cols, uint rows)
    {
        _cols = Math.Max(cols, 1);
        _rows = Math.Max(rows, 1);
        if (State == TerminalState.Starting) _ = ConnectAsync();
    }

    public void OnInput(string data)
    {
        if (State == TerminalState.Connected) _session?.Write(data);
        else if (State == TerminalState.Disconnected && data == "\r") _ = ConnectAsync();
    }

    /// <summary>Binary input from xterm.js (e.g. some mouse reports): one char per byte.</summary>
    public void OnBinary(string data)
    {
        if (State == TerminalState.Connected) _session?.Write(Encoding.Latin1.GetBytes(data));
    }

    public void OnResize(uint cols, uint rows)
    {
        _cols = Math.Max(cols, 1);
        _rows = Math.Max(rows, 1);
        _session?.Resize(_cols, _rows);
    }

    private bool CanReconnect() => State is TerminalState.Disconnected;

    [RelayCommand(CanExecute = nameof(CanReconnect))]
    private void Reconnect() => _ = ConnectAsync();

    // ---------- Connection ----------

    private async Task ConnectAsync()
    {
        if (_disposed || State == TerminalState.Connecting) return;
        DisposeSession();
        State = TerminalState.Connecting;
        StatusMessage = "";
        WriteStatus($"Connecting to {Bookmark.Host}:{Bookmark.Port}…");

        SshCredentials? credentials;
        try
        {
            credentials = _credentials.Resolve(Bookmark, Title);
        }
        catch (Exception ex)
        {
            Fail(ex.Message);
            return;
        }
        if (credentials is null)
        {
            Fail("Cancelled.");
            return;
        }

        var session = new SshTerminalSession(_services.KnownHosts)
        {
            ConfirmHostKey = _credentials.HostKeyPrompt(_dispatcher),
            KeyboardInteractivePrompt = _credentials.InteractivePrompt(_dispatcher, Title),
        };
        session.Output += OnSessionOutput;
        session.Closed += error => _dispatcher.BeginInvoke(() => OnSessionClosed(session, error));
        _session = session;

        try
        {
            await session.ConnectAsync(Bookmark.Host, Bookmark.Port, credentials, _cols, _rows);
            if (_disposed || _session != session) return;
            State = TerminalState.Connected;
            _credentials.Succeeded(credentials);
            AppLog.Info($"SSH connected to {Bookmark.Host}:{Bookmark.Port} as {credentials.Username}");
            StartSessionLog(credentials.Username);
            if (!string.IsNullOrEmpty(StartDirectory) && StartDirectory != "/") ChangeDirectory(StartDirectory);
        }
        catch (Exception ex)
        {
            if (_session != session) return;
            DisposeSession();
            Fail(_credentials.Describe(ex, Bookmark));
        }
    }

    private void Fail(string message)
    {
        AppLog.Warn($"SSH {Bookmark.Host}:{Bookmark.Port}: {message}");
        State = TerminalState.Disconnected;
        StatusMessage = message;
        WriteStatus(message, error: true);
        WriteStatus("Press Enter or click Reconnect to try again.");
    }

    private void OnSessionClosed(SshTerminalSession session, string? error)
    {
        if (session != _session || _disposed) return;
        AppLog.Info($"SSH session to {Bookmark.Host} ended" + (error is null ? "" : ": " + error));
        StopSessionLog();
        State = TerminalState.Disconnected;
        StatusMessage = error is null ? "Session ended." : "Connection lost: " + error;
        WriteStatus(StatusMessage, error is not null);
        WriteStatus("Press Enter or click Reconnect to connect again.");
    }

    // ---------- Output batching ----------

    private SessionLog? _sessionLog;

    private void StartSessionLog(string username)
    {
        StopSessionLog();
        if (!App.Settings.SessionLogging) return;
        try
        {
            _sessionLog = SessionLog.Start(AppLog.Directory, Title, $"{username}@{Bookmark.Host}:{Bookmark.Port}");
        }
        catch (Exception ex)
        {
            AppLog.Warn("Couldn't start the session log", ex);
        }
    }

    private void StopSessionLog()
    {
        var log = _sessionLog;
        _sessionLog = null;
        log?.Dispose();
    }

    private void OnSessionOutput(string text)
    {
        _sessionLog?.Write(text);
        lock (_pending)
        {
            _pending.Append(text);
            if (_flushScheduled) return;
            _flushScheduled = true;
        }
        _dispatcher.BeginInvoke(FlushOutput, DispatcherPriority.Normal);
    }

    private void FlushOutput()
    {
        string text;
        lock (_pending)
        {
            text = _pending.ToString();
            _pending.Clear();
            _flushScheduled = false;
        }
        if (text.Length > 0) Output?.Invoke(text);
    }

    private void WriteStatus(string message, bool error = false)
    {
        FlushOutput();
        var color = error ? "\x1b[31m" : "\x1b[90m";
        Output?.Invoke($"\r\n{color}{message}\x1b[0m\r\n");
    }

    private void DisposeSession()
    {
        var old = _session;
        _session = null;
        if (old is null) return;
        old.Output -= OnSessionOutput;
        Task.Run(old.Dispose);
    }

    public override void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        StopSessionLog();
        DisposeSession();
        base.Dispose();
    }
}
