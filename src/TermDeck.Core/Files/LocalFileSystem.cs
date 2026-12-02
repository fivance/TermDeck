namespace TermDeck.Core.Files;

public sealed class LocalFileSystem : IFileSystem
{
    private static readonly EnumerationOptions ListOptions = new()
    {
        IgnoreInaccessible = true,
        AttributesToSkip = 0,
        RecurseSubdirectories = false,
    };

    public bool IsRemote => false;

    public string Combine(string directory, string name) => Path.Combine(directory, name);

    public string? Parent(string path) =>
        IsRoot(path) ? null : Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(path));

    private static bool IsRoot(string path) => Path.GetPathRoot(path) is { } root &&
        Path.TrimEndingDirectorySeparator(root).Equals(Path.TrimEndingDirectorySeparator(path), StringComparison.OrdinalIgnoreCase);

    public Task<string> GetHomeAsync(CancellationToken ct = default) =>
        Task.FromResult(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));

    public Task<IReadOnlyList<FileEntry>> ListAsync(string path, CancellationToken ct = default) => Task.Run(() =>
    {
        var dir = new DirectoryInfo(path);
        if (!dir.Exists) throw new DirectoryNotFoundException($"Folder not found: {path}");
        IReadOnlyList<FileEntry> list = dir.EnumerateFileSystemInfos("*", ListOptions).Select(ToEntry).ToList();
        return list;
    }, ct);

    public Task<FileEntry?> StatAsync(string path, CancellationToken ct = default)
    {
        FileSystemInfo info = Directory.Exists(path) ? new DirectoryInfo(path) : new FileInfo(path);
        return Task.FromResult(info.Exists ? ToEntry(info) : null);
    }

    public Task CreateDirectoryAsync(string path, CancellationToken ct = default)
    {
        Directory.CreateDirectory(path);
        return Task.CompletedTask;
    }

    public Task RenameAsync(string from, string to, CancellationToken ct = default) => Task.Run(() =>
    {
        if (Directory.Exists(from)) Directory.Move(from, to);
        else File.Move(from, to);
    }, ct);

    public Task DeleteAsync(FileEntry entry, CancellationToken ct = default) => Task.Run(() =>
    {
        if (entry.IsDirectory && !entry.IsLink) Directory.Delete(entry.FullPath, recursive: true);
        else if (entry.IsDirectory) Directory.Delete(entry.FullPath);
        else File.Delete(entry.FullPath);
    }, ct);

    private static FileEntry ToEntry(FileSystemInfo i)
    {
        var isDir = (i.Attributes & FileAttributes.Directory) != 0;
        return new FileEntry(
            i.Name,
            i.FullName,
            isDir,
            isDir ? 0 : ((FileInfo)i).Length,
            i.LastWriteTime,
            IsLink: i.LinkTarget is not null,
            IsHidden: (i.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0 || i.Name.StartsWith('.'));
    }
}
