using TermDeck.Core.Models;
using TermDeck.Core.Storage;
using Xunit;

namespace TermDeck.Core.Tests;

public sealed class BookmarkStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "termdeck-tests-" + Guid.NewGuid());
    private string FilePath => Path.Combine(_dir, "bookmarks.json");

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public void Load_returns_empty_when_file_missing()
    {
        Assert.Empty(new BookmarkStore(FilePath).Load().Bookmarks);
    }

    [Fact]
    public void Save_then_load_round_trips_all_fields()
    {
        var store = new BookmarkStore(FilePath);
        var original = new Bookmark
        {
            Name = "web-01", Folder = "Work/Prod", Type = ConnectionType.Sftp, Host = "10.0.0.5", Port = 2222,
            Username = "deploy", Auth = AuthMethod.Key, KeyId = Guid.NewGuid(), ProtectedPassword = "abc=",
            Notes = "main box",
        };
        var tv = new Bookmark { Name = "Mum", Type = ConnectionType.TeamViewer, TeamViewerId = "123456789", Port = 0 };

        var lib = new ConnectionLibrary();
        lib.Bookmarks.AddRange(new[] { original, tv });
        lib.AddFolder("Home/Empty");
        store.Save(lib);
        var loadedLib = store.Load();
        var loaded = loadedLib.Bookmarks;
        Assert.Contains("Home/Empty", loadedLib.Folders);
        Assert.Contains("Work", loadedLib.Folders);

        Assert.Equal(2, loaded.Count);
        var b = loaded.Single(x => x.Id == original.Id);
        Assert.Equal("web-01", b.Name);
        Assert.Equal("Work/Prod", b.Folder);
        Assert.Equal(ConnectionType.Sftp, b.Type);
        Assert.Equal(2222, b.Port);
        Assert.Equal(AuthMethod.Key, b.Auth);
        Assert.Equal(original.KeyId, b.KeyId);
        Assert.Equal("abc=", b.ProtectedPassword);
        Assert.Equal("123456789", loaded.Single(x => x.Id == tv.Id).TeamViewerId);
        Assert.False(File.Exists(FilePath + ".tmp"));
    }

    [Fact]
    public void Enums_are_stored_as_names()
    {
        var store = new BookmarkStore(FilePath);
        var lib = new ConnectionLibrary();
        lib.Bookmarks.Add(new Bookmark { Type = ConnectionType.Rdp });
        store.Save(lib);
        Assert.Contains("\"Rdp\"", File.ReadAllText(FilePath));
    }

    [Fact]
    public void Corrupt_file_is_moved_aside_and_load_returns_empty()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(FilePath, "{ not json");
        var store = new BookmarkStore(FilePath);

        var loaded = store.Load();

        Assert.Empty(loaded.Bookmarks);
        Assert.NotNull(store.LastLoadWarning);
        Assert.False(File.Exists(FilePath));
        Assert.Single(Directory.GetFiles(_dir, "bookmarks.json.corrupt-*"));
    }
}
