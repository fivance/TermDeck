using System.Text.Json;

namespace TermDeck.Core.Storage;

/// <summary>Small UI preferences (sidebar state etc.), saved next to the bookmarks.</summary>
public sealed class AppSettings
{
    public bool SidebarVisible { get; set; } = true;
    public double SidebarWidth { get; set; } = 290;

    /// <summary>"Dark", "Light" or "System".</summary>
    public string Theme { get; set; } = "Dark";

    /// <summary>Font size of the connections tree and file lists.</summary>
    public double ListFontSize { get; set; } = 13;

    /// <summary>Font size new terminals start with.</summary>
    public double TerminalFontSize { get; set; } = 14;

    /// <summary>Command id → key gesture text (e.g. "Ctrl+Shift+Q"). Only changed shortcuts are stored; "" = no shortcut.</summary>
    public Dictionary<string, string> Shortcuts { get; set; } = new();

    public bool MinimizeToTray { get; set; }
    public bool CloseToTray { get; set; }

    /// <summary>Write the app log (connections, transfers, errors).</summary>
    public bool AppLogging { get; set; } = true;

    /// <summary>Save each terminal session's text to a file.</summary>
    public bool SessionLogging { get; set; }

    /// <summary>Where logs go; null = %LOCALAPPDATA%\TermDeck\logs.</summary>
    public string? LogDirectory { get; set; }

    /// <summary>Height of the terminal panel under the dual-pane file browser.</summary>
    public double FileBrowserTerminalHeight { get; set; } = 220;

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static string DefaultPath => Path.Combine(AppPaths.DataDirectory, "settings.json");

    public static AppSettings Load(string path)
    {
        try
        {
            return File.Exists(path)
                ? JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path), Options) ?? new AppSettings()
                : new AppSettings();
        }
        catch (Exception)
        {
            return new AppSettings();
        }
    }

    public void Save(string path)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(this, Options));
        }
        catch (IOException)
        {
            // Preferences are best-effort.
        }
    }
}
