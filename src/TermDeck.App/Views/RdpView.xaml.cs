using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using TermDeck.App.Remote;
using TermDeck.App.ViewModels;
using WinForms = System.Windows.Forms;

namespace TermDeck.App.Views;

/// <summary>Hosts the Windows Remote Desktop control and keeps it in sync with the tab's view model.</summary>
public partial class RdpView : UserControl
{
    private RdpTabViewModel? _vm;
    private WinForms.Panel? _panel;
    private RdpAxHost? _ax;
    private bool _initStarted;
    private bool _wasConnected;
    private bool _sawActivity;
    private bool _disconnectHandled;
    private bool _dynamicResizeWorks = true;
    private bool _fullScreen;
    private bool _controlFailed;
    private int _resizeFailures;
    private (int W, int H, uint Scale) _applied;
    private readonly DispatcherTimer _poll;
    private readonly DispatcherTimer _resizeDebounce;
    private readonly List<(int DispId, Delegate Handler)> _sinks = new();

    public RdpView()
    {
        InitializeComponent();
        _poll = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _poll.Tick += (_, _) => Poll();
        _resizeDebounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
        _resizeDebounce.Tick += (_, _) => { _resizeDebounce.Stop(); ApplySize(); };

        Loaded += OnLoaded;
        IsVisibleChanged += (_, _) => { if (IsVisible) Dispatcher.BeginInvoke(FocusRemote, DispatcherPriority.Input); };
        DataContextChanged += (_, _) => Attach(DataContext as RdpTabViewModel);
    }

    private void Attach(RdpTabViewModel? vm)
    {
        if (_vm is not null)
        {
            _vm.ConnectRequested -= OnConnectRequested;
            _vm.DisconnectRequested -= OnDisconnectRequested;
            _vm.FullScreenRequested -= OnFullScreenRequested;
            _vm.PropertyChanged -= OnVmPropertyChanged;
            _vm.Disposed -= OnVmDisposed;
        }
        _vm = vm;
        if (vm is null) return;
        vm.ConnectRequested += OnConnectRequested;
        vm.DisconnectRequested += OnDisconnectRequested;
        vm.FullScreenRequested += OnFullScreenRequested;
        vm.PropertyChanged += OnVmPropertyChanged;
        vm.Disposed += OnVmDisposed;
        UpdateLayers();
    }

    private void OnVmPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(RdpTabViewModel.State)) UpdateLayers();
    }

    /// <summary>The RDP control is a native window, so the WPF card can only show while it is hidden.</summary>
    private void UpdateLayers()
    {
        var showRemote = !_controlFailed && _vm is { State: RdpState.Starting or RdpState.Connecting or RdpState.Connected };
        Host.Visibility = showRemote ? Visibility.Visible : Visibility.Hidden;
        Card.Visibility = showRemote ? Visibility.Collapsed : Visibility.Visible;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_initStarted) return;
        _initStarted = true;
        try
        {
            _panel = new WinForms.Panel { Dock = WinForms.DockStyle.Fill, BackColor = System.Drawing.Color.Black };
            Host.Visibility = Visibility.Visible;
            Host.Child = _panel;
            _ = _panel.Handle; // the ActiveX control needs a real parent window
            _ax = RdpAxHost.Create(_panel, out _);
            _panel.Resize += (_, _) => { _resizeDebounce.Stop(); _resizeDebounce.Start(); };
            HookEvents();
            UpdateLayers();
            _vm?.OnControlReady();
        }
        catch (Exception ex)
        {
            _ax = null;
            _controlFailed = true;
            UpdateLayers();
            _vm?.OnControlFailed(ex.Message + " You can still open the connection in the Remote Desktop app.");
        }
    }

    // ---------- Connect / disconnect ----------

    private void OnConnectRequested(RdpConnectRequest r)
    {
        if (_ax is null) return;
        var rdp = _ax.Ocx;
        _disconnectHandled = false;
        _wasConnected = false;
        _sawActivity = false;

        Try(() => rdp.Server = r.Host);
        Try(() => rdp.UserName = r.Username ?? "");
        Try(() => rdp.Domain = r.Domain ?? "");
        Try(() => rdp.AdvancedSettings2.RDPPort = r.Port);
        Try(() => rdp.ColorDepth = 32);
        Try(() => rdp.ConnectingText = $"Connecting to {r.Host}…");
        Try(() => rdp.FullScreenTitle = $"{_vm?.Title} - TermDeck");
        Try(() => rdp.AdvancedSettings7.EnableCredSspSupport = true);
        Try(() => rdp.AdvancedSettings7.AuthenticationLevel = 2);   // warn about bad certificates
        Try(() => rdp.AdvancedSettings7.RedirectClipboard = true);
        Try(() => rdp.AdvancedSettings7.SmartSizing = false);
        Try(() => rdp.AdvancedSettings7.BitmapPersistence = 1);
        Try(() => rdp.AdvancedSettings7.Compress = 1);

        var (w, h) = PanelPixels();
        Try(() => rdp.DesktopWidth = w);
        Try(() => rdp.DesktopHeight = h);
        _applied = (w, h, 100u); // the scale is applied after login
        _resizeFailures = 0;

        if (!string.IsNullOrEmpty(r.Password)) SetPassword(rdp, r.Password);

        try
        {
            rdp.Connect();
            UpdateLayers();
            _poll.Start();
        }
        catch (Exception ex)
        {
            _vm?.OnDisconnected("Couldn't start the connection: " + ex.Message, authFailed: false);
        }
    }

    private void SetPassword(dynamic rdp, string password)
    {
        try
        {
            rdp.AdvancedSettings2.ClearTextPassword = password;
            return;
        }
        catch { /* fall through to the non-scriptable interface */ }
        try
        {
            ((IMsTscNonScriptable)_ax!.RawOcx!).SetClearTextPassword(password);
        }
        catch { /* the control will ask for the password itself */ }
    }

    private void OnDisconnectRequested()
    {
        if (_ax is null) return;
        try { if ((int)_ax.Ocx.Connected != 0) _ax.Ocx.Disconnect(); }
        catch { /* already gone */ }
    }

    private void OnFullScreenRequested()
    {
        if (_ax is null) return;
        Try(() => _ax.Ocx.FullScreen = true);
    }

    // ---------- Events from the control ----------

    private void HookEvents()
    {
        var ocx = _ax?.RawOcx;
        if (ocx is null) return;
        Add(RdpEvents.OnConnected, new Action(() => Ui(() => { _wasConnected = true; _vm?.OnConnected(); })));
        Add(RdpEvents.OnLoginComplete, new Action(() => Ui(() => { _vm?.OnLoginComplete(); ApplySize(); FocusRemote(); })));
        Add(RdpEvents.OnDisconnected, new Action<int>(reason => Ui(() => HandleDisconnected(reason))));
        Add(RdpEvents.OnEnterFullScreenMode, new Action(() => Ui(() => { _fullScreen = true; ApplySize(); })));
        Add(RdpEvents.OnLeaveFullScreenMode, new Action(() => Ui(() => { _fullScreen = false; ApplySize(); })));

        void Add(int dispId, Delegate handler)
        {
            try
            {
                ComEventsHelper.Combine(ocx, RdpEvents.Iid, dispId, handler);
                _sinks.Add((dispId, handler));
            }
            catch { /* polling covers connect state if events aren't available */ }
        }
    }

    private void Ui(Action a) => Dispatcher.BeginInvoke(a);

    /// <summary>Backup for missed events: watch the Connected property.</summary>
    private void Poll()
    {
        if (_ax is null || _vm is null) { _poll.Stop(); return; }
        int connected;
        try { connected = (int)_ax.Ocx.Connected; } catch { return; }

        if (connected != 0) _sawActivity = true;
        if (connected == 1 && _vm.State != RdpState.Connected)
        {
            _wasConnected = true;
            _vm.OnConnected();
        }
        else if (connected == 0 && _vm.State is RdpState.Connected or RdpState.Connecting && !_disconnectHandled)
        {
            // Give the OnDisconnected event a moment to arrive with a reason.
            if (_sawActivity)
                Dispatcher.BeginInvoke(() => { if (!_disconnectHandled) HandleDisconnected(-1); }, DispatcherPriority.Background);
        }
    }

    private void HandleDisconnected(int reason)
    {
        if (_disconnectHandled || _vm is null) return;
        _disconnectHandled = true;
        _poll.Stop();
        _fullScreen = false;

        string message;
        var authFailed = false;
        switch (reason)
        {
            case -1:
                message = "Disconnected.";
                break;
            case 1:
            case 2:
            case 3:
                message = _wasConnected ? "Session ended." : "Disconnected.";
                break;
            default:
                authFailed = reason is 2055 or 2567 or 2823 or 3335 or 3591 or 3847 or 6919 or 7943;
                message = Describe(reason);
                break;
        }
        _vm.OnDisconnected(message, authFailed);
    }

    private string Describe(int reason)
    {
        string? text = null;
        try
        {
            var ocx = _ax!.Ocx;
            int ext = 0;
            try { ext = (int)ocx.ExtendedDisconnectReason; } catch { }
            text = (string)ocx.GetErrorDescription((uint)reason, (uint)ext);
        }
        catch { /* older control */ }

        if (string.IsNullOrWhiteSpace(text))
        {
            text = reason switch
            {
                260 or 520 => "The computer name couldn't be found.",
                516 or 1028 or 2308 => "Couldn't reach the computer. Check that it is on and that Remote Desktop is enabled.",
                2055 => "Wrong username or password.",
                3335 => "The account is locked.",
                3591 or 3847 => "The password has expired.",
                _ => "Disconnected (code " + reason + ").",
            };
        }
        return text!.Trim();
    }

    // ---------- Size ----------

    private (int W, int H) PanelPixels()
    {
        var w = Math.Clamp(_panel?.ClientSize.Width ?? 1280, 200, 8192);
        var h = Math.Clamp(_panel?.ClientSize.Height ?? 800, 200, 8192);
        // Many servers want an even width.
        return (w - w % 2, h);
    }

    /// <summary>Resizes the remote desktop to fit the tab (or the screen in full screen).</summary>
    private void ApplySize()
    {
        if (_ax is null || _vm?.State != RdpState.Connected || !_dynamicResizeWorks) return;
        int w, h;
        if (_fullScreen)
        {
            var b = WinForms.Screen.FromControl(_ax).Bounds;
            (w, h) = (b.Width, b.Height);
        }
        else (w, h) = PanelPixels();
        var dpi = VisualTreeHelper.GetDpi(this);
        var scale = (uint)Math.Clamp(Math.Round(dpi.DpiScaleX * 4) * 25, 100, 500);
        if ((w, h, scale) == _applied) return;
        // Physical size in millimetres, so the server can work out the DPI.
        var mmW = (uint)Math.Max(1, w / dpi.PixelsPerInchX * 25.4);
        var mmH = (uint)Math.Max(1, h / dpi.PixelsPerInchY * 25.4);
        try
        {
            _ax.Ocx.UpdateSessionDisplaySettings((uint)w, (uint)h, mmW, mmH, 0u, scale, 100u);
            _applied = (w, h, scale);
            _resizeFailures = 0;
        }
        catch
        {
            // Right after login the display channel may not be ready yet: try again shortly.
            if (++_resizeFailures < 3)
            {
                _resizeDebounce.Interval = TimeSpan.FromSeconds(2);
                _resizeDebounce.Start();
                return;
            }
            // Old server or control: stretch the picture instead.
            _dynamicResizeWorks = false;
            Try(() => _ax.Ocx.AdvancedSettings7.SmartSizing = true);
        }
        finally
        {
            if (_resizeFailures == 0) _resizeDebounce.Interval = TimeSpan.FromMilliseconds(450);
        }
    }

    private void FocusRemote()
    {
        if (_ax is null || _vm?.State != RdpState.Connected || !IsVisible) return;
        try { _ax.Focus(); } catch { }
    }

    private static void Try(Action a)
    {
        try { a(); } catch { /* setting not supported by this control version */ }
    }

    // ---------- Cleanup ----------

    private void OnVmDisposed(object? sender, EventArgs e)
    {
        _poll.Stop();
        _resizeDebounce.Stop();
        var ax = _ax;
        _ax = null;
        Attach(null);
        if (ax is null) return;

        var ocx = ax.RawOcx;
        if (ocx is not null)
        {
            foreach (var (id, handler) in _sinks)
                try { ComEventsHelper.Remove(ocx, RdpEvents.Iid, id, handler); } catch { }
        }
        _sinks.Clear();

        try { if ((int)ax.Ocx.Connected != 0) ax.Ocx.Disconnect(); } catch { }
        // Let the control finish disconnecting before it is torn down.
        var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
        t.Tick += (_, _) =>
        {
            t.Stop();
            try { ax.Dispose(); } catch { }
            try { _panel?.Dispose(); } catch { }
        };
        t.Start();
    }
}
