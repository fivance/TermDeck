using System.Windows;
using TermDeck.App.Services;
using TermDeck.App.ViewModels;

namespace TermDeck.App.Views;

public partial class CredentialManagerWindow : Window
{
    public CredentialManagerWindow()
    {
        InitializeComponent();
        NativeMethods.UseDarkTitleBar(this);
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is CredentialManagerViewModel old) old.PasswordReset -= ResetPassword;
            if (e.NewValue is CredentialManagerViewModel vm) vm.PasswordReset += ResetPassword;
        };
    }

    private void ResetPassword() => PasswordInput.Password = "";

    private void OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        if (DataContext is CredentialManagerViewModel vm) vm.NewPassword = PasswordInput.Password;
    }

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}
