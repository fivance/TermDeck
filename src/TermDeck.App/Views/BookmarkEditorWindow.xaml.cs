using System.Windows;
using TermDeck.App.Services;
using TermDeck.App.ViewModels;

namespace TermDeck.App.Views;

public partial class BookmarkEditorWindow : Window
{
    public BookmarkEditorWindow()
    {
        InitializeComponent();
        NativeMethods.UseDarkTitleBar(this);
    }

    private BookmarkEditorViewModel Vm => (BookmarkEditorViewModel)DataContext;

    private void OnPasswordChanged(object sender, RoutedEventArgs e) => Vm.NewPassword = PasswordInput.Password;

    private void OnSave(object sender, RoutedEventArgs e)
    {
        if (Vm.TrySave()) DialogResult = true;
    }
}
