using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TermDeck.Core.Credentials;
using TermDeck.Core.Keys;
using TermDeck.Core.Models;
using TermDeck.Core.Security;

namespace TermDeck.App.ViewModels;

public sealed record Option<T>(T Value, string Label);

public sealed partial class BookmarkEditorViewModel : ObservableObject
{
    private readonly Bookmark _draft;
    private readonly ISecretProtector _protector;
    private readonly Func<IReadOnlyList<SshKey>>? _manageKeys;

    private readonly Func<IReadOnlyList<Credential>>? _manageCredentials;

    public BookmarkEditorViewModel(Bookmark draft, IEnumerable<string> knownFolders, bool isNew, ISecretProtector protector,
        IReadOnlyList<SshKey> keys, Func<IReadOnlyList<SshKey>>? manageKeys,
        IReadOnlyList<Credential>? credentials = null, Func<IReadOnlyList<Credential>>? manageCredentials = null)
    {
        _manageCredentials = manageCredentials;
        _selectedCredentialId = draft.CredentialId;
        LoadCredentialOptions(credentials ?? Array.Empty<Credential>());
        _tabColor = draft.TabColor;
        _tabBorderColor = draft.TabBorderColor;
        _manageKeys = manageKeys;
        _selectedKeyId = draft.KeyId;
        LoadKeyOptions(keys);
        _draft = draft;
        _protector = protector;
        IsNew = isNew;
        Folders = knownFolders.ToList();

        _type = draft.Type;
        _name = draft.Name;
        _folder = draft.Folder;
        _host = draft.Host;
        _port = draft.Port > 0 ? draft.Port.ToString(CultureInfo.InvariantCulture) : "";
        _username = draft.Username;
        _auth = draft.Auth;
        _domain = draft.Domain ?? "";
        _teamViewerId = draft.TeamViewerId ?? "";
        _notes = draft.Notes;
        HasStoredPassword = draft.HasPassword;
    }

    public bool IsNew { get; }

    public string WindowTitle => IsNew ? "New connection" : "Edit connection";

    public IReadOnlyList<string> Folders { get; }

    public IReadOnlyList<Option<ConnectionType>> Types { get; } =
        Enum.GetValues<ConnectionType>().Select(t => new Option<ConnectionType>(t, ConnectionDefaults.DisplayName(t))).ToList();

    public IReadOnlyList<Option<AuthMethod>> AuthMethods { get; } = new[]
    {
        new Option<AuthMethod>(AuthMethod.Password, "Password"),
        new Option<AuthMethod>(AuthMethod.Key, "SSH key"),
    };

    public ObservableCollection<Option<Guid?>> KeyOptions { get; } = new();

    // ---------- Saved credential ----------

    public ObservableCollection<Option<Guid?>> CredentialOptions { get; } = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UsesCredential), nameof(ShowLoginFields), nameof(ShowPassword), nameof(ShowKeyPicker),
        nameof(ShowAuthPicker), nameof(ShowDomain))]
    private Guid? _selectedCredentialId;

    public bool UsesCredential => SelectedCredentialId is not null;
    public bool ShowLoginFields => !UsesCredential;

    private void LoadCredentialOptions(IReadOnlyList<Credential> credentials)
    {
        CredentialOptions.Clear();
        CredentialOptions.Add(new Option<Guid?>(null, "None: enter the login below"));
        foreach (var c in credentials.OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase))
            CredentialOptions.Add(new Option<Guid?>(c.Id, $"{c.Name}  ({c.Summary})"));
    }

    [RelayCommand]
    private void ManageCredentials()
    {
        if (_manageCredentials is null) return;
        var keep = SelectedCredentialId;
        var list = _manageCredentials();
        LoadCredentialOptions(list);
        SelectedCredentialId = list.Any(c => c.Id == keep) ? keep : null;
    }

    // ---------- Tab colours ----------

    public IReadOnlyList<Option<string?>> ColorOptions { get; } =
        new[] { new Option<string?>(null, "None") }
            .Concat(TabColors.Palette.Select(p => new Option<string?>(p.Hex, p.Name))).ToList();

    [ObservableProperty] private string? _tabColor;
    [ObservableProperty] private string? _tabBorderColor;

    [ObservableProperty]
    private Guid? _selectedKeyId;

    public bool HasKeys => KeyOptions.Count > 0;

    private void LoadKeyOptions(IReadOnlyList<SshKey> keys)
    {
        KeyOptions.Clear();
        foreach (var k in keys.OrderBy(k => k.Name, StringComparer.CurrentCultureIgnoreCase))
            KeyOptions.Add(new Option<Guid?>(k.Id, $"{k.Name}  ({k.DisplayType})"));
        OnPropertyChanged(nameof(HasKeys));
    }

    [RelayCommand]
    private void ManageKeys()
    {
        if (_manageKeys is null) return;
        var selected = SelectedKeyId;
        var keys = _manageKeys();
        LoadKeyOptions(keys);
        // Keep the selection; if nothing was picked and there's exactly one key, pick it.
        SelectedKeyId = keys.Any(k => k.Id == selected) ? selected : keys.Count == 1 ? keys[0].Id : null;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UsesHost), nameof(UsesAuth), nameof(IsRdp), nameof(IsTeamViewer),
        nameof(ShowPassword), nameof(ShowKeyPicker), nameof(PasswordLabel), nameof(ShowAuthPicker), nameof(ShowDomain))]
    private ConnectionType _type;

    [ObservableProperty] private string _name;
    [ObservableProperty] private string _folder;
    [ObservableProperty] private string _host;
    [ObservableProperty] private string _port;
    [ObservableProperty] private string _username;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowPassword), nameof(ShowKeyPicker))]
    private AuthMethod _auth;

    [ObservableProperty] private string _domain;
    [ObservableProperty] private string _teamViewerId;
    [ObservableProperty] private string _notes;
    [ObservableProperty] private bool _clearPassword;
    [ObservableProperty] private string? _error;

    /// <summary>Set from the PasswordBox (which can't be data-bound for security reasons).</summary>
    public string NewPassword { get; set; } = "";

    public bool HasStoredPassword { get; }

    public bool UsesHost => ConnectionDefaults.UsesHost(Type);
    public bool UsesAuth => ConnectionDefaults.UsesKeyAuth(Type);
    public bool IsRdp => Type == ConnectionType.Rdp;
    public bool IsTeamViewer => Type == ConnectionType.TeamViewer;
    public bool ShowPassword => !UsesCredential && (!UsesAuth || Auth == AuthMethod.Password);
    public bool ShowKeyPicker => !UsesCredential && UsesAuth && Auth == AuthMethod.Key;
    public bool ShowAuthPicker => !UsesCredential && UsesAuth;
    public bool ShowDomain => !UsesCredential && IsRdp;
    public string PasswordLabel => IsTeamViewer ? "TeamViewer password (optional)" : "Password (optional, saved encrypted)";

    public Bookmark? Result { get; private set; }

    partial void OnTypeChanged(ConnectionType oldValue, ConnectionType newValue)
    {
        var oldDefault = ConnectionDefaults.DefaultPort(oldValue);
        if (string.IsNullOrWhiteSpace(Port) || Port == oldDefault.ToString(CultureInfo.InvariantCulture))
        {
            var newDefault = ConnectionDefaults.DefaultPort(newValue);
            Port = newDefault > 0 ? newDefault.ToString(CultureInfo.InvariantCulture) : "";
        }
    }

    /// <summary>Validates input and builds <see cref="Result"/>. Returns false with <see cref="Error"/> set.</summary>
    public bool TrySave()
    {
        Error = Validate(out var port);
        if (Error is not null) return false;

        var b = _draft.Clone();
        b.Type = Type;
        b.Folder = Bookmark.NormalizeFolder(Folder);
        b.Username = Username.Trim();
        b.Notes = Notes.Trim();

        if (UsesHost)
        {
            b.Host = Host.Trim();
            b.Port = port;
        }
        else
        {
            b.Host = "";
            b.Port = 0;
        }

        b.TabColor = TabColors.Normalize(TabColor);
        b.TabBorderColor = TabColors.Normalize(TabBorderColor);
        b.CredentialId = SelectedCredentialId;
        if (UsesCredential)
        {
            // The credential supplies the login; keep the old fields untouched so removing the credential restores them.
            b.Name = string.IsNullOrWhiteSpace(Name) ? (IsTeamViewer ? "TeamViewer " + b.TeamViewerId : b.Host) : Name.Trim();
            b.Domain = _draft.Domain;
            b.TeamViewerId = IsTeamViewer ? TeamViewerId.Replace(" ", "") : null;
            if (IsTeamViewer) b.Name = string.IsNullOrWhiteSpace(Name) ? "TeamViewer " + b.TeamViewerId : Name.Trim();
            Result = b;
            return true;
        }

        b.Auth = UsesAuth ? Auth : AuthMethod.Password;
        b.KeyId = ShowKeyPicker ? SelectedKeyId : null;
        b.Domain = IsRdp && !string.IsNullOrWhiteSpace(Domain) ? Domain.Trim() : null;
        b.TeamViewerId = IsTeamViewer ? TeamViewerId.Replace(" ", "") : null;

        if (ClearPassword) b.ProtectedPassword = null;
        if (!string.IsNullOrEmpty(NewPassword)) b.ProtectedPassword = _protector.Protect(NewPassword);
        if (!ShowPassword) b.ProtectedPassword = null;

        b.Name = string.IsNullOrWhiteSpace(Name)
            ? (IsTeamViewer ? "TeamViewer " + b.TeamViewerId : b.Host)
            : Name.Trim();

        Result = b;
        return true;
    }

    private string? Validate(out int port)
    {
        port = 0;
        if (IsTeamViewer)
        {
            var id = TeamViewerId.Replace(" ", "");
            if (id.Length == 0) return "Enter the TeamViewer ID.";
            if (!id.All(char.IsDigit)) return "The TeamViewer ID should contain only digits.";
            return null;
        }

        if (string.IsNullOrWhiteSpace(Host)) return "Enter a host name or IP address.";
        if (Host.Trim().Any(char.IsWhiteSpace)) return "The host can't contain spaces.";
        if (!int.TryParse(Port, NumberStyles.None, CultureInfo.InvariantCulture, out port) || port is < 1 or > 65535)
            return "Port must be a number between 1 and 65535.";
        if (!UsesCredential && ShowKeyPicker && SelectedKeyId is null)
            return "Pick a key, or click \"Manage keys…\" to create or import one.";
        return null;
    }
}
