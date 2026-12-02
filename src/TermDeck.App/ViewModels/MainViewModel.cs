using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TermDeck.App.Remote;
using TermDeck.App.Services;
using TermDeck.Core.Logging;
using TermDeck.Core.Models;
using TermDeck.Core.Storage;

namespace TermDeck.App.ViewModels;

public sealed partial class MainViewModel : ObservableObject
{
    private readonly BookmarkStore _store;
    private readonly IDialogService _dialogs;
    private readonly AppServices _services;
    private readonly AppSettings _settings;
    private readonly string _settingsPath;
    private readonly ConnectionLibrary _library;
    private readonly HashSet<string> _collapsedFolders = new(StringComparer.OrdinalIgnoreCase);

    public MainViewModel(BookmarkStore store, AppServices services, AppSettings settings, string settingsPath)
    {
        _store = store;
        _services = services;
        _dialogs = services.Dialogs;
        _settings = settings;
        _settingsPath = settingsPath;
        _library = store.Load();
        StartupWarning = store.LastLoadWarning;
        _isSidebarVisible = settings.SidebarVisible;
        Tabs.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasTabs));
        RebuildTree();
    }

    public string? StartupWarning { get; }

    public string DataFile => _store.FilePath;

    public ObservableCollection<TreeNodeViewModel> Tree { get; } = new();

    /// <summary>Open tabs in tab-bar order (can be reordered).</summary>
    public ObservableCollection<TabViewModel> Tabs { get; } = new();

    /// <summary>The same tabs in opening order. Their views live here, so reordering never re-creates a terminal or RDP session.</summary>
    public ObservableCollection<TabViewModel> TabPages { get; } = new();

    public bool HasTabs => Tabs.Count > 0;

    public bool HasBookmarks => _library.Bookmarks.Count > 0 || _library.Folders.Count > 0;

    public string CountText => _library.Bookmarks.Count == 1 ? "1 connection" : $"{_library.Bookmarks.Count} connections";

    [ObservableProperty]
    private string _searchText = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(EditSelectedCommand), nameof(DuplicateBookmarkCommand),
        nameof(DeleteSelectedCommand), nameof(OpenBookmarkCommand), nameof(OpenSftpCommand), nameof(OpenTerminalCommand),
        nameof(OpenTeamViewerFileTransferCommand), nameof(OpenRdpExternalCommand))]
    private TreeNodeViewModel? _selectedNode;

    [ObservableProperty]
    private TabViewModel? _selectedTab;

    partial void OnSelectedTabChanged(TabViewModel? oldValue, TabViewModel? newValue)
    {
        if (oldValue is not null) oldValue.IsActive = false;
        if (newValue is not null) newValue.IsActive = true;
    }

    /// <summary>How many connections log in with this key.</summary>
    public int KeyUsage(Guid keyId) => _library.Bookmarks.Count(b => b.KeyId == keyId);

    [ObservableProperty]
    private bool _isSidebarVisible;

    public double SidebarWidth
    {
        get => Math.Clamp(_settings.SidebarWidth, 200, 520);
        set { _settings.SidebarWidth = value; }
    }

    private Bookmark? SelectedBookmark => (SelectedNode as BookmarkNodeViewModel)?.Bookmark;

    private bool HasSelectedBookmark() => SelectedBookmark is not null;

    private bool HasSelection() => SelectedNode is not null;

    /// <summary>Folder that new items go into: the selected folder, or the selected connection's folder.</summary>
    private string CurrentFolder => SelectedNode switch
    {
        FolderNodeViewModel f => f.Path,
        BookmarkNodeViewModel b => b.Bookmark.Folder,
        _ => "",
    };

    partial void OnSearchTextChanged(string value) => RebuildTree(SelectionKey(SelectedNode));

    partial void OnIsSidebarVisibleChanged(bool value) => SaveSettings();

    public void SaveSettings()
    {
        _settings.SidebarVisible = IsSidebarVisible;
        _settings.Save(_settingsPath);
    }

    // ---------- Sidebar ----------

    [RelayCommand]
    private void ToggleSidebar() => IsSidebarVisible = !IsSidebarVisible;

    // ---------- Connections ----------

    [RelayCommand]
    private void NewBookmark()
    {
        var result = _dialogs.EditBookmark(new Bookmark { Folder = CurrentFolder }, _library.Folders, isNew: true);
        if (result is null) return;

        _library.Bookmarks.Add(result);
        PersistAndRefresh(Key(result));
    }

    [RelayCommand]
    private void NewFolder()
    {
        var parent = CurrentFolder;
        var where = parent.Length == 0 ? "at the top level" : $"inside \"{parent}\"";
        var name = _dialogs.Prompt("New folder", $"Name of the new folder {where}:", "", ValidateFolderName);
        if (name is null) return;

        var path = ConnectionLibrary.Combine(parent, name);
        _library.AddFolder(path);
        _collapsedFolders.Remove(parent);
        PersistAndRefresh(Key(path));
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void EditSelected()
    {
        switch (SelectedNode)
        {
            case BookmarkNodeViewModel b: EditBookmark(b.Bookmark); break;
            case FolderNodeViewModel f: RenameFolder(f.Path); break;
        }
    }

    private void EditBookmark(Bookmark original)
    {
        var result = _dialogs.EditBookmark(original.Clone(), _library.Folders, isNew: false);
        if (result is null) return;

        var index = _library.Bookmarks.FindIndex(b => b.Id == original.Id);
        if (index >= 0) _library.Bookmarks[index] = result;
        foreach (var tab in Tabs.Where(t => t.Bookmark.Id == result.Id))
            tab.Bookmark = result;
        PersistAndRefresh(Key(result));
    }

    private void RenameFolder(string path)
    {
        var name = _dialogs.Prompt("Rename folder", "New name:", ConnectionLibrary.LeafName(path), ValidateFolderName);
        if (name is null) return;

        var newPath = ConnectionLibrary.Combine(ConnectionLibrary.ParentOf(path), name);
        if (newPath == path) return;
        if (!newPath.Equals(path, StringComparison.OrdinalIgnoreCase) && _library.FolderExists(newPath))
        {
            _dialogs.ShowError($"A folder called \"{name}\" already exists here.", "Rename folder");
            return;
        }
        MoveFolderCore(path, newPath);
    }

    [RelayCommand(CanExecute = nameof(HasSelectedBookmark))]
    private void DuplicateBookmark()
    {
        var copy = SelectedBookmark!.Clone();
        copy.Id = Guid.NewGuid();
        copy.Name += " (copy)";
        copy.CreatedUtc = DateTime.UtcNow;
        copy.LastUsedUtc = null;
        _library.Bookmarks.Add(copy);
        PersistAndRefresh(Key(copy));
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void DeleteSelected()
    {
        switch (SelectedNode)
        {
            case BookmarkNodeViewModel { Bookmark: var b }:
                if (!_dialogs.Confirm($"Delete the connection \"{b.Name}\"?", "Delete connection")) return;
                _library.Bookmarks.RemoveAll(x => x.Id == b.Id);
                PersistAndRefresh(Key(b.Folder));
                break;

            case FolderNodeViewModel f:
                var count = _library.Bookmarks.Count(b => ConnectionLibrary.IsSameOrInside(b.Folder, f.Path));
                var parent = ConnectionLibrary.ParentOf(f.Path);
                var message = count == 0
                    ? $"Delete the folder \"{f.Name}\"?"
                    : $"Delete the folder \"{f.Name}\"?\n\nIts {count} connection(s) and any subfolders will move to " +
                      (parent.Length == 0 ? "the top level." : $"\"{parent}\".") + " No connections are deleted.";
                if (!_dialogs.Confirm(message, "Delete folder")) return;
                _library.DeleteFolder(f.Path);
                PersistAndRefresh(Key(parent));
                break;
        }
    }

    [RelayCommand(CanExecute = nameof(HasSelectedBookmark))]
    private void OpenBookmark(BookmarkNodeViewModel? node)
    {
        var bookmark = node?.Bookmark ?? SelectedBookmark;
        if (bookmark is null) return;

        OpenAs(bookmark, bookmark.Type);
    }

    private bool IsSshOrSftpSelected() => SelectedBookmark is { Type: ConnectionType.Ssh or ConnectionType.Sftp };

    /// <summary>Opens the file browser for an SSH connection (both use the same login).</summary>
    [RelayCommand(CanExecute = nameof(IsSshOrSftpSelected))]
    private void OpenSftp() => OpenAs(SelectedBookmark!, ConnectionType.Sftp);

    /// <summary>Opens a terminal for an SFTP connection.</summary>
    [RelayCommand(CanExecute = nameof(IsSshOrSftpSelected))]
    private void OpenTerminal() => OpenAs(SelectedBookmark!, ConnectionType.Ssh);

    private bool IsTeamViewerSelected() => SelectedBookmark is { Type: ConnectionType.TeamViewer };

    [RelayCommand(CanExecute = nameof(IsTeamViewerSelected))]
    private void OpenTeamViewerFileTransfer()
    {
        var b = SelectedBookmark!;
        if (IsSaved(b)) { b.LastUsedUtc = DateTime.UtcNow; Persist(); }
        LaunchTeamViewer(b, fileTransfer: true);
    }

    private bool IsRdpSelected() => SelectedBookmark is { Type: ConnectionType.Rdp };

    [RelayCommand(CanExecute = nameof(IsRdpSelected))]
    private void OpenRdpExternal()
    {
        try { MstscLauncher.Launch(_services.Credentials.Apply(SelectedBookmark!)); }
        catch (Exception ex) { _dialogs.ShowError("Couldn't start Remote Desktop: " + ex.Message, "Remote Desktop"); }
    }

    private bool IsSaved(Bookmark b) => _library.Bookmarks.Any(x => x.Id == b.Id);

    /// <summary>Saves login changes (e.g. a remembered password) for saved bookmarks only; quick connects stay unsaved.</summary>
    private void SaveIfStored(Bookmark b)
    {
        if (IsSaved(b)) Persist();
    }

    private void OpenAs(Bookmark bookmark, ConnectionType type)
    {
        if (IsSaved(bookmark))
        {
            bookmark.LastUsedUtc = DateTime.UtcNow;
            Persist();
        }

        if (type == ConnectionType.TeamViewer)
        {
            LaunchTeamViewer(bookmark, fileTransfer: false);
            return;
        }

        TabViewModel tab = type switch
        {
            ConnectionType.Ssh => new TerminalTabViewModel(bookmark, _services, SaveIfStored),
            ConnectionType.Sftp => new SftpTabViewModel(bookmark, _services, SaveIfStored, b => OpenAs(b, ConnectionType.Ssh)),
            _ => new RdpTabViewModel(bookmark, _services, SaveIfStored),
        };
        AddTab(tab);
    }

    /// <summary>TeamViewer runs in its own window, so it is launched rather than opened in a tab.</summary>
    private void LaunchTeamViewer(Bookmark b, bool fileTransfer)
    {
        if (string.IsNullOrWhiteSpace(b.TeamViewerId))
        {
            _dialogs.ShowError("This connection has no TeamViewer ID. Edit it (F2) and add one.", "TeamViewer");
            return;
        }
        string? password = null;
        var login = _services.Credentials.Apply(b);
        if (login.HasPassword)
        {
            try { password = _services.Protector.Unprotect(login.ProtectedPassword!); } catch { /* ask in TeamViewer */ }
        }
        AppLog.Info($"Launching TeamViewer {(fileTransfer ? "file transfer" : "remote control")} for {b.TeamViewerId}");
        try
        {
            TeamViewerLauncher.Launch(b.TeamViewerId!, password, fileTransfer);
        }
        catch (FileNotFoundException)
        {
            if (_dialogs.Confirm("TeamViewer isn't installed on this PC.\n\nOpen the TeamViewer download page?", "TeamViewer"))
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(TeamViewerLauncher.DownloadUrl) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            _dialogs.ShowError("Couldn't start TeamViewer: " + ex.Message, "TeamViewer");
        }
    }

    // ---------- Quick connect ----------

    /// <summary>Connects to "user@host:port" (optionally with ssh://, sftp:// or rdp://) without saving a bookmark.</summary>
    [RelayCommand]
    private void QuickConnect()
    {
        var text = _dialogs.Prompt("Quick connect",
            "Connect without saving. Examples:  root@10.0.0.5   admin@server:2222   sftp://user@host   rdp://host",
            _lastQuickConnect, v => QuickConnectParser.TryParse(v, out _, out var error) ? null : error);
        if (text is null) return;
        _lastQuickConnect = text.Trim();
        if (!QuickConnectParser.TryParse(text, out var bookmark, out _)) return;
        OpenAs(bookmark!, bookmark!.Type);
    }

    private string _lastQuickConnect = "";

    [RelayCommand]
    private void ShowKeyManager() => _dialogs.ShowKeyManager();

    /// <summary>Most recently used connections (for the tray menu).</summary>
    public IReadOnlyList<Bookmark> RecentConnections(int count) =>
        _library.Bookmarks.Where(b => b.LastUsedUtc is not null).OrderByDescending(b => b.LastUsedUtc).Take(count).ToList();

    /// <summary>Opens a connection the way double-clicking it would.</summary>
    public void Open(Bookmark bookmark) => OpenAs(bookmark, bookmark.Type);

    [RelayCommand]
    private void ShowCredentialManager() => _dialogs.ShowCredentialManager();

    [RelayCommand]
    private void ShowSettings() => _dialogs.ShowSettings();

    /// <summary>How many connections log in with this credential.</summary>
    public int CredentialUsage(Guid credentialId) => _library.Bookmarks.Count(b => b.CredentialId == credentialId);

    // ---------- Import / export (XML) ----------

    [RelayCommand]
    private void ExportConnections()
    {
        var path = _dialogs.SaveFile("Export connections", "XML file (*.xml)|*.xml",
            $"TermDeck-connections-{DateTime.Now:yyyy-MM-dd}.xml");
        if (path is null) return;

        string? passphrase = null;
        if (_dialogs.Confirm("Include saved passwords in the export?\n\n" +
                             "Yes: you choose a passphrase, and the passwords are encrypted with it (AES-256), " +
                             "so the file works on another PC.\nNo: the file has connections and folders only.",
                "Export connections"))
        {
            passphrase = _dialogs.PromptNewPassword("Export passphrase",
                "Choose a passphrase. You'll need it to import the passwords.", "Export");
            if (passphrase is null) return;
        }

        try
        {
            var xml = TermDeck.Core.Exchange.ConnectionXml.Export(_library.Folders, _library.Bookmarks,
                _services.Credentials.Items, _services.Protector.Unprotect, passphrase);
            File.WriteAllText(path, xml, new System.Text.UTF8Encoding(false));
            AppLog.Info($"Exported {_library.Bookmarks.Count} connections to {path} (passwords: {(passphrase is null ? "no" : "yes")})");
            if (_dialogs.Confirm($"Exported {_library.Bookmarks.Count} connection(s), {_library.Folders.Count} folder(s) and " +
                                 $"{_services.Credentials.Items.Count} credential(s) to\n{path}\n\nShow the file in Explorer?", "Export done"))
                System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{path}\"");
        }
        catch (Exception ex)
        {
            AppLog.Error("Export failed", ex);
            _dialogs.ShowError("Export failed: " + ex.Message, "Export connections");
        }
    }

    [RelayCommand]
    private void ImportConnections()
    {
        var path = _dialogs.OpenFile("Import connections", "XML file (*.xml)|*.xml|All files (*.*)|*.*");
        if (path is null) return;

        TermDeck.Core.Exchange.ConnectionExport data;
        try
        {
            var xml = File.ReadAllText(path);
            string? passphrase = null;
            while (true)
            {
                if (TermDeck.Core.Exchange.ConnectionXml.HasEncryptedSecrets(xml))
                {
                    passphrase = _dialogs.PromptPassword("Import passphrase",
                        "This file has encrypted passwords. Enter the passphrase used when exporting (Cancel imports without passwords):",
                        offerSave: false)?.Password;
                }
                try
                {
                    data = TermDeck.Core.Exchange.ConnectionXml.Import(xml, passphrase, _services.Protector.Protect);
                    break;
                }
                catch (TermDeck.Core.Exchange.WrongPassphraseException)
                {
                    _dialogs.ShowError("That passphrase is wrong. Try again.", "Import connections");
                }
            }
        }
        catch (Exception ex)
        {
            AppLog.Error("Import failed", ex);
            _dialogs.ShowError("Couldn't read the file: " + ex.Message, "Import connections");
            return;
        }

        int added = 0, updated = 0;
        foreach (var f in data.Folders) _library.AddFolder(f);
        foreach (var c in data.Credentials) _services.Credentials.Upsert(c);
        foreach (var b in data.Bookmarks)
        {
            var i = _library.Bookmarks.FindIndex(x => x.Id == b.Id);
            if (i >= 0)
            {
                // Keep a saved password when the file has none for this connection.
                if (b.ProtectedPassword is null) b.ProtectedPassword = _library.Bookmarks[i].ProtectedPassword;
                _library.Bookmarks[i] = b;
                updated++;
            }
            else
            {
                _library.Bookmarks.Add(b);
                added++;
            }
        }
        PersistAndRefresh(null);
        AppLog.Info($"Imported {path}: {added} added, {updated} updated, {data.Credentials.Count} credentials");

        var msg = $"Imported {added} new connection(s), updated {updated}, {data.Folders.Distinct(StringComparer.OrdinalIgnoreCase).Count()} folder(s)" +
                  (data.Credentials.Count > 0 ? $" and {data.Credentials.Count} credential(s)." : ".");
        if (data.PasswordsSkipped > 0) msg += $"\n\n{data.PasswordsSkipped} password(s) were not imported (no passphrase).";
        _dialogs.ShowInfo(msg, "Import done");
    }

    public void CloseAllTabs()
    {
        foreach (var tab in Tabs.ToList()) tab.Dispose();
        Tabs.Clear();
        TabPages.Clear();
    }

    // ---------- Drag and drop ----------

    /// <summary>Whether <paramref name="node"/> may be dropped into <paramref name="targetFolder"/>.</summary>
    public bool CanMove(TreeNodeViewModel node, string targetFolder) => node switch
    {
        BookmarkNodeViewModel b => !b.Bookmark.Folder.Equals(targetFolder, StringComparison.OrdinalIgnoreCase),
        FolderNodeViewModel f => !ConnectionLibrary.IsSameOrInside(targetFolder, f.Path)
                                 && !ConnectionLibrary.ParentOf(f.Path).Equals(targetFolder, StringComparison.OrdinalIgnoreCase),
        _ => false,
    };

    public void Move(TreeNodeViewModel node, string targetFolder)
    {
        if (!CanMove(node, targetFolder)) return;
        _collapsedFolders.Remove(targetFolder);

        if (node is BookmarkNodeViewModel { Bookmark: var b })
        {
            b.Folder = targetFolder;
            PersistAndRefresh(Key(b));
        }
        else if (node is FolderNodeViewModel f)
        {
            var newPath = ConnectionLibrary.Combine(targetFolder, f.Name);
            if (_library.FolderExists(newPath))
            {
                _dialogs.ShowError($"\"{targetFolder}\" already has a folder called \"{f.Name}\".", "Move folder");
                return;
            }
            MoveFolderCore(f.Path, newPath);
        }
    }

    private void MoveFolderCore(string oldPath, string newPath)
    {
        try
        {
            _library.MoveFolder(oldPath, newPath);
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
        {
            _dialogs.ShowError(ex.Message, "Move folder");
            return;
        }

        var collapsed = _collapsedFolders.Where(c => ConnectionLibrary.IsSameOrInside(c, oldPath)).ToList();
        foreach (var c in collapsed)
        {
            _collapsedFolders.Remove(c);
            _collapsedFolders.Add(newPath + c[oldPath.Length..]);
        }
        PersistAndRefresh(Key(newPath));
    }

    // ---------- Tabs ----------

    [RelayCommand]
    private void CloseTab(TabViewModel? tab)
    {
        tab ??= SelectedTab;
        if (tab is null) return;
        var index = Tabs.IndexOf(tab);
        if (index < 0) return;
        Tabs.Remove(tab);
        TabPages.Remove(tab);
        tab.ColorsChanged -= OnTabColorsChanged;
        tab.Dispose();
        AppLog.Info($"Closed tab \"{tab.Title}\" ({tab.Type})");
        if (Tabs.Count > 0) SelectedTab = Tabs[Math.Min(index, Tabs.Count - 1)];
    }

    private void AddTab(TabViewModel tab)
    {
        tab.ColorsChanged += OnTabColorsChanged;
        Tabs.Add(tab);
        TabPages.Add(tab);
        SelectedTab = tab;
        AppLog.Info($"Opened {tab.Type} tab \"{tab.Title}\" → {tab.Target}");
    }

    /// <summary>Moves an open tab to a new position (drag and drop in the tab bar).</summary>
    public void ReorderTab(TabViewModel tab, int newIndex)
    {
        var old = Tabs.IndexOf(tab);
        if (old < 0) return;
        newIndex = Math.Clamp(newIndex, 0, Tabs.Count - 1);
        if (old != newIndex) Tabs.Move(old, newIndex);
    }

    [RelayCommand]
    private void CloseOtherTabs(TabViewModel? keep)
    {
        keep ??= SelectedTab;
        foreach (var t in Tabs.Where(t => t != keep).ToList()) CloseTab(t);
        if (keep is not null) SelectedTab = keep;
    }

    [RelayCommand]
    private void CloseTabsToRight(TabViewModel? tab)
    {
        tab ??= SelectedTab;
        if (tab is null) return;
        var index = Tabs.IndexOf(tab);
        foreach (var t in Tabs.Skip(index + 1).ToList()) CloseTab(t);
        SelectedTab = tab;
    }

    [RelayCommand]
    private void DuplicateTab(TabViewModel? tab)
    {
        tab ??= SelectedTab;
        if (tab is null) return;
        OpenAs(tab.Bookmark, tab.Type);
    }

    /// <summary>A tab's colour changed: save it on the connection and repaint its other tabs.</summary>
    private void OnTabColorsChanged(object? sender, EventArgs e)
    {
        if (sender is not TabViewModel changed) return;
        SaveIfStored(changed.Bookmark);
        foreach (var t in Tabs.Where(t => t != changed && t.Bookmark.Id == changed.Bookmark.Id)) t.RefreshColors();
        RebuildTree(SelectionKey(SelectedNode));
    }

    [RelayCommand]
    private void NextTab() => MoveTab(+1);

    [RelayCommand]
    private void PreviousTab() => MoveTab(-1);

    [RelayCommand]
    private void ClearSearch() => SearchText = "";

    private void MoveTab(int delta)
    {
        if (Tabs.Count == 0) return;
        var index = SelectedTab is null ? 0 : Tabs.IndexOf(SelectedTab);
        SelectedTab = Tabs[((index + delta) % Tabs.Count + Tabs.Count) % Tabs.Count];
    }

    // ---------- Persistence ----------

    private static string? ValidateFolderName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "Enter a name.";
        if (name.Contains('/') || name.Contains('\\')) return "A folder name can't contain / or \\.";
        return null;
    }

    private void PersistAndRefresh(string? selectKey)
    {
        Persist();
        RebuildTree(selectKey);
        OnPropertyChanged(nameof(HasBookmarks));
        OnPropertyChanged(nameof(CountText));
    }

    private void Persist()
    {
        try
        {
            _store.Save(_library);
        }
        catch (Exception ex)
        {
            _dialogs.ShowError($"Could not save connections to {_store.FilePath}.\n\n{ex.Message}", "Save failed");
        }
    }

    // ---------- Tree ----------

    private static string Key(Bookmark b) => "b:" + b.Id;
    private static string? Key(string folderPath) => folderPath.Length == 0 ? null : "f:" + folderPath.ToLowerInvariant();

    private static string? SelectionKey(TreeNodeViewModel? node) => node switch
    {
        BookmarkNodeViewModel b => Key(b.Bookmark),
        FolderNodeViewModel f => Key(f.Path),
        _ => null,
    };

    private void RebuildTree(string? selectKey = null)
    {
        var filtering = !string.IsNullOrWhiteSpace(SearchText);
        var root = new FolderNodeViewModel("", "", -1);
        var folders = new Dictionary<string, FolderNodeViewModel>(StringComparer.OrdinalIgnoreCase) { [""] = root };

        if (!filtering)
            foreach (var path in _library.Folders) GetFolder(path);

        foreach (var b in _library.Bookmarks.Where(b => BookmarkFilter.Matches(b, SearchText)))
        {
            var parent = GetFolder(b.Folder);
            parent.Children.Add(new BookmarkNodeViewModel(b, parent.Depth + 1));
        }

        Tree.Clear();
        foreach (var child in Sorted(root.Children)) Tree.Add(child);
        SelectedNode = null;

        var toSelect = selectKey is null ? null : Flatten(Tree).FirstOrDefault(n => SelectionKey(n) == selectKey);
        if (toSelect is not null)
        {
            var folderOfNode = toSelect is BookmarkNodeViewModel bn ? bn.Bookmark.Folder : ConnectionLibrary.ParentOf(((FolderNodeViewModel)toSelect).Path);
            for (var p = folderOfNode; p.Length > 0; p = ConnectionLibrary.ParentOf(p))
                if (folders.TryGetValue(p, out var f)) f.IsExpanded = true;
            toSelect.IsSelected = true;
            SelectedNode = toSelect;
        }

        FolderNodeViewModel GetFolder(string path)
        {
            if (folders.TryGetValue(path, out var existing)) return existing;
            var parent = GetFolder(ConnectionLibrary.ParentOf(path));
            var folder = new FolderNodeViewModel(path, ConnectionLibrary.LeafName(path), parent.Depth + 1)
            {
                IsExpanded = filtering || !_collapsedFolders.Contains(path),
            };
            if (!filtering)
                folder.ExpansionChanged = OnFolderExpansionChanged;
            parent.Children.Add(folder);
            folders[path] = folder;
            return folder;
        }
    }

    private static IEnumerable<TreeNodeViewModel> Flatten(IEnumerable<TreeNodeViewModel> nodes) =>
        nodes.SelectMany(n => new[] { n }.Concat(Flatten(n.Children)));

    /// <summary>Folders first, then connections, each alphabetically. Applied recursively.</summary>
    private static IEnumerable<TreeNodeViewModel> Sorted(IEnumerable<TreeNodeViewModel> nodes)
    {
        var ordered = nodes
            .OrderBy(n => n is FolderNodeViewModel ? 0 : 1)
            .ThenBy(n => n.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        foreach (var folder in ordered.OfType<FolderNodeViewModel>())
        {
            var children = Sorted(folder.Children).ToList();
            folder.Children.Clear();
            foreach (var c in children) folder.Children.Add(c);
        }
        return ordered;
    }

    private void OnFolderExpansionChanged(FolderNodeViewModel folder)
    {
        if (folder.IsExpanded) _collapsedFolders.Remove(folder.Path);
        else _collapsedFolders.Add(folder.Path);
    }
}
