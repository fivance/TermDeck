using System.Diagnostics;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using TermDeck.App.Services;
using TermDeck.App.Terminal;
using TermDeck.App.ViewModels;

namespace TermDeck.App.Views;

/// <summary>Hosts xterm.js in WebView2 and relays keystrokes/output between it and the tab's view model.</summary>
public partial class TerminalView : UserControl
{
    private WebView2? _web;
    private TerminalTabViewModel? _vm;
    private bool _initStarted;
    private bool _pageReady;
    private readonly List<string> _queued = new();

    public TerminalView()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        ThemeManager.ThemeChanged += PostTheme;
        DataContextChanged += (_, _) => Attach(DataContext as TerminalTabViewModel);
    }

    private void Attach(TerminalTabViewModel? vm)
    {
        if (_vm is not null)
        {
            _vm.Output -= OnOutput;
            _vm.PropertyChanged -= OnVmPropertyChanged;
            _vm.Disposed -= OnVmDisposed;
        }
        _vm = vm;
        if (vm is null) return;
        vm.Output += OnOutput;
        vm.PropertyChanged += OnVmPropertyChanged;
        vm.Disposed += OnVmDisposed;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_initStarted) return;
        _initStarted = true;
        try
        {
            var env = await WebViewEnvironment.GetAsync();
            _web = new WebView2
            {
                DefaultBackgroundColor = ThemeManager.IsLight
                    ? System.Drawing.Color.White
                    : System.Drawing.Color.FromArgb(255, 0x1E, 0x1F, 0x22),
            };
            WebHost.Children.Add(_web);
            await _web.EnsureCoreWebView2Async(env);

            var core = _web.CoreWebView2;
            var s = core.Settings;
            s.AreDefaultContextMenusEnabled = false;
            s.AreDevToolsEnabled = false;
            s.AreBrowserAcceleratorKeysEnabled = false;
            s.IsStatusBarEnabled = false;
            s.IsZoomControlEnabled = false;
            s.IsPinchZoomEnabled = false;
            s.IsSwipeNavigationEnabled = false;
            s.IsGeneralAutofillEnabled = false;
            s.IsPasswordAutosaveEnabled = false;

            core.WebMessageReceived += OnWebMessage;
            core.NewWindowRequested += (_, a) => { a.Handled = true; OpenUrl(a.Uri); };
            _web.NavigateToString(TerminalPage.Content);
        }
        catch (WebView2RuntimeNotFoundException)
        {
            ShowError("The terminal needs the Microsoft Edge WebView2 Runtime, which isn't installed. " +
                      "Install it from https://developer.microsoft.com/microsoft-edge/webview2/ and restart TermDeck.");
        }
        catch (Exception ex)
        {
            ShowError("The terminal couldn't start: " + ex.Message);
        }
    }

    private void ShowError(string text)
    {
        ErrorText.Text = text;
        ErrorText.Visibility = Visibility.Visible;
    }

    // ---------- Host → page ----------

    private void OnOutput(string text) => Post(JsonSerializer.Serialize(new { type = "output", data = text }));

    private void Post(string json)
    {
        if (!_pageReady || _web?.CoreWebView2 is null)
        {
            _queued.Add(json);
            return;
        }
        _web.CoreWebView2.PostWebMessageAsJson(json);
    }

    private void FocusTerminal()
    {
        if (_web is null || !_pageReady) return;
        _web.Focus();
        Post("{\"type\":\"focus\"}");
    }

    private void OnVmPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TabViewModel.IsActive) && _vm?.IsActive == true)
            Dispatcher.BeginInvoke(FocusTerminal, System.Windows.Threading.DispatcherPriority.Input);
    }

    private void PostTheme()
    {
        if (_pageReady) Post(JsonSerializer.Serialize(new { type = "theme", light = ThemeManager.IsLight }));
    }

    private void OnVmDisposed(object? sender, EventArgs e)
    {
        ThemeManager.ThemeChanged -= PostTheme;
        Attach(null);
        _web?.Dispose();
        _web = null;
    }

    // ---------- Page → host ----------

    private void OnWebMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (_vm is null) return;
        using var doc = JsonDocument.Parse(e.WebMessageAsJson);
        var m = doc.RootElement;
        switch (m.GetProperty("type").GetString())
        {
            case "ready":
                _pageReady = true;
                PostTheme();
                Post(JsonSerializer.Serialize(new { type = "font", size = App.Settings.TerminalFontSize }));
                foreach (var json in _queued) _web!.CoreWebView2.PostWebMessageAsJson(json);
                _queued.Clear();
                _vm.OnTerminalReady(m.GetProperty("cols").GetUInt32(), m.GetProperty("rows").GetUInt32());
                if (_vm.IsActive) FocusTerminal();
                break;
            case "input":
                _vm.OnInput(m.GetProperty("data").GetString() ?? "");
                break;
            case "binary":
                _vm.OnBinary(m.GetProperty("data").GetString() ?? "");
                break;
            case "resize":
                _vm.OnResize(m.GetProperty("cols").GetUInt32(), m.GetProperty("rows").GetUInt32());
                break;
            case "copy":
                TrySetClipboard(m.GetProperty("text").GetString() ?? "");
                break;
            case "paste":
                var text = TryGetClipboard();
                if (!string.IsNullOrEmpty(text)) Post(JsonSerializer.Serialize(new { type = "paste", text }));
                break;
            case "openUrl":
                OpenUrl(m.GetProperty("url").GetString());
                break;
            case "command":
                RunCommand(m.GetProperty("name").GetString());
                break;
        }
    }

    private void RunCommand(string? name)
    {
        if (name == "togglePanel")
        {
            // Terminal panel inside the file browser: Ctrl+` hides it again.
            var sftp = FindParent<SftpView>(this);
            if (sftp?.DataContext is SftpTabViewModel s) s.ToggleTerminalPanelCommand.Execute(null);
            return;
        }
        if (Window.GetWindow(this)?.DataContext is not MainViewModel main) return;
        switch (name)
        {
            case "closeTab": main.CloseTabCommand.Execute(_vm); break;
            case "nextTab": main.NextTabCommand.Execute(null); break;
            case "prevTab": main.PreviousTabCommand.Execute(null); break;
        }
    }

    private static T? FindParent<T>(DependencyObject? d) where T : DependencyObject
    {
        while (d is not null and not T) d = System.Windows.Media.VisualTreeHelper.GetParent(d);
        return d as T;
    }

    private static void TrySetClipboard(string text)
    {
        if (text.Length == 0) return;
        for (var attempt = 0; attempt < 3; attempt++)
        {
            try { Clipboard.SetText(text); return; }
            catch (System.Runtime.InteropServices.COMException) { Thread.Sleep(30); }
        }
    }

    private static string? TryGetClipboard()
    {
        try { return Clipboard.ContainsText() ? Clipboard.GetText() : null; }
        catch (System.Runtime.InteropServices.COMException) { return null; }
    }

    private static void OpenUrl(string? url)
    {
        if (Uri.TryCreate(url, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
            Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
    }
}
