using System.Text.Json;
using System.Text.Json.Serialization;
using TermDeck.Core.Models;

namespace TermDeck.Core.Credentials;

/// <summary>Saves credentials to credentials.json. Passwords are already DPAPI-protected.</summary>
public sealed class CredentialStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly string _path;
    private List<Credential>? _items;

    public CredentialStore(string path) => _path = path;

    public IReadOnlyList<Credential> Items => _items ??= Load();

    public event EventHandler? Changed;

    public Credential? Find(Guid? id) => id is null ? null : Items.FirstOrDefault(c => c.Id == id);

    /// <summary>Adds or replaces (by id).</summary>
    public void Upsert(Credential credential)
    {
        _items ??= Load();
        var i = _items.FindIndex(c => c.Id == credential.Id);
        if (i >= 0) _items[i] = credential;
        else _items.Add(credential);
        Save();
    }

    public void Remove(Guid id)
    {
        _items ??= Load();
        _items.RemoveAll(c => c.Id == id);
        Save();
    }

    /// <summary>
    /// The bookmark as it should be used to connect: login fields come from its credential when it has one.
    /// Returns the same instance when there is no credential.
    /// </summary>
    public Bookmark Apply(Bookmark b)
    {
        var c = Find(b.CredentialId);
        if (c is null) return b;
        var copy = b.Clone();
        copy.Username = c.Username;
        copy.ProtectedPassword = c.ProtectedPassword;
        if (b.Type == ConnectionType.Rdp && !string.IsNullOrWhiteSpace(c.Domain)) copy.Domain = c.Domain;
        if (ConnectionDefaults.UsesKeyAuth(b.Type))
        {
            copy.Auth = c.Auth;
            copy.KeyId = c.KeyId;
        }
        else
        {
            copy.Auth = AuthMethod.Password;
        }
        return copy;
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var tmp = _path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(_items ?? new List<Credential>(), Options));
        File.Move(tmp, _path, overwrite: true);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private List<Credential> Load()
    {
        if (!File.Exists(_path)) return new List<Credential>();
        try
        {
            return JsonSerializer.Deserialize<List<Credential>>(File.ReadAllText(_path), Options) ?? new List<Credential>();
        }
        catch (JsonException)
        {
            File.Copy(_path, _path + ".corrupt-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"), overwrite: true);
            return new List<Credential>();
        }
    }
}
