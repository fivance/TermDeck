namespace TermDeck.Core.Files;

public sealed record FileEntry(
    string Name,
    string FullPath,
    bool IsDirectory,
    long Size,
    DateTime? Modified,
    string Permissions = "",
    bool IsLink = false,
    bool IsHidden = false);

/// <summary>A place files live: the local disk or an SFTP server.</summary>
public interface IFileSystem
{
    bool IsRemote { get; }

    string Combine(string directory, string name);

    /// <summary>Parent directory, or null at the top.</summary>
    string? Parent(string path);

    Task<string> GetHomeAsync(CancellationToken ct = default);

    Task<IReadOnlyList<FileEntry>> ListAsync(string path, CancellationToken ct = default);

    /// <summary>Info for one path, or null if it doesn't exist.</summary>
    Task<FileEntry?> StatAsync(string path, CancellationToken ct = default);

    Task CreateDirectoryAsync(string path, CancellationToken ct = default);

    Task RenameAsync(string from, string to, CancellationToken ct = default);

    /// <summary>Deletes a file, or a directory with everything in it.</summary>
    Task DeleteAsync(FileEntry entry, CancellationToken ct = default);
}
