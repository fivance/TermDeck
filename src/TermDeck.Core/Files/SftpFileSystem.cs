using Renci.SshNet;
using Renci.SshNet.Sftp;

namespace TermDeck.Core.Files;

/// <summary>Remote files over SFTP. Paths use '/'.</summary>
public sealed class SftpFileSystem : IFileSystem
{
    private readonly SftpClient _client;

    public SftpFileSystem(SftpClient client) => _client = client;

    public SftpClient Client => _client;

    public bool IsRemote => true;

    public static string CombinePath(string directory, string name) =>
        directory.EndsWith('/') ? directory + name : directory + "/" + name;

    public string Combine(string directory, string name) => CombinePath(directory, name);

    public string? Parent(string path)
    {
        var p = path.TrimEnd('/');
        if (p.Length == 0) return null;
        var slash = p.LastIndexOf('/');
        return slash <= 0 ? "/" : p[..slash];
    }

    public Task<string> GetHomeAsync(CancellationToken ct = default) => Task.FromResult(_client.WorkingDirectory);

    public async Task<IReadOnlyList<FileEntry>> ListAsync(string path, CancellationToken ct = default)
    {
        var result = new List<FileEntry>();
        await foreach (var f in _client.ListDirectoryAsync(path, ct).ConfigureAwait(false))
        {
            if (f.Name is "." or "..") continue;
            var isDir = f.IsDirectory;
            if (f.IsSymbolicLink)
            {
                try
                {
                    var target = await _client.GetAttributesAsync(f.FullName, ct).ConfigureAwait(false);
                    isDir = target.IsDirectory;
                }
                catch (Exception)
                {
                    // Broken link: show it as a file.
                }
            }
            result.Add(ToEntry(f, isDir));
        }
        return result;
    }

    public async Task<FileEntry?> StatAsync(string path, CancellationToken ct = default)
    {
        if (!await _client.ExistsAsync(path, ct).ConfigureAwait(false)) return null;
        var f = await _client.GetAsync(path, ct).ConfigureAwait(false);
        return ToEntry(f, f.IsDirectory);
    }

    public Task CreateDirectoryAsync(string path, CancellationToken ct = default) => _client.CreateDirectoryAsync(path, ct);

    public Task RenameAsync(string from, string to, CancellationToken ct = default) => _client.RenameFileAsync(from, to, ct);

    public async Task DeleteAsync(FileEntry entry, CancellationToken ct = default)
    {
        if (!entry.IsDirectory || entry.IsLink)
        {
            await _client.DeleteFileAsync(entry.FullPath, ct).ConfigureAwait(false);
            return;
        }
        foreach (var child in await ListAsync(entry.FullPath, ct).ConfigureAwait(false))
            await DeleteAsync(child, ct).ConfigureAwait(false);
        await _client.DeleteDirectoryAsync(entry.FullPath, ct).ConfigureAwait(false);
    }

    private static FileEntry ToEntry(ISftpFile f, bool isDir) => new(
        f.Name,
        f.FullName,
        isDir,
        isDir ? 0 : f.Length,
        f.LastWriteTime,
        Permissions(f, isDir),
        f.IsSymbolicLink,
        f.Name.StartsWith('.'));

    private static string Permissions(ISftpFile f, bool isDir)
    {
        char Bit(bool on, char c) => on ? c : '-';
        var type = f.IsSymbolicLink ? 'l' : isDir ? 'd' : '-';
        return string.Concat(type,
            Bit(f.OwnerCanRead, 'r'), Bit(f.OwnerCanWrite, 'w'), Bit(f.OwnerCanExecute, 'x'),
            Bit(f.GroupCanRead, 'r'), Bit(f.GroupCanWrite, 'w'), Bit(f.GroupCanExecute, 'x'),
            Bit(f.OthersCanRead, 'r'), Bit(f.OthersCanWrite, 'w'), Bit(f.OthersCanExecute, 'x'));
    }
}
