using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TermDeck.Core.Files;

namespace TermDeck.App.ViewModels;

public sealed class FileItemViewModel
{
    public FileItemViewModel(FileEntry entry, bool isParentLink = false)
    {
        Entry = entry;
        IsParentLink = isParentLink;
    }

    public FileEntry Entry { get; }

    /// <summary>The ".." row.</summary>
    public bool IsParentLink { get; }

    public string Name => IsParentLink ? ".." : Entry.Name;
    public bool IsDirectory => Entry.IsDirectory;
    public bool IsHidden => !IsParentLink && Entry.IsHidden;
    public string SizeText => IsDirectory ? (IsParentLink ? "" : "<DIR>") : TransferJob.FormatSize(Entry.Size);
    public string ModifiedText => IsParentLink ? "" : Entry.Modified?.ToString("yyyy-MM-dd HH:mm") ?? "";
    public string Permissions => IsParentLink ? "" : Entry.Permissions;

    public string Glyph => IsParentLink ? "" : IsDirectory ? "" : Entry.IsLink ? "" : "";
}

public enum SortColumn
{
    Name,
    Size,
    Modified,
}

/// <summary>One side of the dual-pane browser: a folder listing on the local disk or the server.</summary>
public sealed partial class FilePaneViewModel : ObservableObject
{
    private List<FileEntry> _entries = new();
    private CancellationTokenSource? _loadCts;

    public FilePaneViewModel(IFileSystem fileSystem, string title)
    {
        FileSystem = fileSystem;
        Title = title;
        if (!fileSystem.IsRemote)
        {
            foreach (var d in DriveInfo.GetDrives())
            {
                try { Drives.Add(d.Name); }
                catch (IOException) { /* drive not ready */ }
            }
        }
    }

    public IFileSystem FileSystem { get; }

    public bool IsRemote => FileSystem.IsRemote;

    public string Title { get; }

    public ObservableCollection<string> Drives { get; } = new();

    public ObservableCollection<FileItemViewModel> Items { get; } = new();

    /// <summary>Set by the view from the list's selection.</summary>
    public IReadOnlyList<FileItemViewModel> SelectedItems { get; set; } = Array.Empty<FileItemViewModel>();

    public IEnumerable<FileEntry> SelectedEntries => SelectedItems.Where(i => !i.IsParentLink).Select(i => i.Entry);

    [ObservableProperty]
    private string _currentPath = "";

    [ObservableProperty]
    private string _pathInput = "";

    [ObservableProperty]
    private string? _selectedDrive;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private string? _error;

    [ObservableProperty]
    private bool _isActive;

    [ObservableProperty]
    private bool _showHidden;

    [ObservableProperty]
    private SortColumn _sortBy = SortColumn.Name;

    [ObservableProperty]
    private bool _sortDescending;

    [ObservableProperty]
    private string _statusText = "";

    /// <summary>Quick filter: shows only names containing the text (or matching * and ? wildcards).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFiltered))]
    private string _filterText = "";

    public bool IsFiltered => !string.IsNullOrWhiteSpace(FilterText);

    partial void OnFilterTextChanged(string value) => Rebuild(SelectedItems.FirstOrDefault()?.Name);

    [RelayCommand]
    private void ClearFilter() => FilterText = "";

    private System.Text.RegularExpressions.Regex? _filterRegex;
    private string? _filterRegexSource;

    private bool MatchesFilter(FileEntry e)
    {
        var f = FilterText.Trim();
        if (f.Length == 0) return true;
        if (f.IndexOfAny(new[] { '*', '?' }) < 0) return e.Name.Contains(f, StringComparison.CurrentCultureIgnoreCase);
        if (_filterRegexSource != f)
        {
            var pattern = "^" + System.Text.RegularExpressions.Regex.Escape(f).Replace("\\*", ".*").Replace("\\?", ".") + "$";
            _filterRegex = new System.Text.RegularExpressions.Regex(pattern,
                System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
            _filterRegexSource = f;
        }
        return _filterRegex!.IsMatch(e.Name);
    }

    /// <summary>Name to select after the next refresh (e.g. the folder we just came up from).</summary>
    public string? FocusName { get; set; }

    public event Action<FileItemViewModel>? FocusRequested;

    partial void OnShowHiddenChanged(bool value) => Rebuild(FocusName);

    partial void OnSelectedDriveChanged(string? value)
    {
        if (value is not null && !CurrentPath.StartsWith(value, StringComparison.OrdinalIgnoreCase))
            _ = NavigateAsync(value);
    }

    public async Task NavigateAsync(string path, string? focusName = null)
    {
        _loadCts?.Cancel();
        var cts = _loadCts = new CancellationTokenSource();
        IsLoading = true;
        Error = null;
        try
        {
            var entries = await FileSystem.ListAsync(path, cts.Token);
            if (cts.IsCancellationRequested) return;
            _entries = entries.ToList();
            if (!string.Equals(CurrentPath, path, StringComparison.Ordinal) && IsFiltered)
            {
                CurrentPath = path; // set first so the filter reset below doesn't rebuild the old folder
                FilterText = "";
            }
            CurrentPath = path;
            PathInput = path;
            if (!IsRemote)
            {
                var root = Path.GetPathRoot(path);
                SelectedDrive = Drives.FirstOrDefault(d => string.Equals(d, root, StringComparison.OrdinalIgnoreCase));
            }
            Rebuild(focusName);
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            Error = ex.Message;
            PathInput = CurrentPath;
        }
        finally
        {
            if (_loadCts == cts) IsLoading = false;
        }
    }

    [RelayCommand]
    public Task Refresh() => NavigateAsync(CurrentPath, SelectedItems.FirstOrDefault()?.Name);

    [RelayCommand]
    public Task Up()
    {
        var parent = FileSystem.Parent(CurrentPath);
        if (parent is null) return Task.CompletedTask;
        var name = IsRemote ? CurrentPath.TrimEnd('/').Split('/').Last() : Path.GetFileName(Path.TrimEndingDirectorySeparator(CurrentPath));
        return NavigateAsync(parent, name);
    }

    [RelayCommand]
    private Task GoToPathInput() => string.IsNullOrWhiteSpace(PathInput) ? Task.CompletedTask : NavigateAsync(PathInput.Trim());

    [RelayCommand]
    private void SortByColumn(SortColumn column)
    {
        if (SortBy == column) SortDescending = !SortDescending;
        else
        {
            SortBy = column;
            SortDescending = column != SortColumn.Name;
        }
        Rebuild(SelectedItems.FirstOrDefault()?.Name);
    }

    public void UpdateStatus()
    {
        var files = _entries.Count(e => !e.IsDirectory && (ShowHidden || !e.IsHidden));
        var dirs = _entries.Count(e => e.IsDirectory && (ShowHidden || !e.IsHidden));
        var selected = SelectedEntries.ToList();
        var shown = Items.Count(i => !i.IsParentLink);
        StatusText = selected.Count == 0
            ? IsFiltered ? $"Filter \"{FilterText.Trim()}\": {shown} of {dirs + files} shown" : $"{dirs} folders, {files} files"
            : $"{selected.Count} selected · {TransferJob.FormatSize(selected.Sum(e => e.Size))}";
    }

    private void Rebuild(string? focusName)
    {
        IEnumerable<FileEntry> visible = _entries.Where(e => (ShowHidden || !e.IsHidden) && MatchesFilter(e));
        Func<FileEntry, object> key = SortBy switch
        {
            SortColumn.Size => e => e.Size,
            SortColumn.Modified => e => e.Modified ?? DateTime.MinValue,
            _ => e => e.Name,
        };
        var comparer = SortBy == SortColumn.Name ? (IComparer<object>)new NameComparer() : Comparer<object>.Default;
        var dirs = visible.Where(e => e.IsDirectory);
        var files = visible.Where(e => !e.IsDirectory);
        dirs = SortBy == SortColumn.Size ? dirs.OrderBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase)
            : SortDescending ? dirs.OrderByDescending(key, comparer) : dirs.OrderBy(key, comparer);
        files = SortDescending ? files.OrderByDescending(key, comparer) : files.OrderBy(key, comparer);

        Items.Clear();
        var parent = FileSystem.Parent(CurrentPath);
        if (parent is not null)
            Items.Add(new FileItemViewModel(new FileEntry("..", parent, true, 0, null), isParentLink: true));
        foreach (var e in dirs.Concat(files)) Items.Add(new FileItemViewModel(e));

        var focus = (focusName is null ? null : Items.FirstOrDefault(i => i.Name == focusName)) ?? Items.FirstOrDefault();
        FocusName = null;
        if (focus is not null) FocusRequested?.Invoke(focus);
        UpdateStatus();
    }

    private sealed class NameComparer : IComparer<object>
    {
        public int Compare(object? x, object? y) => StringComparer.CurrentCultureIgnoreCase.Compare(x as string, y as string);
    }
}
