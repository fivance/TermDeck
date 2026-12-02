using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using TermDeck.App.Services;
using TermDeck.App.ViewModels;

namespace TermDeck.App.Views;

public partial class MainWindow : Window
{
    private const string DragFormat = "TermDeck.TreeNode";

    private Point _dragStart;
    private TreeNodeViewModel? _dragCandidate;
    private TreeNodeViewModel? _dropHighlight;

    public MainWindow()
    {
        InitializeComponent();
        NativeMethods.UseDarkTitleBar(this);
        DataContextChanged += (_, _) => AttachViewModel();
        Closing += OnClosing;
    }

    private MainViewModel Vm => (MainViewModel)DataContext;

    // ---------- Sidebar show / hide ----------

    private void AttachViewModel()
    {
        if (DataContext is not MainViewModel vm) return;
        _tray ??= new TrayIcon(this, vm);
        _tray.UpdateVisibility();
        Shortcuts.Changed += () => _tray?.UpdateVisibility(); // settings saved: tray options may have changed
        ApplyShortcuts();
        Shortcuts.Changed -= ApplyShortcuts;
        Shortcuts.Changed += ApplyShortcuts;
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.IsSidebarVisible)) ApplySidebarVisibility();
        };
        ApplySidebarVisibility();
    }

    private void ApplyShortcuts()
    {
        if (DataContext is MainViewModel vm)
            Shortcuts.Apply(this, Shortcuts.MainScope, vm,
                new Dictionary<string, ICommand> { ["FocusSearch"] = new FocusSearchCommand(this) });
    }

    private void ApplySidebarVisibility()
    {
        if (Vm.IsSidebarVisible)
        {
            SidebarColumn.MinWidth = 200;
            SidebarColumn.Width = new GridLength(Vm.SidebarWidth);
            Sidebar.Visibility = Visibility.Visible;
            SidebarSplitter.Visibility = Visibility.Visible;
        }
        else
        {
            RememberSidebarWidth();
            SidebarColumn.MinWidth = 0;
            SidebarColumn.Width = new GridLength(0);
            Sidebar.Visibility = Visibility.Collapsed;
            SidebarSplitter.Visibility = Visibility.Collapsed;
        }
    }

    private void RememberSidebarWidth()
    {
        if (Sidebar.Visibility == Visibility.Visible && SidebarColumn.ActualWidth >= 200)
            Vm.SidebarWidth = SidebarColumn.ActualWidth;
    }

    private void OnSplitterDragCompleted(object sender, DragCompletedEventArgs e)
    {
        RememberSidebarWidth();
        Vm.SaveSettings();
    }

    private TrayIcon? _tray;

    protected override void OnStateChanged(EventArgs e)
    {
        base.OnStateChanged(e);
        if (WindowState == WindowState.Minimized && App.Settings.MinimizeToTray) _tray?.HideToTray();
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (App.Settings.CloseToTray && _tray is { ExitRequested: false })
        {
            e.Cancel = true;
            RememberSidebarWidth();
            Vm.SaveSettings();
            _tray.HideToTray();
            return;
        }
        _tray?.Dispose();
        _tray = null;
        RememberSidebarWidth();
        Vm.SaveSettings();
        Vm.CloseAllTabs();
    }

    // ---------- Tab bar: drag to reorder, middle-click to close ----------

    private const string TabDragFormat = "TermDeck.Tab";
    private Point _tabDragStart;
    private TabViewModel? _tabDragCandidate;

    private static TabViewModel? TabUnder(object source) =>
        FindAncestor<TabItem>(source as DependencyObject)?.DataContext as TabViewModel;

    private void OnTabMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (FindAncestor<Button>(e.OriginalSource as DependencyObject) is not null) { _tabDragCandidate = null; return; }
        _tabDragCandidate = TabUnder(e.OriginalSource);
        _tabDragStart = e.GetPosition(TabBar);
    }

    private void OnTabMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Middle && TabUnder(e.OriginalSource) is { } tab)
        {
            Vm.CloseTabCommand.Execute(tab);
            e.Handled = true;
        }
        _tabDragCandidate = null;
    }

    private void OnTabMouseMove(object sender, MouseEventArgs e)
    {
        if (_tabDragCandidate is null || e.LeftButton != MouseButtonState.Pressed) return;
        var d = e.GetPosition(TabBar) - _tabDragStart;
        if (Math.Abs(d.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(d.Y) < SystemParameters.MinimumVerticalDragDistance) return;

        var tab = _tabDragCandidate;
        _tabDragCandidate = null;
        Vm.SelectedTab = tab;
        DragDrop.DoDragDrop(TabBar, new DataObject(TabDragFormat, tab), DragDropEffects.Move);
    }

    private void OnTabDragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(TabDragFormat) is not TabViewModel dragged)
        {
            e.Effects = DragDropEffects.None;
            e.Handled = true;
            return;
        }
        e.Effects = DragDropEffects.Move;
        e.Handled = true;

        // Live reorder: as soon as the pointer is over another tab's half, swap into its place.
        var item = FindAncestor<TabItem>(e.OriginalSource as DependencyObject);
        if (item?.DataContext is TabViewModel target && target != dragged)
        {
            var targetIndex = Vm.Tabs.IndexOf(target);
            var draggedIndex = Vm.Tabs.IndexOf(dragged);
            var pos = e.GetPosition(item);
            var pastMiddle = pos.X > item.ActualWidth / 2;
            if (draggedIndex < targetIndex && pastMiddle || draggedIndex > targetIndex && !pastMiddle)
                Vm.ReorderTab(dragged, targetIndex);
        }
        else if (item is null && Vm.Tabs.Count > 0 && Vm.Tabs[^1] != dragged)
        {
            // Past the last tab: move to the end.
            var last = TabBar.ItemContainerGenerator.ContainerFromItem(Vm.Tabs[^1]) as TabItem;
            if (last is not null && e.GetPosition(last).X > last.ActualWidth) Vm.ReorderTab(dragged, Vm.Tabs.Count - 1);
        }
    }

    private void OnTabDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(TabDragFormat) is TabViewModel tab) Vm.SelectedTab = tab;
        e.Handled = true;
    }

    /// <summary>The tab a colour swatch menu item belongs to (the submenu inherits the tab as DataContext).</summary>
    private static (TabViewModel? Tab, string? Hex) SwatchTarget(object sender)
    {
        if (sender is not MenuItem item || item.DataContext is not TabColors.Swatch swatch) return (null, null);
        var parent = ItemsControl.ItemsControlFromItemContainer(item);
        return (parent?.DataContext as TabViewModel, swatch.Hex);
    }

    private void OnTabColorClick(object sender, RoutedEventArgs e)
    {
        var (tab, hex) = SwatchTarget(sender);
        tab?.SetTabColorCommand.Execute(hex);
    }

    private void OnTabBorderColorClick(object sender, RoutedEventArgs e)
    {
        var (tab, hex) = SwatchTarget(sender);
        tab?.SetTabBorderColorCommand.Execute(hex);
    }

    private void OnRemoveTabColors(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not TabViewModel tab) return;
        tab.SetTabColorCommand.Execute(null);
        tab.SetTabBorderColorCommand.Execute(null);
    }

    // ---------- Tree selection / open ----------

    private void OnTreeSelectionChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
        => Vm.SelectedNode = e.NewValue as TreeNodeViewModel;

    private void OnTreeDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if ((e.OriginalSource as FrameworkElement)?.DataContext is BookmarkNodeViewModel node)
        {
            Vm.OpenBookmarkCommand.Execute(node);
            e.Handled = true;
        }
    }

    /// <summary>Right-click selects the item under the mouse so the context menu acts on it.</summary>
    private void OnTreeRightMouseDown(object sender, MouseButtonEventArgs e)
    {
        var item = FindAncestor<TreeViewItem>(e.OriginalSource as DependencyObject);
        if (item is not null)
        {
            item.IsSelected = true;
            item.Focus();
        }
        else
        {
            ClearTreeSelection();
        }
    }

    private void ClearTreeSelection()
    {
        if (Vm.SelectedNode is { } node) node.IsSelected = false;
        Vm.SelectedNode = null;
    }

    // ---------- Drag and drop ----------

    private void OnTreeLeftMouseDown(object sender, MouseButtonEventArgs e)
    {
        _dragStart = e.GetPosition(BookmarkTree);
        var item = FindAncestor<TreeViewItem>(e.OriginalSource as DependencyObject);
        _dragCandidate = item?.DataContext as TreeNodeViewModel;

        // Clicking empty space deselects, so "New folder" goes to the top level.
        if (item is null && FindAncestor<ScrollBar>(e.OriginalSource as DependencyObject) is null)
            ClearTreeSelection();
    }

    private void OnTreeMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _dragCandidate is null) return;
        var delta = e.GetPosition(BookmarkTree) - _dragStart;
        if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance) return;

        var node = _dragCandidate;
        _dragCandidate = null;
        DragDrop.DoDragDrop(BookmarkTree, new DataObject(DragFormat, node), DragDropEffects.Move);
        SetDropHighlight(null);
    }

    /// <summary>Folder a drop at this point goes into: the folder under the mouse, the folder of the
    /// connection under the mouse, or the top level for empty space.</summary>
    private static (string Path, FolderNodeViewModel? Node) DropTarget(DragEventArgs e)
    {
        var item = FindAncestor<TreeViewItem>(e.OriginalSource as DependencyObject);
        switch (item?.DataContext)
        {
            case FolderNodeViewModel f:
                return (f.Path, f);
            case BookmarkNodeViewModel b:
                var parentItem = FindAncestor<TreeViewItem>(VisualTreeHelper.GetParent(item));
                return (b.Bookmark.Folder, parentItem?.DataContext as FolderNodeViewModel);
            default:
                return ("", null);
        }
    }

    private void OnTreeDragOver(object sender, DragEventArgs e)
    {
        e.Effects = DragDropEffects.None;
        if (e.Data.GetData(DragFormat) is TreeNodeViewModel node)
        {
            var (path, folderNode) = DropTarget(e);
            if (Vm.CanMove(node, path))
            {
                e.Effects = DragDropEffects.Move;
                SetDropHighlight(folderNode);
            }
            else
            {
                SetDropHighlight(null);
            }
        }
        e.Handled = true;
    }

    private void OnTreeDragLeave(object sender, DragEventArgs e) => SetDropHighlight(null);

    private void OnTreeDrop(object sender, DragEventArgs e)
    {
        SetDropHighlight(null);
        if (e.Data.GetData(DragFormat) is TreeNodeViewModel node)
            Vm.Move(node, DropTarget(e).Path);
        e.Handled = true;
    }

    private void SetDropHighlight(FolderNodeViewModel? folder)
    {
        if (ReferenceEquals(_dropHighlight, folder)) return;
        if (_dropHighlight is not null) _dropHighlight.IsDropTarget = false;
        _dropHighlight = folder;
        if (folder is not null) folder.IsDropTarget = true;
    }

    // ---------- Helpers ----------

    private static T? FindAncestor<T>(DependencyObject? d) where T : DependencyObject
    {
        while (d is not null and not T)
            d = d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
        return d as T;
    }

    private sealed class FocusSearchCommand(MainWindow window) : ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter)
        {
            if (!window.Vm.IsSidebarVisible) window.Vm.IsSidebarVisible = true;
            window.SearchBox.Focus();
            window.SearchBox.SelectAll();
        }
    }
}
