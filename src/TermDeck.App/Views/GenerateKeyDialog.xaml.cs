using System.Windows;
using TermDeck.App.Services;
using TermDeck.Core.Keys;

namespace TermDeck.App.Views;

public partial class GenerateKeyDialog : Window
{
    public GenerateKeyDialog()
    {
        InitializeComponent();
        NativeMethods.UseDarkTitleBar(this);
        CommentBox.Text = Environment.UserName + "@" + Environment.MachineName;
    }

    public string KeyName => NameBox.Text.Trim();

    public string Comment => CommentBox.Text.Trim();

    public KeyAlgorithm Algorithm => AlgorithmBox.SelectedIndex switch
    {
        1 => KeyAlgorithm.Rsa4096,
        2 => KeyAlgorithm.EcdsaP256,
        _ => KeyAlgorithm.Ed25519,
    };

    private void OnOk(object sender, RoutedEventArgs e)
    {
        if (KeyName.Length == 0)
        {
            ErrorText.Text = "Enter a name, e.g. \"Laptop\" or \"Work servers\".";
            ErrorText.Visibility = Visibility.Visible;
            return;
        }
        DialogResult = true;
    }
}
