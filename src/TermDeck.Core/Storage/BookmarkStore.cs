using System.Text.Json;
using System.Text.Json.Serialization;
using TermDeck.Core.Models;

namespace TermDeck.Core.Storage;

/// <summary>Loads and saves bookmarks as JSON. Writes are atomic (temp file + replace).</summary>
public sealed class BookmarkStore
{
    public const int CurrentVersion = 1;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly string _path;

    public BookmarkStore(string path) => _path = path;

    public string FilePath => _path;

    /// <summary>Set when the last load had to recover from a damaged file.</summary>
    public string? LastLoadWarning { get; private set; }

    public ConnectionLibrary Load()
    {
        LastLoadWarning = null;
        if (!File.Exists(_path)) return new ConnectionLibrary();

        try
        {
            var json = File.ReadAllText(_path);
            var file = JsonSerializer.Deserialize<BookmarkFile>(json, JsonOptions);
            var library = new ConnectionLibrary();
            library.Bookmarks.AddRange(file?.Bookmarks ?? new());
            foreach (var f in file?.Folders ?? new()) library.AddFolder(f);
            return library;
        }
        catch (JsonException ex)
        {
            var backup = _path + ".corrupt-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
            File.Move(_path, backup, overwrite: true);
            LastLoadWarning = $"Bookmarks file could not be read ({ex.Message}). It was moved to {backup}.";
            return new ConnectionLibrary();
        }
    }

    public void Save(ConnectionLibrary library)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var file = new BookmarkFile
        {
            Version = CurrentVersion,
            Folders = library.Folders.OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList(),
            Bookmarks = library.Bookmarks.ToList(),
        };
        var tmp = _path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(file, JsonOptions));
        File.Move(tmp, _path, overwrite: true);
    }

    private sealed class BookmarkFile
    {
        public int Version { get; set; } = CurrentVersion;
        public List<string> Folders { get; set; } = new();
        public List<Bookmark> Bookmarks { get; set; } = new();
    }
}
