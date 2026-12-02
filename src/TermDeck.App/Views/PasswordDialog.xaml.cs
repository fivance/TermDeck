using System.Windows;
using TermDeck.App.Services;

namespace TermDeck.App.Views;

public partial class PasswordDialog : Window
{
    private readonly bool _confirm;

    /// <param name="confirm">Ask twice (for choosing a new password / passphrase).</param>
    public PasswordDialog(string title, string message, bool offerSave, bool confirm = false, string okText = "Connect")
    {
        InitializeComponent();
        NativeMethods.UseDarkTitleBar(this);
        Title = title;
        MessageText.Text = message;
        _confirm = confirm;
        SaveBox.Visibility = offerSave ? Visibility.Visible : Visibility.Collapsed;
        ConfirmPanel.Visibility = confirm ? Visibility.Visible : Visibility.Collapsed;
        OkButton.Content = okText;
    }

    public string Password => PasswordInput.Password;

    public bool Save => SaveBox.IsChecked == true;

    private void OnOk(object sender, RoutedEventArgs e)
    {
        if (_confirm)
        {
            string? error = Password.Length == 0 ? "Enter a passphrase."
                : Password != ConfirmInput.Password ? "The two entries don't match." : null;
            if (error is not null)
            {
                ErrorText.Text = error;
                ErrorText.Visibility = Visibility.Visible;
                return;
            }
        }
        DialogResult = true;
    }
}
