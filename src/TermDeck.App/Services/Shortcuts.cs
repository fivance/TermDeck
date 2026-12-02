using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using TermDeck.Core.Storage;

namespace TermDeck.App.Services;

/// <summary>A command that can have a keyboard shortcut.</summary>
/// <param name="Scope">"Main" (whole window) or "Files" (dual-pane file browser).</param>
/// <param name="CommandProperty">Name of the ICommand property on the view's DataContext, or "@name" for a view-supplied command.</param>
public sealed record ShortcutDefinition(string Id, string Scope, string Group, string Name, string DefaultGesture, string CommandProperty);

/// <summary>
/// All customisable shortcuts. Views call <see cref="Apply"/> to (re)build their KeyBindings;
/// user overrides live in <see cref="AppSettings.Shortcuts"/>.
/// </summary>
public static class Shortcuts
{
    public const string MainScope = "Main", FilesScope = "Files";

    public static IReadOnlyList<ShortcutDefinition> All { get; } = new[]
    {
        new ShortcutDefinition("NewConnection", MainScope, "Connections", "New connection", "Ctrl+N", "NewBookmarkCommand"),
        new ShortcutDefinition("NewFolder", MainScope, "Connections", "New folder", "Ctrl+Shift+N", "NewFolderCommand"),
        new ShortcutDefinition("QuickConnect", MainScope, "Connections", "Quick connect", "Ctrl+Q", "QuickConnectCommand"),
        new ShortcutDefinition("Search", MainScope, "Connections", "Search connections", "Ctrl+F", "@FocusSearch"),
        new ShortcutDefinition("ToggleSidebar", MainScope, "Window", "Show / hide connections", "Ctrl+B", "ToggleSidebarCommand"),
        new ShortcutDefinition("Keys", MainScope, "Window", "SSH keys and known hosts", "Ctrl+K", "ShowKeyManagerCommand"),
        new ShortcutDefinition("Credentials", MainScope, "Window", "Saved credentials", "Ctrl+L", "ShowCredentialManagerCommand"),
        new ShortcutDefinition("Settings", MainScope, "Window", "Settings", "Ctrl+OemComma", "ShowSettingsCommand"),
        new ShortcutDefinition("CloseTab", MainScope, "Tabs", "Close tab", "Ctrl+W", "CloseTabCommand"),
        new ShortcutDefinition("CloseTab2", MainScope, "Tabs", "Close tab (alternative)", "Ctrl+F4", "CloseTabCommand"),
        new ShortcutDefinition("NextTab", MainScope, "Tabs", "Next tab", "Ctrl+Tab", "NextTabCommand"),
        new ShortcutDefinition("PreviousTab", MainScope, "Tabs", "Previous tab", "Ctrl+Shift+Tab", "PreviousTabCommand"),
        new ShortcutDefinition("DuplicateTab", MainScope, "Tabs", "Duplicate tab", "Ctrl+Shift+D", "DuplicateTabCommand"),

        new ShortcutDefinition("Files.Rename", FilesScope, "File browser", "Rename", "F2", "RenameCommand"),
        new ShortcutDefinition("Files.Copy", FilesScope, "File browser", "Copy to other pane", "F5", "CopyCommand"),
        new ShortcutDefinition("Files.Move", FilesScope, "File browser", "Move to other pane", "F6", "MoveCommand"),
        new ShortcutDefinition("Files.NewFolder", FilesScope, "File browser", "New folder", "F7", "NewFolderCommand"),
        new ShortcutDefinition("Files.Delete", FilesScope, "File browser", "Delete", "F8", "DeleteCommand"),
        new ShortcutDefinition("Files.Refresh", FilesScope, "File browser", "Refresh", "Ctrl+R", "RefreshCommand"),
        new ShortcutDefinition("Files.Hidden", FilesScope, "File browser", "Show hidden files", "Ctrl+H", "ToggleHiddenCommand"),
        new ShortcutDefinition("Files.Filter", FilesScope, "File browser", "Search / filter files", "Ctrl+F", "@Filter"),
        new ShortcutDefinition("Files.Terminal", FilesScope, "File browser", "Terminal panel (bottom)", "Ctrl+Oem3", "ToggleTerminalPanelCommand"),
        new ShortcutDefinition("Files.TerminalTab", FilesScope, "File browser", "Open terminal in a new tab", "Ctrl+T", "OpenTerminalCommand"),
    };

    /// <summary>Raised after the user changes shortcuts.</summary>
    public static event Action? Changed;

    private static AppSettings Settings => App.Settings;

    /// <summary>The gesture text in effect for a command ("" = none).</summary>
    public static string GestureFor(string id)
    {
        if (Settings.Shortcuts.TryGetValue(id, out var custom)) return custom;
        return All.FirstOrDefault(d => d.Id == id)?.DefaultGesture ?? "";
    }

    /// <summary>Gesture as shown to people, e.g. "Ctrl+," instead of "Ctrl+OemComma".</summary>
    public static string DisplayFor(string id) => Display(GestureFor(id));

    public static string Display(string gesture) => string.IsNullOrEmpty(gesture)
        ? ""
        : gesture.Replace("OemComma", ",").Replace("OemPeriod", ".").Replace("Oem3", "`").Replace("OemPlus", "+")
                 .Replace("OemMinus", "-").Replace("OemQuestion", "/").Replace("Oem5", "\\").Replace("Oem1", ";")
                 .Replace("OemQuotes", "'").Replace("OemOpenBrackets", "[").Replace("Oem6", "]");

    public static bool TryParse(string gesture, out KeyGesture? result)
    {
        result = null;
        if (string.IsNullOrWhiteSpace(gesture)) return false;
        try
        {
            result = (KeyGesture?)new KeyGestureConverter().ConvertFromInvariantString(gesture);
            return result is not null;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>Builds the text for a key press (for the shortcut editor), or null if it isn't usable alone.</summary>
    public static string? FromKeyPress(Key key, ModifierKeys modifiers)
    {
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or Key.LeftAlt or Key.RightAlt
            or Key.LWin or Key.RWin or Key.System or Key.None) return null;
        try
        {
            var g = new KeyGesture(key, modifiers);
            return g.GetDisplayStringForCulture(System.Globalization.CultureInfo.InvariantCulture);
        }
        catch (NotSupportedException)
        {
            return null; // e.g. a plain letter without Ctrl/Alt
        }
    }

    public static void Save(Dictionary<string, string> overrides)
    {
        Settings.Shortcuts = overrides;
        Labels.Refresh();
        Changed?.Invoke();
    }

    private static readonly DependencyProperty AppliedProperty = DependencyProperty.RegisterAttached(
        "Applied", typeof(List<InputBinding>), typeof(Shortcuts));

    /// <summary>Replaces the shortcuts of <paramref name="scope"/> on <paramref name="element"/>.</summary>
    public static void Apply(UIElement element, string scope, object dataContext, IReadOnlyDictionary<string, ICommand>? special = null)
    {
        if (element.GetValue(AppliedProperty) is List<InputBinding> old)
            foreach (var b in old) element.InputBindings.Remove(b);

        var added = new List<InputBinding>();
        foreach (var def in All.Where(d => d.Scope == scope))
        {
            if (!TryParse(GestureFor(def.Id), out var gesture)) continue;
            ICommand? command = def.CommandProperty.StartsWith('@')
                ? special?.GetValueOrDefault(def.CommandProperty[1..])
                : dataContext.GetType().GetProperty(def.CommandProperty)?.GetValue(dataContext) as ICommand;
            if (command is null) continue;
            var binding = new KeyBinding(command, gesture!);
            element.InputBindings.Add(binding);
            added.Add(binding);
        }
        element.SetValue(AppliedProperty, added);
    }

    /// <summary>Bindable labels: {Binding [Files.Copy], Source={x:Static services:Shortcuts.Labels}}.</summary>
    public static ShortcutLabels Labels { get; } = new();
}

public sealed class ShortcutLabels : INotifyPropertyChanged
{
    public string this[string id] => Shortcuts.DisplayFor(id);

    public event PropertyChangedEventHandler? PropertyChanged;

    public void Refresh() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
}
