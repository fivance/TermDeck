using System.Windows;
using Microsoft.Win32;
using TermDeck.Core.Storage;

namespace TermDeck.App.Services;

/// <summary>Switches between the dark and light colour sets and applies list font sizes, at runtime.</summary>
public static class ThemeManager
{
    public const string Dark = "Dark", Light = "Light", System = "System";

    private static string _setting = Dark;
    private static bool _listening;

    public static bool IsLight { get; private set; }

    /// <summary>Raised after colours change (terminals re-colour themselves).</summary>
    public static event Action? ThemeChanged;

    public static void Apply(AppSettings settings)
    {
        ApplyTheme(settings.Theme);
        ApplyListFontSize(settings.ListFontSize);
    }

    public static void ApplyTheme(string? setting)
    {
        _setting = setting is Light or System ? setting : Dark;
        if (_setting == System && !_listening)
        {
            _listening = true;
            SystemEvents.UserPreferenceChanged += (_, e) =>
            {
                if (e.Category == UserPreferenceCategory.General && _setting == System)
                    Application.Current?.Dispatcher.BeginInvoke(() => ApplyTheme(System));
            };
        }

        var light = _setting == Light || (_setting == System && WindowsUsesLightTheme());
        var name = light ? "Colors.Light.xaml" : "Colors.Dark.xaml";
        var source = new Uri($"pack://application:,,,/TermDeck;component/Themes/{name}", UriKind.Absolute);
        var merged = Application.Current.Resources.MergedDictionaries;
        var current = merged.FirstOrDefault(d => d.Source?.OriginalString.Contains("Colors.") == true);
        if (current?.Source?.OriginalString.EndsWith(name) == true && IsLight == light) return;

        var fresh = new ResourceDictionary { Source = source };
        if (current is null) merged.Insert(0, fresh);
        else merged[merged.IndexOf(current)] = fresh;
        IsLight = light;

        foreach (Window w in Application.Current.Windows) NativeMethods.ApplyTitleBarTheme(w);
        ThemeChanged?.Invoke();
    }

    public static void ApplyListFontSize(double size)
    {
        size = Math.Clamp(size, 9, 24);
        Application.Current.Resources["ListFontSize"] = size;
        Application.Current.Resources["ListSecondaryFontSize"] = Math.Max(8, size - 2);
    }

    private static bool WindowsUsesLightTheme()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is int v && v == 1;
        }
        catch
        {
            return false;
        }
    }
}
