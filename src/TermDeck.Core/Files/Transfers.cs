using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using Renci.SshNet;

namespace TermDeck.Core.Files;

public enum TransferDirection
{
    Upload,
    Download,
}

public enum TransferStatus
{
    Queued,
    Running,
    Done,
    Failed,
    Cancelled,
}

public enum ConflictChoice
{
    Overwrite,
    Skip,
    OverwriteAll,
    SkipAll,
    Cancel,
}

public sealed record TransferConflict(string TargetPath, long SourceSize, DateTime? SourceModified, long TargetSize, DateTime? TargetModified);

/// <summary>
/// One queued copy (a file or a whole folder) between the local disk and the server.
/// Property changes may be raised from a background thread (WPF handles that for bindings).
/// </summary>
public sealed class TransferJob : INotifyPropertyChanged
{
    private readonly Stopwatch _clock = new();
    private long _lastReportTicks;
    private TransferStatus _status = TransferStatus.Queued;
    private long _totalBytes;
    private long _transferredBytes;
    private string _currentFile = "";
    private string? _error;
    private int _filesDone;
    private int _filesTotal;
    private int _skipped;

    public TransferJob(TransferDirection direction, FileEntry source, string targetDirectory, bool deleteSourceAfter)
    {
        Direction = direction;
        Source = source;
        TargetDirectory = targetDirectory;
        DeleteSourceAfter = deleteSourceAfter;
    }

    public TransferDirection Direction { get; }
    public FileEntry Source { get; }
    public string TargetDirectory { get; }

    /// <summary>True for a move (F6): the source is deleted once everything copied.</summary>
    public bool DeleteSourceAfter { get; }

    public CancellationTokenSource Cancellation { get; } = new();

    public string Name => Source.Name;

    public TransferStatus Status { get => _status; internal set => Set(ref _status, value, new[] { nameof(IsActive), nameof(Summary), nameof(Percent) }); }
    public long TotalBytes { get => _totalBytes; internal set => Set(ref _totalBytes, value, new[] { nameof(Percent), nameof(Summary) }); }
    public long TransferredBytes => _transferredBytes;
    public string CurrentFile { get => _currentFile; internal set => Set(ref _currentFile, value, Array.Empty<string>()); }
    public string? Error { get => _error; internal set => Set(ref _error, value, new[] { nameof(Summary) }); }
    public int FilesDone { get => _filesDone; internal set => Set(ref _filesDone, value, new[] { nameof(Summary) }); }
    public int FilesTotal { get => _filesTotal; internal set => Set(ref _filesTotal, value, new[] { nameof(Summary) }); }
    public int Skipped { get => _skipped; internal set => Set(ref _skipped, value, new[] { nameof(Summary) }); }

    public bool IsActive => Status is TransferStatus.Queued or TransferStatus.Running;

    public double Percent => TotalBytes <= 0 ? (Status == TransferStatus.Done ? 100 : 0) : Math.Min(100, TransferredBytes * 100.0 / TotalBytes);

    public double BytesPerSecond => _clock.Elapsed.TotalSeconds < 0.2 ? 0 : TransferredBytes / _clock.Elapsed.TotalSeconds;

    public string Summary => Status switch
    {
        TransferStatus.Queued => "Waiting…",
        TransferStatus.Running => $"{FormatSize(TransferredBytes)} of {FormatSize(TotalBytes)} · {FormatSize((long)BytesPerSecond)}/s" +
                                  (FilesTotal > 1 ? $" · file {Math.Min(FilesDone + 1, FilesTotal)} of {FilesTotal}" : ""),
        TransferStatus.Done => $"Done · {FormatSize(TotalBytes)}" + (Skipped > 0 ? $" · {Skipped} skipped" : "") +
                               (_clock.Elapsed.TotalSeconds >= 1 ? $" in {_clock.Elapsed:m\\:ss}" : ""),
        TransferStatus.Cancelled => "Cancelled",
        TransferStatus.Failed => "Failed: " + Error,
        _ => "",
    };

    internal void Start() => _clock.Start();

    internal void Stop() => _clock.Stop();

    /// <summary>Adds progress. Notifications are throttled to ~10 per second.</summary>
    internal void AddProgress(long bytes, bool force = false)
    {
        _transferredBytes += bytes;
        var now = _clock.ElapsedTicks;
        if (force || now - _lastReportTicks > Stopwatch.Frequency / 10)
        {
            _lastReportTicks = now;
            OnPropertyChanged(nameof(TransferredBytes));
            OnPropertyChanged(nameof(Percent));
            OnPropertyChanged(nameof(Summary));
            OnPropertyChanged(nameof(BytesPerSecond));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    private void Set<T>(ref T field, T value, string[] also, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        OnPropertyChanged(name);
        foreach (var a in also) OnPropertyChanged(a);
    }

    public static string FormatSize(long bytes)
    {
        string[] units = { "B", "KB", "MB", "GB", "TB" };
        double v = bytes;
        var u = 0;
        while (v >= 1024 && u < units.Length - 1) { v /= 1024; u++; }
        return u == 0 ? $"{bytes} B" : $"{v:0.#} {units[u]}";
    }
}

/// <summary>Copies files and folders between the local disk and an SFTP server.</summary>
public sealed class TransferRunner
{
    private readonly SftpFileSystem _remote;
    private readonly LocalFileSystem _local = new();

    public TransferRunner(SftpFileSystem remote) => _remote = remote;

    /// <summary>Asked when a target file already exists.</summary>
    public Func<TransferConflict, Task<ConflictChoice>>? ResolveConflict { get; set; }

    public async Task RunAsync(TransferJob job)
    {
        var ct = job.Cancellation.Token;
        job.Status = TransferStatus.Running;
        job.Start();
        ConflictChoice? remembered = null;
        try
        {
            var source = SourceFs(job);
            var target = TargetFs(job);

            // Plan: collect every file first so progress has a real total.
            var files = new List<(FileEntry Entry, string TargetPath)>();
            var dirs = new List<string>();
            await Plan(source, target, job.Source, target.Combine(job.TargetDirectory, job.Source.Name), files, dirs, ct);
            job.TotalBytes = files.Sum(f => f.Entry.Size);
            job.FilesTotal = files.Count;

            foreach (var dir in dirs)
            {
                ct.ThrowIfCancellationRequested();
                if (await target.StatAsync(dir, ct) is null) await target.CreateDirectoryAsync(dir, ct);
            }

            foreach (var (entry, targetPath) in files)
            {
                ct.ThrowIfCancellationRequested();
                job.CurrentFile = entry.FullPath;

                var existing = await target.StatAsync(targetPath, ct);
                if (existing is not null)
                {
                    var choice = remembered ?? await AskConflict(entry, existing);
                    if (choice is ConflictChoice.OverwriteAll or ConflictChoice.SkipAll) remembered = choice;
                    if (choice == ConflictChoice.Cancel) throw new OperationCanceledException(ct);
                    if (choice is ConflictChoice.Skip or ConflictChoice.SkipAll)
                    {
                        job.Skipped++;
                        job.AddProgress(entry.Size, force: true);
                        job.FilesDone++;
                        continue;
                    }
                }

                await CopyFile(job, entry, targetPath, ct);
                job.FilesDone++;
            }

            if (job.DeleteSourceAfter && job.Skipped == 0)
                await source.DeleteAsync(job.Source, ct);

            job.AddProgress(0, force: true);
            job.Status = TransferStatus.Done;
        }
        catch (OperationCanceledException)
        {
            job.Status = TransferStatus.Cancelled;
        }
        catch (Exception ex)
        {
            job.Error = ex.Message;
            job.Status = TransferStatus.Failed;
        }
        finally
        {
            job.Stop();
            job.CurrentFile = "";
        }
    }

    private Task<ConflictChoice> AskConflict(FileEntry source, FileEntry existing) =>
        ResolveConflict?.Invoke(new TransferConflict(existing.FullPath, source.Size, source.Modified, existing.Size, existing.Modified))
        ?? Task.FromResult(ConflictChoice.Overwrite);

    private IFileSystem SourceFs(TransferJob job) => job.Direction == TransferDirection.Upload ? _local : _remote;

    private IFileSystem TargetFs(TransferJob job) => job.Direction == TransferDirection.Upload ? _remote : _local;

    private static async Task Plan(IFileSystem source, IFileSystem target, FileEntry entry, string targetPath,
        List<(FileEntry, string)> files, List<string> dirs, CancellationToken ct)
    {
        if (!entry.IsDirectory)
        {
            files.Add((entry, targetPath));
            return;
        }
        dirs.Add(targetPath);
        foreach (var child in await source.ListAsync(entry.FullPath, ct))
            await Plan(source, target, child, target.Combine(targetPath, child.Name), files, dirs, ct);
    }

    private async Task CopyFile(TransferJob job, FileEntry entry, string targetPath, CancellationToken ct)
    {
        var client = _remote.Client;
        long reported = 0;
        void Report(ulong total)
        {
            var now = (long)total;
            job.AddProgress(now - reported);
            reported = now;
        }

        try
        {
            if (job.Direction == TransferDirection.Upload)
            {
                await using var input = new FileStream(entry.FullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 128 * 1024, useAsync: true);
                await client.UploadFileAsync(input, targetPath, canOverride: true,
                    new InlineProgress<UploadFileProgressReport>(r => Report(r.TotalBytesUploaded)), ct);
            }
            else
            {
                var partial = targetPath + ".termdeck-part";
                await using (var output = new FileStream(partial, FileMode.Create, FileAccess.Write, FileShare.None, 128 * 1024, useAsync: true))
                {
                    await client.DownloadFileAsync(entry.FullPath, output,
                        new InlineProgress<DownloadFileProgressReport>(r => Report(r.TotalBytesDownloaded)), ct);
                }
                File.Move(partial, targetPath, overwrite: true);
                if (entry.Modified is { } m) File.SetLastWriteTime(targetPath, m);
            }
        }
        catch
        {
            if (job.Direction == TransferDirection.Download)
                try { File.Delete(targetPath + ".termdeck-part"); } catch { /* best effort */ }
            throw;
        }
        finally
        {
            // Make sure the job's byte count matches the file even if the last progress report was dropped.
            job.AddProgress(entry.Size - reported, force: true);
        }
    }
}

/// <summary>Reports progress on the calling thread (unlike Progress&lt;T&gt;, which posts to the UI thread).</summary>
internal sealed class InlineProgress<T>(Action<T> report) : IProgress<T>
{
    public void Report(T value) => report(value);
}
