using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TermDeck.App.Remote;
using TermDeck.App.Services;
using TermDeck.Core.Models;

namespace TermDeck.App.ViewModels;

public enum RdpState
{
    Starting,
    Connecting,
    Connected,
    Disconnected,
}

/// <summary>What the view needs to start an RDP session.</summary>
public sealed record RdpConnectRequest(string Host, int Port, string? Username, string? Domain, string? Password);

/// <summary>A Remote Desktop tab. The view owns the Windows RDP control; this class owns the login and state.</summary>
public sealed partial class RdpTabViewModel : TabViewModel
{
    private readonly AppServices _services;
    private readonly Action<Bookmark> _save;
    private string? _sessionPassword;
    private string? _sessionUsername;
    private bool _disposed;

    public RdpTabViewModel(Bookmark bookmark, AppServices services, Action<Bookmark> save) : base(bookmark)
    {
        _services = services;
        _save = save;
    }

    /// <summary>Raised when the view should connect the RDP control.</summary>
    public event Action<RdpConnectRequest>? ConnectRequested;
    public event Action? DisconnectRequested;
    public event Action? FullScreenRequested;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusBrushKey), nameof(IsDisconnected), nameof(IsConnected), nameof(IsBusy))]
    [NotifyCanExecuteChangedFor(nameof(ConnectCommand), nameof(DisconnectCommand), nameof(FullScreenCommand))]
    private RdpState _state = RdpState.Starting;

    [ObservableProperty]
    private string _statusMessage = "";

    /// <summary>The embedded control couldn't start; only the external app is offered.</summary>
    [ObservableProperty]
    private bool _controlUnavailable;

    public override ConnectionType Type => ConnectionType.Rdp;

    public bool IsDisconnected => State == RdpState.Disconnected;
    public bool IsConnected => State == RdpState.Connected;
    public bool IsBusy => State is RdpState.Starting or RdpState.Connecting;

    public override string StatusBrushKey => State switch
    {
        RdpState.Connected => "RdpBrush",
        RdpState.Disconnected => "DangerBrush",
        _ => "SftpBrush",
    };

    // ---------- Called by the view ----------

    public void OnControlReady()
    {
        if (State == RdpState.Starting) Connect();
    }

    public void OnControlFailed(string message)
    {
        ControlUnavailable = true;
        State = RdpState.Disconnected;
        StatusMessage = message;
    }

    public void OnConnected()
    {
        State = RdpState.Connected;
        StatusMessage = "";
    }

    public void OnLoginComplete()
    {
        // The password worked: keep it for reconnects in this tab.
        State = RdpState.Connected;
    }

    public void OnDisconnected(string? message, bool authFailed)
    {
        if (_disposed) return;
        TermDeck.Core.Logging.AppLog.Info($"RDP {Bookmark.Host}: {message}");
        if (authFailed) _sessionPassword = null;
        State = RdpState.Disconnected;
        StatusMessage = message ?? "Disconnected.";
    }

    // ---------- Commands ----------

    private bool CanConnect() => State == RdpState.Disconnected && !ControlUnavailable;

    [RelayCommand(CanExecute = nameof(CanConnect))]
    private void Connect()
    {
        if (_disposed) return;
        var login = _services.Credentials.Apply(Bookmark);
        var username = string.IsNullOrWhiteSpace(login.Username) ? _sessionUsername : login.Username;
        if (string.IsNullOrWhiteSpace(username))
        {
            username = _services.Dialogs.Prompt("Remote Desktop", $"Username for {Bookmark.Host}:", Environment.UserName,
                v => string.IsNullOrWhiteSpace(v) ? "Enter a username." : null);
            if (username is null) { Cancelled(); return; }
            _sessionUsername = username;
        }

        var password = _sessionPassword;
        if (password is null && login.HasPassword)
        {
            try { password = _services.Protector.Unprotect(login.ProtectedPassword!); }
            catch { password = null; }
        }
        if (password is null)
        {
            var result = _services.Dialogs.PromptPassword(Title, $"Password for {username}@{Bookmark.Host}:", offerSave: true);
            if (result is null) { Cancelled(); return; }
            password = result.Value.Password;
            if (result.Value.Save)
            {
                if (_services.Credentials.Find(Bookmark.CredentialId) is { } credential)
                {
                    var updated = credential.Clone();
                    updated.ProtectedPassword = _services.Protector.Protect(password);
                    _services.Credentials.Upsert(updated);
                }
                else
                {
                    Bookmark.ProtectedPassword = _services.Protector.Protect(password);
                    _save(Bookmark);
                }
            }
        }
        _sessionPassword = password;

        State = RdpState.Connecting;
        StatusMessage = $"Connecting to {Bookmark.Host}…";
        ConnectRequested?.Invoke(new RdpConnectRequest(Bookmark.Host, Bookmark.Port, username, login.Domain, password));
        TermDeck.Core.Logging.AppLog.Info($"RDP connecting to {Bookmark.Host}:{Bookmark.Port} as {username}");
    }

    private void Cancelled()
    {
        State = RdpState.Disconnected;
        StatusMessage = "Cancelled.";
    }

    private bool CanDisconnect() => State is RdpState.Connected or RdpState.Connecting;

    [RelayCommand(CanExecute = nameof(CanDisconnect))]
    private void Disconnect() => DisconnectRequested?.Invoke();

    [RelayCommand(CanExecute = nameof(IsConnected))]
    private void FullScreen() => FullScreenRequested?.Invoke();

    /// <summary>Opens the same connection in the Windows Remote Desktop app.</summary>
    [RelayCommand]
    private void OpenExternal()
    {
        try
        {
            MstscLauncher.Launch(_services.Credentials.Apply(Bookmark));
        }
        catch (Exception ex)
        {
            _services.Dialogs.ShowError("Couldn't start Remote Desktop: " + ex.Message, "Remote Desktop");
        }
    }

    public override void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _sessionPassword = null;
        base.Dispose();
    }
}
