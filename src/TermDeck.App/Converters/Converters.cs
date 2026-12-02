using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using TermDeck.Core.Models;

namespace TermDeck.App.Converters;

public sealed class DepthToIndentConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value is int depth ? depth * 14.0 : 0.0;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

public sealed class TypeToGlyphConverter : IValueConverter
{
    public static string Glyph(ConnectionType type) => type switch
    {
        ConnectionType.Ssh => "",        // CommandPrompt
        ConnectionType.Sftp => "",       // Folder
        ConnectionType.Rdp => "",        // TVMonitor
        ConnectionType.TeamViewer => "", // People
        _ => "",
    };

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value is ConnectionType t ? Glyph(t) : "";

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

public sealed class TypeToBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var key = value is ConnectionType t ? t switch
        {
            ConnectionType.Ssh => "SshBrush",
            ConnectionType.Sftp => "SftpBrush",
            ConnectionType.Rdp => "RdpBrush",
            ConnectionType.TeamViewer => "TeamViewerBrush",
            _ => "TextBrush",
        } : "TextBrush";
        return Application.Current.TryFindResource(key) as Brush ?? Brushes.White;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

/// <summary>Looks up a brush by resource key (used for status dots).</summary>
public sealed class ResourceKeyToBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value is string key && Application.Current.TryFindResource(key) is Brush b ? b : Brushes.Transparent;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

/// <summary>"#RRGGBB" → brush (transparent for null).</summary>
public sealed class HexToBrushConverter : System.Windows.Data.IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture)
        => TermDeck.App.ViewModels.TabColors.Solid(value as string) ?? (object)Brushes.Transparent;

    public object ConvertBack(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture)
        => throw new NotSupportedException();
}
