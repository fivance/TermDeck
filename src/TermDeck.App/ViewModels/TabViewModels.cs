using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TermDeck.Core.Models;

namespace TermDeck.App.ViewModels;

/// <summary>One open tab. Each tab keeps its own view alive while other tabs are shown.</summary>
public abstract partial class TabViewModel : ObservableObject, IDisposable
{
    protected TabViewModel(Bookmark bookmark) => _bookmark = bookmark;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title), nameof(Type), nameof(Target), nameof(TypeName),
        nameof(TabTintBrush), nameof(TabAccentBrush), nameof(TabBorderBrush), nameof(HasTabBorder))]
    private Bookmark _bookmark;

    [ObservableProperty]
    private bool _isActive;

    public string Title => Bookmark.Name;
    /// <summary>What kind of tab this is (an SSH bookmark can also open as SFTP and vice versa).</summary>
    public virtual ConnectionType Type => Bookmark.Type;
    public string Target => Bookmark.Target;
    public string TypeName => ConnectionDefaults.DisplayName(Bookmark.Type);

    /// <summary>Resource key of the brush for the small status dot in the tab header.</summary>
    public virtual string StatusBrushKey => "MutedBrush";

    // ---------- Colours ----------

    public Brush? TabTintBrush => TabColors.Tint(Bookmark.TabColor);
    public Brush? TabAccentBrush => TabColors.Solid(Bookmark.TabColor);
    public Brush? TabBorderBrush => TabColors.Solid(Bookmark.TabBorderColor);
    public bool HasTabBorder => TabBorderBrush is not null;

    /// <summary>Raised when the user picks a new colour, so it can be saved.</summary>
    public event EventHandler? ColorsChanged;

    [RelayCommand]
    private void SetTabColor(string? hex)
    {
        Bookmark.TabColor = TabColors.Normalize(hex);
        RefreshColors();
        ColorsChanged?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void SetTabBorderColor(string? hex)
    {
        Bookmark.TabBorderColor = TabColors.Normalize(hex);
        RefreshColors();
        ColorsChanged?.Invoke(this, EventArgs.Empty);
    }

    public void RefreshColors()
    {
        OnPropertyChanged(nameof(TabTintBrush));
        OnPropertyChanged(nameof(TabAccentBrush));
        OnPropertyChanged(nameof(TabBorderBrush));
        OnPropertyChanged(nameof(HasTabBorder));
    }

    public event EventHandler? Disposed;

    public virtual void Dispose() => Disposed?.Invoke(this, EventArgs.Empty);
}

/// <summary>The colour swatches offered for tabs, and helpers to turn "#RRGGBB" into brushes.</summary>
public static class TabColors
{
    public sealed record Swatch(string Name, string Hex)
    {
        public Brush Brush => Solid(Hex)!;
    }

    public static IReadOnlyList<Swatch> Palette { get; } = new[]
    {
        new Swatch("Red", "#E5534B"),
        new Swatch("Orange", "#E8833A"),
        new Swatch("Yellow", "#D9B53F"),
        new Swatch("Green", "#4FAE5A"),
        new Swatch("Teal", "#2FB5D2"),
        new Swatch("Blue", "#3574F0"),
        new Swatch("Purple", "#A371F7"),
        new Swatch("Pink", "#DB61A2"),
        new Swatch("Grey", "#8C8F94"),
    };

    public static string? Normalize(string? hex)
    {
        if (string.IsNullOrWhiteSpace(hex)) return null;
        hex = hex.Trim();
        if (!hex.StartsWith('#')) hex = "#" + hex;
        return TryParse(hex, out _) ? hex.ToUpperInvariant() : null;
    }

    public static bool TryParse(string? hex, out Color color)
    {
        color = default;
        if (string.IsNullOrWhiteSpace(hex)) return false;
        try
        {
            var h = hex.Trim();
            if (!h.StartsWith('#')) h = "#" + h;
            if (h.Length != 7) return false;
            color = (Color)ColorConverter.ConvertFromString(h);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    public static Brush? Solid(string? hex)
    {
        if (!TryParse(hex, out var c)) return null;
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    public static Brush? Tint(string? hex)
    {
        if (!TryParse(hex, out var c)) return null;
        var b = new SolidColorBrush(Color.FromArgb(0x48, c.R, c.G, c.B));
        b.Freeze();
        return b;
    }
}
