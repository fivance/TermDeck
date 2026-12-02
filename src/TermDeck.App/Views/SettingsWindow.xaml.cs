using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using TermDeck.App.Services;
using TermDeck.App.ViewModels;

namespace TermDeck.App.Views;

public partial class SettingsWindow : Window
{
    private bool _saved;

    public SettingsWindow()
    {
        InitializeComponent();
        NativeMethods.UseDarkTitleBar(this);
        Loaded += (_, _) =>
        {
            var view = CollectionViewSource.GetDefaultView(ShortcutList.ItemsSource);
            view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(ShortcutRow.Group)));
        };
        Closed += (_, _) => { if (!_saved && DataContext is SettingsViewModel vm) vm.Revert(); };
    }

    private SettingsViewModel Vm => (SettingsViewModel)DataContext;

    private void OnShortcutKeyDown(object sender, KeyEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not ShortcutRow row) return;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.Tab && Keyboard.Modifiers == ModifierKeys.None) return; // keep Tab for moving between boxes
        if (key == Key.Escape && Keyboard.Modifiers == ModifierKeys.None) return;
        e.Handled = true;
        var text = Shortcuts.FromKeyPress(key, Keyboard.Modifiers);
        if (text is not null) row.Gesture = text;
    }

    private void OnBrowseLogFolder(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "Log folder" };
        if (dialog.ShowDialog(this) == true) Vm.LogDirectory = dialog.FolderName;
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        var error = Vm.Apply();
        if (error is not null)
        {
            ErrorText.Text = error;
            return;
        }
        _saved = true;
        DialogResult = true;
    }

    private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;
}
