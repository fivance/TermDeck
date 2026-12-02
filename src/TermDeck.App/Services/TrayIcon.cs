using System.Windows;
using TermDeck.App.ViewModels;
using TermDeck.Core.Models;
using WinForms = System.Windows.Forms;

namespace TermDeck.App.Services;

/// <summary>The notification-area (system tray) icon, used when TermDeck is minimised or closed to the tray.</summary>
public sealed class TrayIcon : IDisposable
{
    private readonly Window _window;
    private readonly MainViewModel _vm;
    private readonly WinForms.NotifyIcon _icon;
    private bool _balloonShown;
    private bool _hidden;

    /// <summary>Set when the user picks Exit, so closing isn't turned into hiding.</summary>
    public bool ExitRequested { get; private set; }

    public TrayIcon(Window window, MainViewModel vm)
    {
        _window = window;
        _vm = vm;
        _icon = new WinForms.NotifyIcon
        {
            Text = "TermDeck",
            Icon = LoadIcon(),
            Visible = false,
            ContextMenuStrip = new WinForms.ContextMenuStrip(),
        };
        _icon.DoubleClick += (_, _) => Restore();
        _icon.MouseClick += (_, e) => { if (e.Button == WinForms.MouseButtons.Left) Restore(); };
        _icon.ContextMenuStrip.Opening += (_, _) => BuildMenu();
    }

    private static System.Drawing.Icon LoadIcon()
    {
        try
        {
            if (Environment.ProcessPath is { } exe && System.Drawing.Icon.ExtractAssociatedIcon(exe) is { } icon) return icon;
        }
        catch { /* fall back */ }
        return System.Drawing.SystemIcons.Application;
    }

    public void UpdateVisibility()
    {
        var s = App.Settings;
        _icon.Visible = s.MinimizeToTray || s.CloseToTray || _hidden;
    }

    /// <summary>Hides the window to the tray.</summary>
    public void HideToTray()
    {
        _hidden = true;
        _icon.Visible = true;
        _window.Hide();
        if (!_balloonShown)
        {
            _balloonShown = true;
            _icon.ShowBalloonTip(3000, "TermDeck is still running",
                "Your connections stay open. Double-click the tray icon to bring TermDeck back.", WinForms.ToolTipIcon.Info);
        }
    }

    public void Restore()
    {
        _hidden = false;
        _window.Show();
        if (_window.WindowState == WindowState.Minimized) _window.WindowState = WindowState.Normal;
        _window.Activate();
        UpdateVisibility();
    }

    private void BuildMenu()
    {
        var menu = _icon.ContextMenuStrip!;
        menu.Items.Clear();
        menu.Items.Add("Show TermDeck", null, (_, _) => Restore()).Font = new System.Drawing.Font(menu.Font, System.Drawing.FontStyle.Bold);
        menu.Items.Add("Quick connect…", null, (_, _) => { Restore(); _vm.QuickConnectCommand.Execute(null); });

        var recent = _vm.RecentConnections(10);
        if (recent.Count > 0)
        {
            var sub = new WinForms.ToolStripMenuItem("Recent connections");
            foreach (var b in recent)
            {
                var bookmark = b;
                sub.DropDownItems.Add($"{b.Name}  ({ConnectionDefaults.DisplayName(b.Type)})", null, (_, _) =>
                {
                    Restore();
                    _vm.Open(bookmark);
                });
            }
            menu.Items.Add(sub);
        }
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add("Settings…", null, (_, _) => { Restore(); _vm.ShowSettingsCommand.Execute(null); });
        menu.Items.Add("Exit", null, (_, _) =>
        {
            ExitRequested = true;
            _window.Close();
        });
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
    }
}
