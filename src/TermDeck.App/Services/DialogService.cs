using System.Windows;
using Microsoft.Win32;
using TermDeck.App.ViewModels;
using TermDeck.App.Views;
using TermDeck.Core.Credentials;
using TermDeck.Core.Keys;
using TermDeck.Core.Models;
using TermDeck.Core.Security;
using TermDeck.Core.Ssh;

namespace TermDeck.App.Services;

public sealed class DialogService : IDialogService
{
    private readonly ISecretProtector _protector;
    private readonly KeyStore _keys;
    private readonly KnownHostsStore _knownHosts;
    private readonly CredentialStore _credentials;

    public DialogService(ISecretProtector protector, KeyStore keys, KnownHostsStore knownHosts, CredentialStore credentials)
    {
        _credentials = credentials;
        _protector = protector;
        _keys = keys;
        _knownHosts = knownHosts;
    }

    /// <summary>How many connections use a key (set by the main view model).</summary>
    public Func<Guid, int> KeyUsage { get; set; } = _ => 0;

    private static Window? Owner =>
        Application.Current.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive) ?? Application.Current.MainWindow;

    public Bookmark? EditBookmark(Bookmark draft, IEnumerable<string> knownFolders, bool isNew)
    {
        var vm = new BookmarkEditorViewModel(draft, knownFolders, isNew, _protector, _keys.Keys,
            manageKeys: () => { ShowKeyManager(); return _keys.Keys; },
            _credentials.Items,
            manageCredentials: () => { ShowCredentialManager(); return _credentials.Items; });
        var window = new BookmarkEditorWindow { DataContext = vm, Owner = Owner };
        return window.ShowDialog() == true ? vm.Result : null;
    }

    public string? Prompt(string title, string message, string initialText, Func<string, string?>? validate = null)
    {
        var window = new InputDialog(title, message, initialText, validate) { Owner = Owner };
        return window.ShowDialog() == true ? window.Value.Trim() : null;
    }

    public (string Password, bool Save)? PromptPassword(string title, string message, bool offerSave)
    {
        var window = new PasswordDialog(title, message, offerSave) { Owner = Owner };
        return window.ShowDialog() == true ? (window.Password, window.Save) : null;
    }

    public string? PromptNewPassword(string title, string message, string okText)
    {
        var window = new PasswordDialog(title, message, offerSave: false, confirm: true, okText: okText) { Owner = Owner, Width = 360 };
        return window.ShowDialog() == true ? window.Password : null;
    }

    public void ShowCredentialManager()
    {
        var vm = new CredentialManagerViewModel(_credentials, _protector, _keys, this, CredentialUsage);
        new CredentialManagerWindow { DataContext = vm, Owner = Owner }.ShowDialog();
    }

    /// <summary>How many connections use a credential (set by the main view model).</summary>
    public Func<Guid, int> CredentialUsage { get; set; } = _ => 0;

    /// <summary>Opens the settings window (set by the main view model).</summary>
    public Action? SettingsHandler { get; set; }

    public void ShowSettings() => SettingsHandler?.Invoke();

    public string? PromptSecret(string title, string message, bool echo)
    {
        if (echo)
        {
            var window = new InputDialog(title, message, "", null) { Owner = Owner };
            return window.ShowDialog() == true ? window.Value : null;
        }
        return PromptPassword(title, message, offerSave: false)?.Password;
    }

    public bool ConfirmHostKey(HostKeyCheck check)
    {
        var target = check.Port == 22 ? check.Host : $"{check.Host}:{check.Port}";
        if (check.Status == HostKeyStatus.Changed)
        {
            var text =
                $"WARNING: the host key for {target} has CHANGED.\n\n" +
                "Someone could be impersonating the server, or the server was reinstalled.\n\n" +
                $"Key type: {check.KeyType}\n" +
                $"Saved fingerprint:  SHA256:{check.PreviousFingerprint}\n" +
                $"New fingerprint:    SHA256:{check.Fingerprint}\n\n" +
                "Only continue if you know why the key changed. Trust the new key and connect?";
            return MessageBox.Show(Owner!, text, "Host key changed", MessageBoxButton.YesNo,
                MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;
        }

        var message =
            $"First connection to {target}.\n\n" +
            $"Key type: {check.KeyType}\n" +
            $"Fingerprint: SHA256:{check.Fingerprint}\n\n" +
            "If this matches the server's fingerprint, choose Yes to save the key and connect.";
        return MessageBox.Show(Owner!, message, "Trust this server?", MessageBoxButton.YesNo,
            MessageBoxImage.Question, MessageBoxResult.Yes) == MessageBoxResult.Yes;
    }

    public void ShowKeyManager()
    {
        var vm = new KeyManagerViewModel(_keys, _knownHosts, _protector, this, KeyUsage);
        new KeyManagerWindow { DataContext = vm, Owner = Owner }.ShowDialog();
    }

    public TermDeck.Core.Files.ConflictChoice AskConflict(TermDeck.Core.Files.TransferConflict conflict)
    {
        var window = new ConflictDialog(conflict) { Owner = Owner };
        window.ShowDialog();
        return window.Choice;
    }

    public string? OpenFile(string title, string filter)
    {
        var dialog = new OpenFileDialog { Title = title, Filter = filter, CheckFileExists = true };
        var ssh = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".ssh");
        if (Directory.Exists(ssh)) dialog.InitialDirectory = ssh;
        return dialog.ShowDialog(Owner) == true ? dialog.FileName : null;
    }

    public string? SaveFile(string title, string filter, string fileName)
    {
        var dialog = new SaveFileDialog { Title = title, Filter = filter, FileName = fileName };
        return dialog.ShowDialog(Owner) == true ? dialog.FileName : null;
    }

    public bool Confirm(string message, string title) =>
        MessageBox.Show(Owner!, message, title,
            MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;

    public void ShowInfo(string message, string title) =>
        MessageBox.Show(Owner!, message, title, MessageBoxButton.OK, MessageBoxImage.Information);

    public void ShowError(string message, string title) =>
        MessageBox.Show(Owner!, message, title, MessageBoxButton.OK, MessageBoxImage.Warning);
}
