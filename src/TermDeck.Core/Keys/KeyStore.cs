using System.Text.Json;

namespace TermDeck.Core.Keys;

/// <summary>Saves the key manager's keys to keys.json. Private parts are already DPAPI-protected.</summary>
public sealed class KeyStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private readonly string _path;
    private List<SshKey>? _keys;

    public KeyStore(string path) => _path = path;

    public IReadOnlyList<SshKey> Keys => _keys ??= Load();

    public SshKey? Find(Guid? id) => id is null ? null : Keys.FirstOrDefault(k => k.Id == id);

    public void Add(SshKey key)
    {
        _keys ??= Load();
        _keys.Add(key);
        Save();
    }

    public void Remove(Guid id)
    {
        _keys ??= Load();
        _keys.RemoveAll(k => k.Id == id);
        Save();
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var tmp = _path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(_keys ?? new List<SshKey>(), Options));
        File.Move(tmp, _path, overwrite: true);
    }

    private List<SshKey> Load()
    {
        if (!File.Exists(_path)) return new List<SshKey>();
        return JsonSerializer.Deserialize<List<SshKey>>(File.ReadAllText(_path), Options) ?? new List<SshKey>();
    }
}
