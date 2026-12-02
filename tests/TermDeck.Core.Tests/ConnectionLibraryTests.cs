using TermDeck.Core.Models;
using Xunit;

namespace TermDeck.Core.Tests;

public class ConnectionLibraryTests
{
    private static ConnectionLibrary Sample()
    {
        var lib = new ConnectionLibrary();
        lib.Bookmarks.Add(new Bookmark { Name = "web", Folder = "Work/Prod" });
        lib.Bookmarks.Add(new Bookmark { Name = "db", Folder = "Work/Prod/DB" });
        lib.Bookmarks.Add(new Bookmark { Name = "nas", Folder = "Home" });
        lib.AddFolder("Work/Staging");
        return lib;
    }

    private static string FolderOf(ConnectionLibrary lib, string name) => lib.Bookmarks.Single(b => b.Name == name).Folder;

    [Fact]
    public void Folders_include_explicit_and_bookmark_parents()
    {
        var f = Sample().Folders;
        Assert.Equal(new[] { "Home", "Work", "Work/Prod", "Work/Prod/DB", "Work/Staging" },
            f.OrderBy(x => x, StringComparer.Ordinal));
    }

    [Fact]
    public void Rename_folder_moves_subfolders_and_bookmarks()
    {
        var lib = Sample();
        lib.MoveFolder("Work/Prod", "Work/Production");

        Assert.Equal("Work/Production", FolderOf(lib, "web"));
        Assert.Equal("Work/Production/DB", FolderOf(lib, "db"));
        Assert.DoesNotContain("Work/Prod", lib.Folders);
        Assert.Contains("Work/Staging", lib.Folders);
    }

    [Fact]
    public void Move_folder_under_another()
    {
        var lib = Sample();
        lib.MoveFolder("Home", "Work/Home");
        Assert.Equal("Work/Home", FolderOf(lib, "nas"));
        Assert.DoesNotContain("Home", lib.Folders);
    }

    [Fact]
    public void Move_folder_into_itself_is_rejected()
    {
        var lib = Sample();
        Assert.Throws<InvalidOperationException>(() => lib.MoveFolder("Work", "Work/Prod/Work"));
    }

    [Fact]
    public void Similar_prefix_folders_are_not_touched()
    {
        var lib = Sample();
        lib.Bookmarks.Add(new Bookmark { Name = "other", Folder = "Workshop" });
        lib.MoveFolder("Work", "Job");
        Assert.Equal("Workshop", FolderOf(lib, "other"));
        Assert.Equal("Job/Prod", FolderOf(lib, "web"));
    }

    [Fact]
    public void Delete_folder_moves_contents_up_one_level()
    {
        var lib = Sample();
        lib.DeleteFolder("Work/Prod");

        Assert.Equal("Work", FolderOf(lib, "web"));
        Assert.Equal("Work/DB", FolderOf(lib, "db"));
        Assert.DoesNotContain("Work/Prod", lib.Folders);
        Assert.Contains("Work/Staging", lib.Folders);
        Assert.Equal(3, lib.Bookmarks.Count);
    }

    [Fact]
    public void Delete_top_level_empty_folder()
    {
        var lib = Sample();
        lib.AddFolder("Empty");
        lib.DeleteFolder("Empty");
        Assert.DoesNotContain("Empty", lib.Folders);
    }
}
