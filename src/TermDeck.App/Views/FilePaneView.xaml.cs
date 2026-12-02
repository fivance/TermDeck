using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using TermDeck.App.ViewModels;
using TermDeck.Core.Files;

namespace TermDeck.App.Views;

/// <summary>Payload for dragging files between the two panes.</summary>
public sealed record PaneDragData(FilePaneViewModel Source, IReadOnlyList<FileEntry> Entries);

public partial class FilePaneView : UserControl
{
    public const string DragFormat = "TermDeck.Files";

    private FilePaneViewModel? _pane;
    private Point _dragStart;
    private bool _dragArmed;
    private FileItemViewModel? _pendingSelect;

    public FilePaneView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Attach(DataContext as FilePaneViewModel);
    }

    private SftpTabViewModel? Owner => FindAncestor<SftpView>(this)?.DataContext as SftpTabViewModel;

    private void Attach(FilePaneViewModel? pane)
    {
        if (_pane is not null) _pane.FocusRequested -= OnFocusRequested;
        _pane = pane;
        if (pane is null) return;
        pane.FocusRequested += OnFocusRequested;
        PermissionsColumn.Width = pane.IsRemote ? 100 : 0;
    }

    /// <summary>Puts keyboard focus on the list (current item), e.g. after Tab switches panes.</summary>
    public void FocusFilter()
    {
        FilterBox.Focus();
        FilterBox.SelectAll();
    }

    private void OnFilterKeyDown(object sender, KeyEventArgs e)
    {
        if (DataContext is not FilePaneViewModel vm) return;
        switch (e.Key)
        {
            case Key.Escape:
                vm.FilterText = "";
                FocusList();
                e.Handled = true;
                break;
            case Key.Down:
            case Key.Enter:
                FocusList();
                e.Handled = true;
                break;
        }
    }

    public void FocusList()
    {
        var item = List.SelectedItem ?? (List.Items.Count > 0 ? List.Items[0] : null);
        if (item is null)
        {
            List.Focus();
            return;
        }
        List.ScrollIntoView(item);
        List.UpdateLayout();
        if (List.ItemContainerGenerator.ContainerFromItem(item) is ListViewItem container) container.Focus();
        else List.Focus();
    }

    private void OnFocusRequested(FileItemViewModel item)
    {
        var hadFocus = List.IsKeyboardFocusWithin;
        List.SelectedItem = item;
        List.ScrollIntoView(item);
        if (hadFocus || _pane?.IsActive == true)
            Dispatcher.BeginInvoke(FocusList, System.Windows.Threading.DispatcherPriority.Input);
    }

    private void OnGotFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (_pane is not null && !_pane.IsActive) Owner?.Activate(_pane);
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_pane is null) return;
        _pane.SelectedItems = List.SelectedItems.Cast<FileItemViewModel>().ToList();
        _pane.UpdateStatus();
    }

    private void OnDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (ItemUnder(e.OriginalSource) is { } item && _pane is not null && Owner is { } owner)
        {
            _ = owner.OpenItemAsync(_pane, item);
            e.Handled = true;
        }
    }

    private void OnListKeyDown(object sender, KeyEventArgs e)
    {
        if (_pane is null || Owner is not { } owner) return;
        var mods = Keyboard.Modifiers;
        switch (e.Key)
        {
            case Key.Enter when List.SelectedItem is FileItemViewModel item:
                _ = owner.OpenItemAsync(_pane, item);
                e.Handled = true;
                break;
            case Key.Escape when _pane.IsFiltered:
                _pane.FilterText = "";
                e.Handled = true;
                break;
            case Key.Back:
                _ = _pane.Up();
                e.Handled = true;
                break;
            case Key.Delete:
                owner.DeleteCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.Tab when mods == ModifierKeys.None:
                FindAncestor<SftpView>(this)?.SwitchPane();
                e.Handled = true;
                break;
            case Key.A when mods == ModifierKeys.Control:
                List.SelectAll();
                e.Handled = true;
                break;
        }
    }

    // ---------- Context menu ----------

    /// <summary>Right-click selects the row under the mouse (keeping a multi-selection it belongs to).</summary>
    private void OnRightMouseDown(object sender, MouseButtonEventArgs e)
    {
        var item = ItemUnder(e.OriginalSource);
        if (item is null)
        {
            List.SelectedItems.Clear();
            List.Focus();
        }
        else
        {
            if (!List.SelectedItems.Contains(item)) List.SelectedItem = item;
            if (List.ItemContainerGenerator.ContainerFromItem(item) is ListViewItem c) c.Focus();
        }
        if (_pane is not null) Owner?.Activate(_pane);
    }

    private void OnContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (_pane is null || Owner is not { } owner || List.ContextMenu is not { } menu)
        {
            e.Handled = true;
            return;
        }
        var pane = _pane;
        var selected = pane.SelectedItems.Where(i => !i.IsParentLink).ToList();
        var one = selected.Count == 1 ? selected[0] : null;
        var other = pane.IsRemote ? "this PC" : "the server";

        menu.Items.Clear();
        if (one is not null)
            Add(menu, one.IsDirectory ? "Open" : pane.IsRemote ? "Open (download a copy)" : "Open", "Enter",
                () => _ = owner.OpenItemAsync(pane, one));
        if (selected.Count > 0)
        {
            Add(menu, $"Copy to {other}", "F5", owner.CopyCommand, enabled: owner.HasRemote);
            Add(menu, $"Move to {other}", "F6", owner.MoveCommand, enabled: owner.HasRemote);
            menu.Items.Add(new Separator());
            Add(menu, "Rename…", "F2", owner.RenameCommand, enabled: one is not null);
            Add(menu, selected.Count == 1 ? "Delete" : $"Delete {selected.Count} items", "F8", owner.DeleteCommand);
            Add(menu, selected.Count == 1 ? "Copy path" : "Copy paths", "",
                () => SetClipboard(string.Join(Environment.NewLine, selected.Select(i => i.Entry.FullPath))));
            menu.Items.Add(new Separator());
        }
        Add(menu, "New folder…", "F7", owner.NewFolderCommand);
        Add(menu, "Refresh", "Ctrl+R", pane.RefreshCommand);
        Add(menu, "Copy current folder path", "", () => SetClipboard(pane.CurrentPath));
        var hidden = new MenuItem { Header = "Show hidden files", InputGestureText = "Ctrl+H", IsCheckable = true, IsChecked = pane.ShowHidden };
        hidden.Click += (_, _) => owner.ToggleHiddenCommand.Execute(null);
        menu.Items.Add(hidden);
        if (!pane.IsRemote)
            Add(menu, "Show in Explorer", "", () => ShowInExplorer(one?.Entry.FullPath ?? pane.CurrentPath, one is not null));
        menu.Items.Add(new Separator());
        Add(menu, "Open SSH terminal", "Ctrl+T", owner.OpenTerminalCommand);
    }

    private static void Add(ContextMenu menu, string header, string gesture, ICommand command, bool enabled = true)
    {
        menu.Items.Add(new MenuItem { Header = header, InputGestureText = gesture, Command = command, IsEnabled = enabled });
    }

    private static void Add(ContextMenu menu, string header, string gesture, Action action)
    {
        var item = new MenuItem { Header = header, InputGestureText = gesture };
        item.Click += (_, _) => action();
        menu.Items.Add(item);
    }

    private static void SetClipboard(string text)
    {
        try { Clipboard.SetText(text); }
        catch (System.Runtime.InteropServices.COMException) { /* clipboard busy */ }
    }

    private static void ShowInExplorer(string path, bool select)
    {
        var args = select ? $"/select,\"{path}\"" : $"\"{path}\"";
        try { System.Diagnostics.Process.Start("explorer.exe", args); }
        catch (Exception) { /* nothing useful to do */ }
    }

    // ---------- Drag and drop ----------

    private void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        _dragStart = e.GetPosition(List);
        var item = ItemUnder(e.OriginalSource);
        _dragArmed = item is { IsParentLink: false };
        _pendingSelect = null;

        // Clicking an already-selected item keeps a multi-selection so it can be dragged as a group;
        // the single selection is applied on mouse-up if no drag happened.
        if (item is not null && e.ClickCount == 1 && Keyboard.Modifiers == ModifierKeys.None
            && List.SelectedItems.Count > 1 && List.SelectedItems.Contains(item))
        {
            _pendingSelect = item;
            if (List.ItemContainerGenerator.ContainerFromItem(item) is ListViewItem c) c.Focus();
            e.Handled = true;
        }
    }

    private void OnMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_pendingSelect is { } item)
        {
            _pendingSelect = null;
            List.SelectedItem = item;
        }
        _dragArmed = false;
    }

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        if (!_dragArmed || e.LeftButton != MouseButtonState.Pressed || _pane is null) return;
        var d = e.GetPosition(List) - _dragStart;
        if (Math.Abs(d.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(d.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        _dragArmed = false;
        _pendingSelect = null;

        var entries = _pane.SelectedEntries.ToList();
        if (entries.Count == 0) return;
        var data = new DataObject(DragFormat, new PaneDragData(_pane, entries));
        var allowed = DragDropEffects.Copy | DragDropEffects.Move;
        if (_pane.IsRemote && Owner is { } owner)
        {
            // Server files can be dropped into Explorer too: offer temp paths, and download them
            // just before the drop lands outside TermDeck (see OnQueryContinueDrag).
            var temp = Path.Combine(Path.GetTempPath(), "TermDeck", "drag-" + Guid.NewGuid().ToString("N")[..8]);
            var paths = new System.Collections.Specialized.StringCollection();
            paths.AddRange(entries.Select(x => Path.Combine(temp, x.Name)).ToArray());
            data.SetFileDropList(paths);
            var downloaded = false;
            QueryContinueDragEventHandler handler = (_, q) =>
            {
                if (q.EscapePressed) { q.Action = DragAction.Cancel; q.Handled = true; return; }
                if ((q.KeyStates & DragDropKeyStates.LeftMouseButton) != 0 || downloaded) return;
                downloaded = true;
                if (Services.NativeMethods.IsCursorOverWindow(Window.GetWindow(this))) return; // our own panes handle it
                Mouse.OverrideCursor = Cursors.Wait;
                try
                {
                    if (!owner.DownloadForDragOut(entries, temp)) { q.Action = DragAction.Cancel; q.Handled = true; }
                }
                finally { Mouse.OverrideCursor = null; }
            };
            List.QueryContinueDrag += handler;
            try { DragDrop.DoDragDrop(List, data, allowed); }
            finally { List.QueryContinueDrag -= handler; }
            return;
        }
        if (!_pane.IsRemote)
        {
            // Local files can also be dropped into Explorer or other apps. Only allow copy there, so
            // Explorer never moves the user's files away; Shift+drop onto the server pane still moves (handled by us).
            var paths = new System.Collections.Specialized.StringCollection();
            paths.AddRange(entries.Select(x => x.FullPath).ToArray());
            data.SetFileDropList(paths);
            allowed = DragDropEffects.Copy;
        }
        DragDrop.DoDragDrop(List, data, allowed);
    }

    /// <summary>Folder a drop lands in: a folder row under the mouse, else the current folder.</summary>
    private string DropFolder(DragEventArgs e) =>
        ItemUnder(e.OriginalSource) is { IsDirectory: true, IsParentLink: false } item ? item.Entry.FullPath : _pane!.CurrentPath;

    private void OnDragOver(object sender, DragEventArgs e)
    {
        e.Effects = DragDropEffects.None;
        if (_pane is not null && Owner is { HasRemote: true })
        {
            if (e.Data.GetData(DragFormat) is PaneDragData p && p.Source != _pane)
                e.Effects = (e.KeyStates & DragDropKeyStates.ShiftKey) != 0 && (e.AllowedEffects & DragDropEffects.Move) != 0
                    ? DragDropEffects.Move
                    : DragDropEffects.Copy;
            else if (_pane.IsRemote && !e.Data.GetDataPresent(DragFormat) && e.Data.GetDataPresent(DataFormats.FileDrop))
                e.Effects = DragDropEffects.Copy;
        }
        e.Handled = true;
    }

    private void OnDrop(object sender, DragEventArgs e)
    {
        if (_pane is null || Owner is not { } owner) return;
        var folder = DropFolder(e);
        if (e.Data.GetData(DragFormat) is PaneDragData p)
        {
            if (p.Source != _pane)
                owner.Enqueue(p.Source, p.Entries, folder, move: (e.KeyStates & DragDropKeyStates.ShiftKey) != 0);
        }
        else if (_pane.IsRemote && e.Data.GetData(DataFormats.FileDrop) is string[] paths)
        {
            _ = owner.UploadExternalAsync(paths, folder);
        }
        e.Handled = true;
    }

    // ---------- Helpers ----------

    private static FileItemViewModel? ItemUnder(object source) =>
        FindAncestor<ListViewItem>(source as DependencyObject)?.DataContext as FileItemViewModel;

    private static T? FindAncestor<T>(DependencyObject? d) where T : DependencyObject
    {
        while (d is not null and not T)
            d = d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
        return d as T;
    }
}
