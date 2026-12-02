using System.Text.Json;

namespace TermDeck.Core.Ssh;

public enum HostKeyStatus
{
    Trusted,
    Unknown,
    Changed,
}

public sealed class KnownHost
{
    public string Host { get; set; } = "";
    public int Port { get; set; }
    public string KeyType { get; set; } = "";
    public string Fingerprint { get; set; } = "";
    public DateTime AddedUtc { get; set; } = DateTime.UtcNow;
}

/// <summary>Remembers server host keys (like ~/.ssh/known_hosts) to detect impostor servers.</summary>
public sealed class KnownHostsStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private readonly string _path;
    private readonly object _lock = new();
    private List<KnownHost>? _hosts;

    public KnownHostsStore(string path) => _path = path;

    public IReadOnlyList<KnownHost> All
    {
        get { lock (_lock) return Hosts.ToList(); }
    }

    private List<KnownHost> Hosts => _hosts ??= Load();

    public (HostKeyStatus Status, KnownHost? Existing) Check(string host, int port, string keyType, string fingerprint)
    {
        lock (_lock)
        {
            var forHost = Hosts.Where(h => Same(h, host, port)).ToList();
            if (forHost.Any(h => h.KeyType == keyType && h.Fingerprint == fingerprint))
                return (HostKeyStatus.Trusted, null);
            var sameType = forHost.FirstOrDefault(h => h.KeyType == keyType);
            if (sameType is not null) return (HostKeyStatus.Changed, sameType);
            return (HostKeyStatus.Unknown, forHost.FirstOrDefault());
        }
    }

    /// <summary>Trusts this key, replacing any earlier key of the same type for the host.</summary>
    public void Trust(string host, int port, string keyType, string fingerprint)
    {
        lock (_lock)
        {
            Hosts.RemoveAll(h => Same(h, host, port) && h.KeyType == keyType);
            Hosts.Add(new KnownHost { Host = host, Port = port, KeyType = keyType, Fingerprint = fingerprint });
            Save();
        }
    }

    public void Remove(KnownHost entry)
    {
        lock (_lock)
        {
            Hosts.RemoveAll(h => Same(h, entry.Host, entry.Port) && h.KeyType == entry.KeyType);
            Save();
        }
    }

    private static bool Same(KnownHost h, string host, int port) =>
        h.Port == port && string.Equals(h.Host, host, StringComparison.OrdinalIgnoreCase);

    private void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var tmp = _path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(Hosts, Options));
        File.Move(tmp, _path, overwrite: true);
    }

    private List<KnownHost> Load()
    {
        try
        {
            return File.Exists(_path)
                ? JsonSerializer.Deserialize<List<KnownHost>>(File.ReadAllText(_path), Options) ?? new()
                : new();
        }
        catch (JsonException)
        {
            return new();
        }
    }
}
