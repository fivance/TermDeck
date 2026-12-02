using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TermDeck.App.Services;
using TermDeck.Core.Credentials;
using TermDeck.Core.Keys;
using TermDeck.Core.Models;
using TermDeck.Core.Security;

namespace TermDeck.App.ViewModels;

/// <summary>Lists saved credentials and edits one at a time in the right-hand form.</summary>
public sealed partial class CredentialManagerViewModel : ObservableObject
{
    private readonly CredentialStore _store;
    private readonly ISecretProtector _protector;
    private readonly KeyStore _keys;
    private readonly IDialogService _dialogs;
    private readonly Func<Guid, int> _usage;

    public CredentialManagerViewModel(CredentialStore store, ISecretProtector protector, KeyStore keys,
        IDialogService dialogs, Func<Guid, int> usage)
    {
        _store = store;
        _protector = protector;
        _keys = keys;
        _dialogs = dialogs;
        _usage = usage;
        Reload(null);
        LoadKeys();
    }

    public ObservableCollection<Credential> Items { get; } = new();
    public ObservableCollection<Option<Guid?>> KeyOptions { get; } = new();

    public IReadOnlyList<Option<AuthMethod>> AuthMethods { get; } = new[]
    {
        new Option<AuthMethod>(AuthMethod.Password, "Password"),
        new Option<AuthMethod>(AuthMethod.Key, "SSH key (SSH / SFTP only)"),
    };

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection), nameof(UsageText))]
    [NotifyCanExecuteChangedFor(nameof(DeleteCommand), nameof(SaveCommand))]
    private Credential? _selected;

    public bool HasSelection => Selected is not null;

    public string UsageText
    {
        get
        {
            if (Selected is null) return "";
            var n = _usage(Selected.Id);
            return n switch { 0 => "Not used by any connection yet.", 1 => "Used by 1 connection.", _ => $"Used by {n} connections." };
        }
    }

    // Form fields
    [ObservableProperty] private string _name = "";
    [ObservableProperty] private string _username = "";
    [ObservableProperty] private string _domain = "";
    [ObservableProperty] private string _notes = "";
    [ObservableProperty] private bool _clearPassword;
    [ObservableProperty] private string? _notice;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowPassword), nameof(ShowKeyPicker))]
    private AuthMethod _auth;

    [ObservableProperty] private Guid? _selectedKeyId;
    [ObservableProperty] private bool _hasStoredPassword;

    public bool ShowPassword => Auth == AuthMethod.Password;
    public bool ShowKeyPicker => Auth == AuthMethod.Key;

    /// <summary>Set by the view from the PasswordBox.</summary>
    public string NewPassword { get; set; } = "";

    /// <summary>Raised so the view can clear the PasswordBox.</summary>
    public event Action? PasswordReset;

    partial void OnSelectedChanged(Credential? value)
    {
        Name = value?.Name ?? "";
        Username = value?.Username ?? "";
        Domain = value?.Domain ?? "";
        Notes = value?.Notes ?? "";
        Auth = value?.Auth ?? AuthMethod.Password;
        SelectedKeyId = value?.KeyId;
        HasStoredPassword = value?.HasPassword == true;
        ClearPassword = false;
        NewPassword = "";
        PasswordReset?.Invoke();
        Notice = null;
    }

    private void Reload(Guid? select)
    {
        Items.Clear();
        foreach (var c in _store.Items.OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase)) Items.Add(c);
        Selected = Items.FirstOrDefault(c => c.Id == select) ?? Items.FirstOrDefault();
    }

    private void LoadKeys()
    {
        KeyOptions.Clear();
        foreach (var k in _keys.Keys.OrderBy(k => k.Name, StringComparer.CurrentCultureIgnoreCase))
            KeyOptions.Add(new Option<Guid?>(k.Id, $"{k.Name}  ({k.DisplayType})"));
    }

    [RelayCommand]
    private void Add()
    {
        var c = new Credential { Name = "New credential", Username = Environment.UserName };
        _store.Upsert(c);
        Reload(c.Id);
        Notice = "Fill in the details and click Save.";
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void Save()
    {
        if (Selected is null) return;
        if (string.IsNullOrWhiteSpace(Name)) { Notice = "Enter a name."; return; }
        if (Auth == AuthMethod.Key && SelectedKeyId is null) { Notice = "Pick a key, or switch to password."; return; }

        var c = Selected.Clone();
        c.Name = Name.Trim();
        c.Username = Username.Trim();
        c.Domain = string.IsNullOrWhiteSpace(Domain) ? null : Domain.Trim();
        c.Notes = Notes.Trim();
        c.Auth = Auth;
        c.KeyId = Auth == AuthMethod.Key ? SelectedKeyId : null;
        if (ClearPassword) c.ProtectedPassword = null;
        if (!string.IsNullOrEmpty(NewPassword)) c.ProtectedPassword = _protector.Protect(NewPassword);
        _store.Upsert(c);
        Reload(c.Id);
        Notice = $"Saved \"{c.Name}\".";
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void Delete()
    {
        if (Selected is null) return;
        var used = _usage(Selected.Id);
        var msg = used == 0
            ? $"Delete the credential \"{Selected.Name}\"?"
            : $"Delete the credential \"{Selected.Name}\"?\n\n{used} connection(s) use it. They will ask for a login instead.";
        if (!_dialogs.Confirm(msg, "Delete credential")) return;
        _store.Remove(Selected.Id);
        Reload(null);
    }

    [RelayCommand]
    private void ManageKeys()
    {
        var keep = SelectedKeyId;
        _dialogs.ShowKeyManager();
        LoadKeys();
        SelectedKeyId = keep;
    }
}
