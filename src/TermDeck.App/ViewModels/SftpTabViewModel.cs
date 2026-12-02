using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TermDeck.App.Services;
using TermDeck.Core.Files;
using TermDeck.Core.Logging;
using TermDeck.Core.Models;

namespace TermDeck.App.ViewModels;

/// <summary>Dual-pane file browser: local disk on the left, SFTP server on the right.</summary>
public sealed partial class SftpTabViewModel : TabViewModel
{
    private readonly AppServices _services;
    private readonly CredentialProvider _credentials;
    private readonly Action<Bookmark>? _openTerminal;
    private readonly Action<Bookmark> _saveBookmark;
    private readonly Dispatcher _dispatcher;
    private readonly Dictionary<TransferJob, Action> _afterJob = new();
    private SftpConnection? _connection;
    private TransferRunner? _runner;
    private bool _processing;
    private bool _disposed;

    public SftpTabViewModel(Bookmark bookmark, AppServices services, Action<Bookmark> saveBookmark, Action<Bookmark>? openTerminal)
        : base(bookmark)
    {
        _services = services;
        _credentials = new CredentialProvider(services, saveBookmark);
        _saveBookmark = saveBookmark;
        _openTerminal = openTerminal;
        _dispatcher = Application.Current.Dispatcher;
        Local = new FilePaneViewModel(new LocalFileSystem(), "This PC") { IsActive = true };
        Transfers.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasTransfers));
    }

    public FilePaneViewModel Local { get; }

    // ---------- Terminal panel under the panes (like VS Code's) ----------

    /// <summary>The panel's terminal, created the first time the panel opens.</summary>
    [ObservableProperty]
    private TerminalTabViewModel? _panelTerminal;

    [ObservableProperty]
    private bool _isTerminalPanelOpen;

    [RelayCommand]
    private void ToggleTerminalPanel()
    {
        if (PanelTerminal is null)
        {
            PanelTerminal = new TerminalTabViewModel(Bookmark, _services, _saveBookmark)
            {
                StartDirectory = Remote?.CurrentPath,
            };
        }
        IsTerminalPanelOpen = !IsTerminalPanelOpen;
        PanelTerminal.IsActive = IsTerminalPanelOpen;
        if (!IsTerminalPanelOpen) (Remote?.IsActive == true ? Remote : Local).IsActive = true;
    }

    /// <summary>cd the panel terminal into the folder shown in the server pane.</summary>
    [RelayCommand]
    private void SyncTerminalFolder()
    {
        if (PanelTerminal is null || Remote is null) return;
        PanelTerminal.ChangeDirectory(Remote.CurrentPath);
    }

    [RelayCommand]
    private void RestartPanelTerminal()
    {
        PanelTerminal?.ReconnectCommand.Execute(null);
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRemote))]
    private FilePaneViewModel? _remote;

    public bool HasRemote => Remote is not null;

    public FilePaneViewModel ActivePane => Remote is { IsActive: true } ? Remote : Local;

    private FilePaneViewModel? OtherPane => ActivePane == Local ? Remote : Local;

    public ObservableCollection<TransferJob> Transfers { get; } = new();

    public bool HasTransfers => Transfers.Count > 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDisconnected), nameof(IsConnecting), nameof(StatusBrushKey))]
    [NotifyCanExecuteChangedFor(nameof(ReconnectCommand))]
    private TerminalState _state = TerminalState.Starting;

    [ObservableProperty]
    private string _statusMessage = "";

    public bool IsDisconnected => State == TerminalState.Disconnected;

    public override ConnectionType Type => ConnectionType.Sftp;
    public bool IsConnecting => State is TerminalState.Connecting or TerminalState.Starting;

    public override string StatusBrushKey => State switch
    {
        TerminalState.Connected => "SshBrush",
        TerminalState.Disconnected => "DangerBrush",
        _ => "SftpBrush",
    };

    /// <summary>Called by the view once it is shown.</summary>
    public async Task StartAsync()
    {
        if (State != TerminalState.Starting) return;
        await Local.NavigateAsync(await Local.FileSystem.GetHomeAsync());
        await ConnectAsync();
    }

    public void Activate(FilePaneViewModel pane)
    {
        Local.IsActive = pane == Local;
        if (Remote is not null) Remote.IsActive = pane == Remote;
    }

    private bool CanReconnect() => State == TerminalState.Disconnected;

    [RelayCommand(CanExecute = nameof(CanReconnect))]
    private Task Reconnect() => ConnectAsync();

    private async Task ConnectAsync()
    {
        if (_disposed || State == TerminalState.Connecting) return;
        var previousPath = Remote?.CurrentPath;
        DisposeConnection();
        State = TerminalState.Connecting;
        StatusMessage = $"Connecting to {Bookmark.Host}…";

        Core.Ssh.SshCredentials? credentials;
        try
        {
            credentials = _credentials.Resolve(Bookmark, Title);
        }
        catch (Exception ex)
        {
            Fail(ex.Message);
            return;
        }
        if (credentials is null)
        {
            Fail("Cancelled.");
            return;
        }

        var connection = new SftpConnection(_services.KnownHosts)
        {
            ConfirmHostKey = _credentials.HostKeyPrompt(_dispatcher),
            KeyboardInteractivePrompt = _credentials.InteractivePrompt(_dispatcher, Title),
        };
        connection.Lost += error => _dispatcher.BeginInvoke(() =>
        {
            if (_connection == connection) Fail("Connection lost: " + error);
        });
        _connection = connection;

        try
        {
            var fs = await connection.ConnectAsync(Bookmark.Host, Bookmark.Port, credentials);
            if (_disposed || _connection != connection) return;
            _credentials.Succeeded(credentials);
            AppLog.Info($"SFTP connected to {Bookmark.Host}:{Bookmark.Port} as {credentials.Username}");
            _runner = new TransferRunner(fs) { ResolveConflict = AskConflict };
            var showHidden = Remote?.ShowHidden ?? Local.ShowHidden;
            var wasActive = Remote?.IsActive == true;
            Remote = new FilePaneViewModel(fs, $"{credentials.Username}@{Bookmark.Host}") { ShowHidden = showHidden, IsActive = wasActive };
            State = TerminalState.Connected;
            StatusMessage = "";
            await Remote.NavigateAsync(previousPath ?? await fs.GetHomeAsync());
            ProcessQueue();
        }
        catch (Exception ex)
        {
            if (_connection != connection) return;
            DisposeConnection();
            Fail(_credentials.Describe(ex, Bookmark));
        }
    }

    private void Fail(string message)
    {
        AppLog.Warn($"SFTP {Bookmark.Host}:{Bookmark.Port}: {message}");
        State = TerminalState.Disconnected;
        StatusMessage = message;
    }

    // ---------- File commands (act on the active pane) ----------

    [RelayCommand]
    private void Copy() => Transfer(move: false);

    [RelayCommand]
    private void Move() => Transfer(move: true);

    private void Transfer(bool move)
    {
        var target = OtherPane;
        if (target is null || State != TerminalState.Connected) return;
        var entries = ActivePane.SelectedEntries.ToList();
        if (entries.Count == 0) return;
        Enqueue(ActivePane, entries, target.CurrentPath, move);
    }

    /// <summary>Queues copies from <paramref name="source"/> into <paramref name="targetDirectory"/> of the other pane.</summary>
    public void Enqueue(FilePaneViewModel source, IReadOnlyList<FileEntry> entries, string targetDirectory, bool move)
    {
        if (_runner is null || Remote is null) return;
        var direction = source.IsRemote ? TransferDirection.Download : TransferDirection.Upload;
        foreach (var e in entries)
        {
            var job = new TransferJob(direction, e, targetDirectory, move);
            var targetPane = source.IsRemote ? Local : Remote;
            _afterJob[job] = () =>
            {
                if (targetPane.CurrentPath == targetDirectory) _ = targetPane.Refresh();
                if (move) _ = source.Refresh();
            };
            Transfers.Add(job);
        }
        ProcessQueue();
    }

    /// <summary>
    /// Server files dragged out to Explorer or another app: downloads them into <paramref name="tempDirectory"/>
    /// and blocks until done (the drop target reads them right after). Returns false on failure.
    /// </summary>
    public bool DownloadForDragOut(IReadOnlyList<FileEntry> entries, string tempDirectory)
    {
        if (_runner is not { } runner || State != TerminalState.Connected) return false;
        Directory.CreateDirectory(tempDirectory);
        try
        {
            foreach (var e in entries)
            {
                var job = new TransferJob(TransferDirection.Download, e, tempDirectory, deleteSourceAfter: false);
                Task.Run(() => runner.RunAsync(job)).Wait();
                if (job.Status != TransferStatus.Done)
                {
                    AppLog.Warn($"Drag-out download of {e.FullPath} ended as {job.Status}: {job.Error}");
                    return false;
                }
            }
            AppLog.Info($"Dragged {entries.Count} item(s) out of {Bookmark.Host} via {tempDirectory}");
            return true;
        }
        catch (Exception ex)
        {
            AppLog.Error("Drag-out download failed", ex);
            _services.Dialogs.ShowError(_credentials.Describe(ex.GetBaseException(), Bookmark), "Download failed");
            return false;
        }
    }

    /// <summary>Files dropped from Windows Explorer onto the server pane.</summary>
    public async Task UploadExternalAsync(IEnumerable<string> paths, string targetDirectory)
    {
        var local = new LocalFileSystem();
        var entries = new List<FileEntry>();
        foreach (var p in paths)
            if (await local.StatAsync(p) is { } e) entries.Add(e);
        if (entries.Count > 0) Enqueue(Local, entries, targetDirectory, move: false);
    }

    [RelayCommand]
    private async Task NewFolder()
    {
        var pane = ActivePane;
        var name = _services.Dialogs.Prompt("New folder", $"New folder in {pane.CurrentPath}:", "",
            v => string.IsNullOrWhiteSpace(v) ? "Enter a name." : v.IndexOfAny(new[] { '/', '\\' }) >= 0 ? "A name can't contain / or \\." : null);
        if (name is null) return;
        await Run(async () =>
        {
            await pane.FileSystem.CreateDirectoryAsync(pane.FileSystem.Combine(pane.CurrentPath, name));
            await pane.NavigateAsync(pane.CurrentPath, name);
        });
    }

    [RelayCommand]
    private async Task Rename()
    {
        var pane = ActivePane;
        var entry = pane.SelectedEntries.FirstOrDefault();
        if (entry is null) return;
        var name = _services.Dialogs.Prompt("Rename", $"New name for \"{entry.Name}\":", entry.Name,
            v => string.IsNullOrWhiteSpace(v) ? "Enter a name." : v.IndexOfAny(new[] { '/', '\\' }) >= 0 ? "A name can't contain / or \\." : null);
        if (name is null || name == entry.Name) return;
        await Run(async () =>
        {
            await pane.FileSystem.RenameAsync(entry.FullPath, pane.FileSystem.Combine(pane.CurrentPath, name));
            await pane.NavigateAsync(pane.CurrentPath, name);
        });
    }

    [RelayCommand]
    private async Task Delete()
    {
        var pane = ActivePane;
        var entries = pane.SelectedEntries.ToList();
        if (entries.Count == 0) return;
        var what = entries.Count == 1
            ? $"\"{entries[0].Name}\"" + (entries[0].IsDirectory ? " and everything in it" : "")
            : $"{entries.Count} items (folders with everything in them)";
        var where = pane.IsRemote ? "from the server" : "from this PC (not to the Recycle Bin)";
        if (!_services.Dialogs.Confirm($"Permanently delete {what} {where}?", "Delete")) return;
        await Run(async () =>
        {
            foreach (var e in entries) await pane.FileSystem.DeleteAsync(e);
        });
        await pane.Refresh();
    }

    [RelayCommand]
    private Task Refresh() => ActivePane.Refresh();

    [RelayCommand]
    private void ToggleHidden()
    {
        var show = !Local.ShowHidden;
        Local.ShowHidden = show;
        if (Remote is not null) Remote.ShowHidden = show;
    }

    [RelayCommand]
    private void SwitchPane()
    {
        if (Remote is null) return;
        Activate(ActivePane == Local ? Remote : Local);
        OnPropertyChanged(nameof(ActivePane));
    }

    [RelayCommand]
    private void OpenTerminal() => _openTerminal?.Invoke(Bookmark);

    /// <summary>Double-click / Enter on an item: open folders, open files with their Windows app.</summary>
    public async Task OpenItemAsync(FilePaneViewModel pane, FileItemViewModel item)
    {
        if (item.IsParentLink)
        {
            await pane.Up();
            return;
        }
        if (item.IsDirectory)
        {
            await pane.NavigateAsync(item.Entry.FullPath);
            return;
        }
        if (!pane.IsRemote)
        {
            ShellOpen(item.Entry.FullPath);
            return;
        }
        if (_runner is null) return;

        // Remote file: download a copy to a temp folder, then open it.
        var temp = Path.Combine(Path.GetTempPath(), "TermDeck", Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(temp);
        var job = new TransferJob(TransferDirection.Download, item.Entry, temp, false);
        _afterJob[job] = () =>
        {
            if (job.Status == TransferStatus.Done) ShellOpen(Path.Combine(temp, item.Entry.Name));
        };
        Transfers.Add(job);
        ProcessQueue();
    }

    private void ShellOpen(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            _services.Dialogs.ShowError($"Couldn't open {Path.GetFileName(path)}: {ex.Message}", "Open file");
        }
    }

    // ---------- Transfer queue ----------

    [RelayCommand]
    private void CancelTransfer(TransferJob? job)
    {
        if (job is null) return;
        job.Cancellation.Cancel();
        if (job.Status == TransferStatus.Queued) Transfers.Remove(job);
    }

    [RelayCommand]
    private void ClearFinished()
    {
        foreach (var job in Transfers.Where(j => !j.IsActive).ToList()) Transfers.Remove(job);
    }

    private async void ProcessQueue()
    {
        if (_processing) return;
        _processing = true;
        try
        {
            while (!_disposed && _runner is { } runner && State == TerminalState.Connected
                   && Transfers.FirstOrDefault(j => j.Status == TransferStatus.Queued) is { } job)
            {
                if (job.Cancellation.IsCancellationRequested)
                {
                    Transfers.Remove(job);
                    continue;
                }
                await runner.RunAsync(job);
                AppLog.Info($"Transfer {job.Direction} {job.Source.FullPath} → {job.TargetDirectory}: {job.Status}"
                            + (job.Error is null ? "" : " (" + job.Error + ")"));
                if (_afterJob.Remove(job, out var after)) after();
            }
        }
        finally
        {
            _processing = false;
        }
    }

    private Task<ConflictChoice> AskConflict(TransferConflict conflict) =>
        _dispatcher.InvokeAsync(() => _services.Dialogs.AskConflict(conflict)).Task;

    private async Task Run(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            _services.Dialogs.ShowError(_credentials.Describe(ex, Bookmark), "File operation failed");
        }
    }

    private void DisposeConnection()
    {
        var old = _connection;
        _connection = null;
        _runner = null;
        if (old is not null) Task.Run(old.Dispose);
    }

    public override void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        foreach (var job in Transfers) job.Cancellation.Cancel();
        PanelTerminal?.Dispose();
        DisposeConnection();
        base.Dispose();
    }
}
