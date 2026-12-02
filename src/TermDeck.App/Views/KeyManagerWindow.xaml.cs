using System.Windows;
using TermDeck.App.Services;

namespace TermDeck.App.Views;

public partial class KeyManagerWindow : Window
{
    public KeyManagerWindow()
    {
        InitializeComponent();
        NativeMethods.UseDarkTitleBar(this);
    }

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}
