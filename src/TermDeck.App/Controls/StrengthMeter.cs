using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using TermDeck.Core.Security;

namespace TermDeck.App.Controls;

/// <summary>
/// A five-segment password strength bar with a label. Point <see cref="Target"/> at a PasswordBox
/// (or set <see cref="Password"/> directly). Hidden while the password is empty.
/// </summary>
public sealed class StrengthMeter : StackPanel
{
    private readonly UniformGrid _bars = new() { Rows = 1, Columns = 5, Height = 4 };
    private readonly TextBlock _label = new() { FontSize = 11, Margin = new Thickness(0, 3, 0, 0), TextWrapping = TextWrapping.Wrap };
    private readonly Border[] _segments = new Border[5];

    public static readonly DependencyProperty TargetProperty = DependencyProperty.Register(
        nameof(Target), typeof(PasswordBox), typeof(StrengthMeter), new PropertyMetadata(null, OnTargetChanged));

    public static readonly DependencyProperty PasswordProperty = DependencyProperty.Register(
        nameof(Password), typeof(string), typeof(StrengthMeter), new PropertyMetadata("", (d, _) => ((StrengthMeter)d).Update()));

    public PasswordBox? Target
    {
        get => (PasswordBox?)GetValue(TargetProperty);
        set => SetValue(TargetProperty, value);
    }

    public string Password
    {
        get => (string)GetValue(PasswordProperty);
        set => SetValue(PasswordProperty, value);
    }

    public StrengthMeter()
    {
        Margin = new Thickness(0, 6, 0, 0);
        for (var i = 0; i < 5; i++)
        {
            _segments[i] = new Border { CornerRadius = new CornerRadius(2), Margin = new Thickness(i == 0 ? 0 : 2, 0, 0, 0) };
            _segments[i].SetResourceReference(Border.BackgroundProperty, "BorderBrush");
            _bars.Children.Add(_segments[i]);
        }
        _label.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
        Children.Add(_bars);
        Children.Add(_label);
        Update();
    }

    private static void OnTargetChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var meter = (StrengthMeter)d;
        if (e.OldValue is PasswordBox old) old.PasswordChanged -= meter.OnPasswordChanged;
        if (e.NewValue is PasswordBox box)
        {
            box.PasswordChanged += meter.OnPasswordChanged;
            meter.Password = box.Password;
        }
    }

    private void OnPasswordChanged(object sender, RoutedEventArgs e) => Password = ((PasswordBox)sender).Password;

    private void Update()
    {
        var r = PasswordStrength.Evaluate(Password);
        Visibility = r.Level == StrengthLevel.None ? Visibility.Collapsed : Visibility.Visible;
        var lit = (int)r.Level; // 1..5
        var color = r.Level switch
        {
            StrengthLevel.VeryWeak => Color.FromRgb(0xE5, 0x53, 0x4B),
            StrengthLevel.Weak => Color.FromRgb(0xE8, 0x83, 0x3A),
            StrengthLevel.Fair => Color.FromRgb(0xD9, 0xB5, 0x3F),
            StrengthLevel.Strong => Color.FromRgb(0x4F, 0xAE, 0x5A),
            _ => Color.FromRgb(0x2E, 0x9E, 0x6B),
        };
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        for (var i = 0; i < 5; i++)
        {
            if (i < lit) _segments[i].Background = brush;
            else _segments[i].SetResourceReference(Border.BackgroundProperty, "BorderBrush");
        }
        _label.Text = r.Hint is null ? $"Strength: {r.Label}" : $"Strength: {r.Label}. {r.Hint}";
    }
}
