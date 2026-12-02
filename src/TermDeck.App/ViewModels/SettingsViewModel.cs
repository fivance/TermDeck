using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TermDeck.App.Services;
using TermDeck.Core.Logging;
using TermDeck.Core.Storage;

namespace TermDeck.App.ViewModels;

public sealed partial class ShortcutRow : ObservableObject
{
    public ShortcutRow(ShortcutDefinition def, string gesture)
    {
        Definition = def;
        _gesture = gesture;
    }

    public ShortcutDefinition Definition { get; }
    public string Group => Definition.Group;
    public string Name => Definition.Name;
    public string DefaultDisplay => Shortcuts.Display(Definition.DefaultGesture);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Display), nameof(IsCustom))]
    private string _gesture;

    [ObservableProperty]
    private string? _conflict;

    public string Display => string.IsNullOrEmpty(Gesture) ? "(none)" : Shortcuts.Display(Gesture);
    public bool IsCustom => Gesture != Definition.DefaultGesture;

    [RelayCommand]
    private void Reset() => Gesture = Definition.DefaultGesture;

    [RelayCommand]
    private void Clear() => Gesture = "";
}

/// <summary>Edits a copy of the settings; <see cref="Apply"/> makes them live and saves.</summary>
public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly AppSettings _settings;
    private readonly Action _save;

    public SettingsViewModel(AppSettings settings, Action save, ICommand importCommand, ICommand exportCommand)
    {
        _settings = settings;
        _save = save;
        ImportCommand = importCommand;
        ExportCommand = exportCommand;

        _theme = settings.Theme;
        _listFontSize = settings.ListFontSize;
        _terminalFontSize = settings.TerminalFontSize;
        _minimizeToTray = settings.MinimizeToTray;
        _closeToTray = settings.CloseToTray;
        _appLogging = settings.AppLogging;
        _sessionLogging = settings.SessionLogging;
        _logDirectory = settings.LogDirectory ?? "";

        foreach (var def in Shortcuts.All)
        {
            var row = new ShortcutRow(def, Shortcuts.GestureFor(def.Id));
            row.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(ShortcutRow.Gesture)) FindConflicts(); };
            ShortcutRows.Add(row);
        }
        FindConflicts();
    }

    public ICommand ImportCommand { get; }
    public ICommand ExportCommand { get; }

    public IReadOnlyList<Option<string>> Themes { get; } = new[]
    {
        new Option<string>(ThemeManager.Dark, "Dark"),
        new Option<string>(ThemeManager.Light, "Light"),
        new Option<string>(ThemeManager.System, "Same as Windows"),
    };

    public IReadOnlyList<double> FontSizes { get; } = new double[] { 10, 11, 12, 13, 14, 15, 16, 18, 20 };

    [ObservableProperty] private string _theme;
    [ObservableProperty] private double _listFontSize;
    [ObservableProperty] private double _terminalFontSize;
    [ObservableProperty] private bool _minimizeToTray;
    [ObservableProperty] private bool _closeToTray;
    [ObservableProperty] private bool _appLogging;
    [ObservableProperty] private bool _sessionLogging;
    [ObservableProperty] private string _logDirectory;

    // Live preview while the window is open.
    partial void OnThemeChanged(string value) => ThemeManager.ApplyTheme(value);
    partial void OnListFontSizeChanged(double value) => ThemeManager.ApplyListFontSize(value);

    public string DefaultLogDirectory => AppPaths.DefaultLogDirectory;

    public ObservableCollection<ShortcutRow> ShortcutRows { get; } = new();

    [ObservableProperty] private bool _hasConflicts;

    private void FindConflicts()
    {
        foreach (var row in ShortcutRows) row.Conflict = null;
        // Main-window shortcuts also fire inside the file browser, so compare across both scopes.
        foreach (var group in ShortcutRows.Where(r => r.Gesture.Length > 0)
                     .GroupBy(r => Shortcuts.TryParse(r.Gesture, out var g) ? g!.GetDisplayStringForCulture(System.Globalization.CultureInfo.InvariantCulture) : r.Gesture,
                         StringComparer.OrdinalIgnoreCase))
        {
            var rows = group.ToList();
            if (rows.Count < 2) continue;
            // Same command bound twice (e.g. Close tab + alternative) is fine only for different gestures.
            foreach (var r in rows)
                r.Conflict = "Also used by: " + string.Join(", ", rows.Where(o => o != r).Select(o => o.Name));
        }
        // The file browser's Ctrl+F (filter) intentionally overrides the main Ctrl+F inside the browser.
        foreach (var r in ShortcutRows.Where(r => r.Conflict is not null))
        {
            var others = ShortcutRows.Where(o => o != r && o.Gesture == r.Gesture).ToList();
            if (others.All(o => o.Definition.Scope != r.Definition.Scope)) r.Conflict = null;
        }
        HasConflicts = ShortcutRows.Any(r => r.Conflict is not null);
    }

    [RelayCommand]
    private void ResetAllShortcuts()
    {
        foreach (var r in ShortcutRows) r.Gesture = r.Definition.DefaultGesture;
    }

    [RelayCommand]
    private void OpenLogFolder()
    {
        var dir = string.IsNullOrWhiteSpace(LogDirectory) ? AppPaths.DefaultLogDirectory : LogDirectory;
        Directory.CreateDirectory(dir);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{dir}\"") { UseShellExecute = true });
    }

    /// <summary>Saves everything. Returns an error to show, or null.</summary>
    public string? Apply()
    {
        if (HasConflicts) return "Two commands share the same shortcut. Change one of them first.";
        if (!string.IsNullOrWhiteSpace(LogDirectory))
        {
            try { Directory.CreateDirectory(LogDirectory); }
            catch (Exception ex) { return "The log folder can't be used: " + ex.Message; }
        }

        _settings.Theme = Theme;
        _settings.ListFontSize = ListFontSize;
        _settings.TerminalFontSize = TerminalFontSize;
        _settings.MinimizeToTray = MinimizeToTray;
        _settings.CloseToTray = CloseToTray;
        _settings.AppLogging = AppLogging;
        _settings.SessionLogging = SessionLogging;
        _settings.LogDirectory = string.IsNullOrWhiteSpace(LogDirectory) ? null : LogDirectory.Trim();

        ThemeManager.Apply(_settings);
        AppLog.Configure(_settings.LogDirectory, _settings.AppLogging);
        Shortcuts.Save(ShortcutRows.Where(r => r.IsCustom).ToDictionary(r => r.Definition.Id, r => r.Gesture));
        _save();
        AppLog.Info("Settings saved");
        return null;
    }

    /// <summary>Undo live previews when the window is cancelled.</summary>
    public void Revert()
    {
        ThemeManager.Apply(_settings);
    }
}
