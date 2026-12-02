using TermDeck.Core.Files;
using TermDeck.Core.Ssh;
using Xunit;

namespace TermDeck.Core.Tests;

/// <summary>SFTP tests against a real server; skipped unless TERMDECK_SSH_HOST etc. are set.</summary>
public class SftpIntegrationTests : IDisposable
{
    private static string? Env(string n) => Environment.GetEnvironmentVariable(n);
    private readonly string _local = Path.Combine(Path.GetTempPath(), "termdeck-sftp-" + Guid.NewGuid().ToString("N")[..8]);

    public void Dispose()
    {
        if (Directory.Exists(_local)) Directory.Delete(_local, true);
    }

    private static async Task<(SftpConnection, SftpFileSystem)> Connect()
    {
        var conn = new SftpConnection(new KnownHostsStore(Path.GetTempFileName())) { ConfirmHostKey = _ => true };
        var fs = await conn.ConnectAsync(Env("TERMDECK_SSH_HOST")!, int.Parse(Env("TERMDECK_SSH_PORT")!),
            new SshCredentials { Username = Env("TERMDECK_SSH_USER")!, Password = Env("TERMDECK_SSH_PASSWORD") });
        return (conn, fs);
    }

    [Fact]
    public async Task Upload_download_rename_delete_folder_tree()
    {
        if (Env("TERMDECK_SSH_HOST") is null) return;

        // Local tree: src/a.txt, src/sub/b.bin (300 KB), src/sub/deeper/c.txt
        var src = Path.Combine(_local, "src");
        Directory.CreateDirectory(Path.Combine(src, "sub", "deeper"));
        File.WriteAllText(Path.Combine(src, "a.txt"), "alpha ünï");
        var big = new byte[300_000];
        new Random(1).NextBytes(big);
        File.WriteAllBytes(Path.Combine(src, "sub", "b.bin"), big);
        File.WriteAllText(Path.Combine(src, "sub", "deeper", "c.txt"), "charlie");

        var (conn, remote) = await Connect();
        using (conn)
        {
            var home = await remote.GetHomeAsync();
            var work = remote.Combine(home, "td-" + Guid.NewGuid().ToString("N")[..8]);
            await remote.CreateDirectoryAsync(work);
            var runner = new TransferRunner(remote);
            var local = new LocalFileSystem();

            // Upload the folder.
            var up = new TransferJob(TransferDirection.Upload, (await local.StatAsync(src))!, work, deleteSourceAfter: false);
            await runner.RunAsync(up);
            Assert.True(up.Status == TransferStatus.Done, up.Error);
            Assert.Equal(3, up.FilesTotal);
            Assert.Equal(300_000 + new FileInfo(Path.Combine(src, "a.txt")).Length + 7, up.TotalBytes);
            Assert.Equal(up.TotalBytes, up.TransferredBytes);

            var listed = await remote.ListAsync(remote.Combine(work, "src"));
            Assert.Contains(listed, e => e.Name == "a.txt" && !e.IsDirectory);
            Assert.Contains(listed, e => e.Name == "sub" && e.IsDirectory && e.Permissions.StartsWith('d'));

            // Upload again: conflicts. Skip all.
            runner.ResolveConflict = _ => Task.FromResult(ConflictChoice.SkipAll);
            var again = new TransferJob(TransferDirection.Upload, (await local.StatAsync(src))!, work, false);
            await runner.RunAsync(again);
            Assert.Equal(TransferStatus.Done, again.Status);
            Assert.Equal(3, again.Skipped);

            // Download into a new local folder.
            var dl = Path.Combine(_local, "download");
            Directory.CreateDirectory(dl);
            var down = new TransferJob(TransferDirection.Download, (await remote.StatAsync(remote.Combine(work, "src")))!, dl, false);
            await runner.RunAsync(down);
            Assert.True(down.Status == TransferStatus.Done, down.Error);
            Assert.Equal("alpha ünï", File.ReadAllText(Path.Combine(dl, "src", "a.txt")));
            Assert.Equal(big, File.ReadAllBytes(Path.Combine(dl, "src", "sub", "b.bin")));
            Assert.Equal("charlie", File.ReadAllText(Path.Combine(dl, "src", "sub", "deeper", "c.txt")));
            Assert.Empty(Directory.GetFiles(dl, "*.termdeck-part", SearchOption.AllDirectories));

            // Rename, then move (download + delete source).
            await remote.RenameAsync(remote.Combine(work, "src"), remote.Combine(work, "renamed"));
            Assert.Null(await remote.StatAsync(remote.Combine(work, "src")));
            var moveTarget = Path.Combine(_local, "moved");
            Directory.CreateDirectory(moveTarget);
            var move = new TransferJob(TransferDirection.Download, (await remote.StatAsync(remote.Combine(work, "renamed")))!, moveTarget, deleteSourceAfter: true);
            await runner.RunAsync(move);
            Assert.True(move.Status == TransferStatus.Done, move.Error);
            Assert.True(File.Exists(Path.Combine(moveTarget, "renamed", "sub", "b.bin")));
            Assert.Null(await remote.StatAsync(remote.Combine(work, "renamed")));

            // Cancel before start.
            var cancelled = new TransferJob(TransferDirection.Upload, (await local.StatAsync(src))!, work, false);
            cancelled.Cancellation.Cancel();
            await runner.RunAsync(cancelled);
            Assert.Equal(TransferStatus.Cancelled, cancelled.Status);

            // Recursive delete of the work folder.
            await remote.DeleteAsync((await remote.StatAsync(work))!);
            Assert.Null(await remote.StatAsync(work));
        }
    }

    [Fact]
    public void Remote_path_helpers()
    {
        var fs = new SftpFileSystem(null!);
        Assert.Equal("/home/a/b", fs.Combine("/home/a", "b"));
        Assert.Equal("/b", fs.Combine("/", "b"));
        Assert.Equal("/home", fs.Parent("/home/a"));
        Assert.Equal("/", fs.Parent("/home"));
        Assert.Null(fs.Parent("/"));
    }

    [Fact]
    public async Task Local_file_system_basics()
    {
        var fs = new LocalFileSystem();
        Directory.CreateDirectory(_local);
        await fs.CreateDirectoryAsync(Path.Combine(_local, "x"));
        File.WriteAllText(Path.Combine(_local, "f.txt"), "hi");
        var list = await fs.ListAsync(_local);
        Assert.Contains(list, e => e.Name == "x" && e.IsDirectory);
        Assert.Contains(list, e => e.Name == "f.txt" && e.Size == 2);
        Assert.Equal(_local, fs.Parent(Path.Combine(_local, "x")));
        Assert.Null(fs.Parent(Path.GetPathRoot(_local)!));
        await fs.RenameAsync(Path.Combine(_local, "f.txt"), Path.Combine(_local, "g.txt"));
        await fs.DeleteAsync((await fs.StatAsync(Path.Combine(_local, "x")))!);
        Assert.Single(await fs.ListAsync(_local));
    }
}
