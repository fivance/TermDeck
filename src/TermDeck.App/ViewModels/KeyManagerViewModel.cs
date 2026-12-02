using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TermDeck.App.Services;
using TermDeck.App.Views;
using TermDeck.Core.Keys;
using TermDeck.Core.Security;
using TermDeck.Core.Ssh;

namespace TermDeck.App.ViewModels;

public sealed partial class KeyManagerViewModel : ObservableObject
{
    private const string KeyFileFilter = "Private keys (*.*)|*.*|PuTTY keys (*.ppk)|*.ppk|PEM files (*.pem)|*.pem";

    private readonly KeyStore _store;
    private readonly KnownHostsStore _knownHosts;
    private readonly ISecretProtector _protector;
    private readonly IDialogService _dialogs;
    private readonly Func<Guid, int> _usage;

    public KeyManagerViewModel(KeyStore store, KnownHostsStore knownHosts, ISecretProtector protector,
        IDialogService dialogs, Func<Guid, int> usage)
    {
        _store = store;
        _knownHosts = knownHosts;
        _protector = protector;
        _dialogs = dialogs;
        _usage = usage;
        Reload();
        SelectedKey = Keys.FirstOrDefault();
    }

    public ObservableCollection<SshKey> Keys { get; } = new();

    public ObservableCollection<KnownHost> KnownHosts { get; } = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection), nameof(UsageText))]
    [NotifyCanExecuteChangedFor(nameof(CopyPublicKeyCommand), nameof(SavePublicKeyCommand),
        nameof(ExportPrivateKeyCommand), nameof(RenameCommand), nameof(DeleteCommand))]
    private SshKey? _selectedKey;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RemoveKnownHostCommand))]
    private KnownHost? _selectedKnownHost;

    [ObservableProperty]
    private string _notice = "";

    public bool HasSelection => SelectedKey is not null;

    public string UsageText => SelectedKey is null ? "" : _usage(SelectedKey.Id) switch
    {
        0 => "Not used by any connection yet",
        1 => "Used by 1 connection",
        var n => $"Used by {n} connections",
    };

    private bool CanActOnKey() => SelectedKey is not null;

    private void Reload(Guid? select = null)
    {
        Keys.Clear();
        foreach (var k in _store.Keys.OrderBy(k => k.Name, StringComparer.CurrentCultureIgnoreCase)) Keys.Add(k);
        KnownHosts.Clear();
        foreach (var h in _knownHosts.All.OrderBy(h => h.Host, StringComparer.OrdinalIgnoreCase).ThenBy(h => h.Port)) KnownHosts.Add(h);
        if (select is not null) SelectedKey = Keys.FirstOrDefault(k => k.Id == select);
    }

    [RelayCommand]
    private void Generate()
    {
        var dialog = new GenerateKeyDialog { Owner = Application.Current.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive) };
        if (dialog.ShowDialog() != true) return;

        var generated = SshKeyGenerator.Generate(dialog.Algorithm, dialog.Comment);
        var key = new SshKey
        {
            Name = dialog.KeyName,
            KeyType = generated.KeyType,
            Bits = generated.Bits,
            Comment = dialog.Comment,
            PublicKey = SshKeyFormat.PublicKeyLine(generated.PublicBlob, dialog.Comment),
            Fingerprint = SshKeyFormat.Fingerprint(generated.PublicBlob),
            ProtectedPrivateKey = _protector.Protect(generated.PrivateKeyText),
            Origin = "Generated in TermDeck",
        };
        _store.Add(key);
        Reload(key.Id);
        Notice = "Key created. Copy the public key to the server's ~/.ssh/authorized_keys.";
    }

    [RelayCommand]
    private void Import()
    {
        var path = _dialogs.OpenFile("Import private key", KeyFileFilter);
        if (path is null) return;

        string text;
        try
        {
            text = File.ReadAllText(path);
        }
        catch (Exception ex)
        {
            _dialogs.ShowError(ex.Message, "Import key");
            return;
        }

        if (text.StartsWith("ssh-", StringComparison.Ordinal) || text.StartsWith("ecdsa-", StringComparison.Ordinal))
        {
            _dialogs.ShowError("That's a public key (.pub). Choose the private key file instead (usually the same name without .pub).", "Import key");
            return;
        }

        string? passphrase = null;
        LoadedKeyInfo info;
        while (true)
        {
            try
            {
                info = SshKeyLoader.Inspect(text, passphrase);
                break;
            }
            catch (PassphraseRequiredException)
            {
                passphrase = _dialogs.PromptPassword("Key passphrase", $"{Path.GetFileName(path)} is protected. Enter its passphrase:", offerSave: false)?.Password;
                if (passphrase is null) return;
            }
            catch (Exception ex)
            {
                var hint = passphrase is null ? "" : "\n\nIf the passphrase was wrong, try again.";
                _dialogs.ShowError($"Couldn't read this key: {ex.Message}{hint}", "Import key");
                return;
            }
        }

        var fingerprint = SshKeyFormat.Fingerprint(info.PublicBlob);
        if (_store.Keys.FirstOrDefault(k => k.Fingerprint == fingerprint) is { } existing)
        {
            Reload(existing.Id);
            Notice = $"This key is already in the list as \"{existing.Name}\".";
            return;
        }

        var name = _dialogs.Prompt("Import key", "Name for this key:", Path.GetFileNameWithoutExtension(path),
            v => string.IsNullOrWhiteSpace(v) ? "Enter a name." : null);
        if (name is null) return;

        var comment = Environment.UserName + "@" + Environment.MachineName;
        var key = new SshKey
        {
            Name = name,
            KeyType = info.KeyType,
            Bits = info.Bits,
            Comment = comment,
            PublicKey = SshKeyFormat.PublicKeyLine(info.PublicBlob, comment),
            Fingerprint = fingerprint,
            ProtectedPrivateKey = _protector.Protect(text),
            ProtectedPassphrase = passphrase is null ? null : _protector.Protect(passphrase),
            Origin = "Imported from " + path,
        };
        _store.Add(key);
        Reload(key.Id);
        Notice = "Key imported. TermDeck keeps an encrypted copy; the original file isn't needed any more.";
    }

    [RelayCommand(CanExecute = nameof(CanActOnKey))]
    private void CopyPublicKey()
    {
        try
        {
            Clipboard.SetText(SelectedKey!.PublicKey);
            Notice = "Public key copied. Paste it into ~/.ssh/authorized_keys on the server.";
        }
        catch (Exception ex)
        {
            _dialogs.ShowError("Couldn't use the clipboard: " + ex.Message, "Copy public key");
        }
    }

    [RelayCommand(CanExecute = nameof(CanActOnKey))]
    private void SavePublicKey()
    {
        var path = _dialogs.SaveFile("Save public key", "Public key (*.pub)|*.pub", SafeFileName(SelectedKey!.Name) + ".pub");
        if (path is null) return;
        File.WriteAllText(path, SelectedKey.PublicKey + "\n");
        Notice = "Saved " + path;
    }

    [RelayCommand(CanExecute = nameof(CanActOnKey))]
    private void ExportPrivateKey()
    {
        if (!_dialogs.Confirm("This writes the private key to a file in plain form (or with its original passphrase, " +
                              "if it was imported with one). Anyone with the file can log in as you.\n\nContinue?",
                "Export private key")) return;
        var path = _dialogs.SaveFile("Export private key", "All files (*.*)|*.*", SafeFileName(SelectedKey!.Name));
        if (path is null) return;
        File.WriteAllText(path, _protector.Unprotect(SelectedKey.ProtectedPrivateKey));
        Notice = "Exported to " + path;
    }

    [RelayCommand(CanExecute = nameof(CanActOnKey))]
    private void Rename()
    {
        var key = SelectedKey!;
        var name = _dialogs.Prompt("Rename key", "New name:", key.Name, v => string.IsNullOrWhiteSpace(v) ? "Enter a name." : null);
        if (name is null) return;
        key.Name = name;
        _store.Save();
        Reload(key.Id);
    }

    [RelayCommand(CanExecute = nameof(CanActOnKey))]
    private void Delete()
    {
        var key = SelectedKey!;
        var used = _usage(key.Id);
        var warning = used > 0 ? $"\n\n{used} connection(s) use this key and won't be able to log in until you pick another key." : "";
        if (!_dialogs.Confirm($"Delete the key \"{key.Name}\"?{warning}\n\nThis can't be undone unless you have a copy of the key file.", "Delete key"))
            return;
        _store.Remove(key.Id);
        Reload();
        SelectedKey = Keys.FirstOrDefault();
    }

    private bool CanRemoveKnownHost() => SelectedKnownHost is not null;

    [RelayCommand(CanExecute = nameof(CanRemoveKnownHost))]
    private void RemoveKnownHost()
    {
        _knownHosts.Remove(SelectedKnownHost!);
        Reload(SelectedKey?.Id);
        Notice = "Removed. You'll be asked to confirm the server's key on the next connection.";
    }

    private static string SafeFileName(string name) =>
        string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
}
