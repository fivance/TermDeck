using System.Windows;
using TermDeck.App.Services;

namespace TermDeck.App.Views;

public partial class InputDialog : Window
{
    private readonly Func<string, string?>? _validate;

    public InputDialog(string title, string message, string initialText, Func<string, string?>? validate)
    {
        InitializeComponent();
        NativeMethods.UseDarkTitleBar(this);
        Title = title;
        MessageText.Text = message;
        ValueBox.Text = initialText;
        ValueBox.SelectAll();
        _validate = validate;
    }

    public string Value => ValueBox.Text;

    private void OnOk(object sender, RoutedEventArgs e)
    {
        var error = _validate?.Invoke(Value);
        if (error is not null)
        {
            ErrorText.Text = error;
            ErrorText.Visibility = Visibility.Visible;
            ValueBox.Focus();
            return;
        }
        DialogResult = true;
    }
}
