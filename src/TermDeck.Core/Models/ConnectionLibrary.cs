namespace TermDeck.Core.Models;

/// <summary>
/// All saved connections plus the folder structure. Folders are kept explicitly so that
/// empty folders survive; a bookmark's folder (and all its parents) always exists too.
/// </summary>
public sealed class ConnectionLibrary
{
    private readonly HashSet<string> _folders = new(StringComparer.OrdinalIgnoreCase);

    public List<Bookmark> Bookmarks { get; } = new();

    /// <summary>Every folder path, including parents of bookmark folders.</summary>
    public IReadOnlyCollection<string> Folders
    {
        get
        {
            var all = new HashSet<string>(_folders, StringComparer.OrdinalIgnoreCase);
            foreach (var b in Bookmarks) AddWithParents(all, b.Folder);
            return all;
        }
    }

    public static string Combine(string parent, string name)
    {
        var n = Bookmark.NormalizeFolder(name);
        return parent.Length == 0 ? n : n.Length == 0 ? parent : parent + "/" + n;
    }

    public static string ParentOf(string path)
    {
        var slash = path.LastIndexOf('/');
        return slash < 0 ? "" : path[..slash];
    }

    public static string LeafName(string path) => path[(path.LastIndexOf('/') + 1)..];

    /// <summary>True if <paramref name="path"/> equals <paramref name="folder"/> or is inside it.</summary>
    public static bool IsSameOrInside(string path, string folder) =>
        folder.Length == 0 ||
        path.Equals(folder, StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith(folder + "/", StringComparison.OrdinalIgnoreCase);

    public bool FolderExists(string path) => path.Length == 0 || Folders.Contains(path, StringComparer.OrdinalIgnoreCase);

    public void AddFolder(string path)
    {
        path = Bookmark.NormalizeFolder(path);
        AddWithParents(_folders, path);
    }

    /// <summary>Renames or moves a folder (with everything inside it) to <paramref name="newPath"/>.</summary>
    public void MoveFolder(string oldPath, string newPath)
    {
        oldPath = Bookmark.NormalizeFolder(oldPath);
        newPath = Bookmark.NormalizeFolder(newPath);
        if (oldPath.Length == 0) throw new ArgumentException("The root can't be moved.", nameof(oldPath));
        if (newPath.Length == 0) throw new ArgumentException("A folder needs a name.", nameof(newPath));
        if (IsSameOrInside(newPath, oldPath) && !newPath.Equals(oldPath, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("A folder can't be moved into itself.");

        string Rebase(string p) => newPath + p[oldPath.Length..];

        var moved = _folders.Where(f => IsSameOrInside(f, oldPath)).ToList();
        foreach (var f in moved) _folders.Remove(f);
        foreach (var f in moved) AddWithParents(_folders, Rebase(f));
        AddWithParents(_folders, newPath);

        foreach (var b in Bookmarks.Where(b => IsSameOrInside(b.Folder, oldPath) && b.Folder.Length > 0))
            b.Folder = Rebase(b.Folder);
    }

    /// <summary>
    /// Deletes a folder. Its connections and subfolders move up to the parent folder,
    /// so nothing saved is lost.
    /// </summary>
    public void DeleteFolder(string path)
    {
        path = Bookmark.NormalizeFolder(path);
        if (path.Length == 0) return;
        var parent = ParentOf(path);

        string Rebase(string p) => Combine(parent, p[(path.Length + 1)..]);

        var inside = _folders.Where(f => IsSameOrInside(f, path)).ToList();
        foreach (var f in inside) _folders.Remove(f);
        foreach (var f in inside.Where(f => f.Length > path.Length)) AddWithParents(_folders, Rebase(f));
        if (parent.Length > 0) AddWithParents(_folders, parent);

        foreach (var b in Bookmarks)
        {
            if (b.Folder.Equals(path, StringComparison.OrdinalIgnoreCase)) b.Folder = parent;
            else if (IsSameOrInside(b.Folder, path)) b.Folder = Rebase(b.Folder);
        }
    }

    private static void AddWithParents(HashSet<string> set, string path)
    {
        while (path.Length > 0 && set.Add(path)) path = ParentOf(path);
    }
}
