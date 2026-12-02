using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using TermDeck.Core.Models;

namespace TermDeck.App.ViewModels;

public abstract partial class TreeNodeViewModel : ObservableObject
{
    protected TreeNodeViewModel(int depth) => Depth = depth;

    public int Depth { get; }

    public abstract string Name { get; }

    public ObservableCollection<TreeNodeViewModel> Children { get; } = new();

    [ObservableProperty]
    private bool _isExpanded;

    [ObservableProperty]
    private bool _isSelected;

    /// <summary>True while something is being dragged over this folder.</summary>
    [ObservableProperty]
    private bool _isDropTarget;

    partial void OnIsExpandedChanged(bool value) => OnExpandedChanged(value);

    protected virtual void OnExpandedChanged(bool value) { }
}

public sealed partial class FolderNodeViewModel : TreeNodeViewModel
{
    private readonly string _name;

    public FolderNodeViewModel(string path, string name, int depth) : base(depth)
    {
        Path = path;
        _name = name;
    }

    /// <summary>Full folder path, e.g. "Work/Production".</summary>
    public string Path { get; }

    public override string Name => _name;

    /// <summary>Called when the user expands or collapses the folder.</summary>
    public Action<FolderNodeViewModel>? ExpansionChanged { get; set; }

    public int BookmarkCount =>
        Children.Sum(c => c is FolderNodeViewModel f ? f.BookmarkCount : 1);

    protected override void OnExpandedChanged(bool value) => ExpansionChanged?.Invoke(this);
}

public sealed class BookmarkNodeViewModel : TreeNodeViewModel
{
    public BookmarkNodeViewModel(Bookmark bookmark, int depth) : base(depth) => Bookmark = bookmark;

    public Bookmark Bookmark { get; }

    public override string Name => Bookmark.Name;

    public ConnectionType Type => Bookmark.Type;

    public string Target => Bookmark.Target;

    /// <summary>The connection's tab colour, shown as a small bar in the tree.</summary>
    public System.Windows.Media.Brush? ColorBrush => TabColors.Solid(Bookmark.TabColor);

    public string ToolTip =>
        $"{ConnectionDefaults.DisplayName(Bookmark.Type)}  ·  {Bookmark.Target}" +
        (string.IsNullOrWhiteSpace(Bookmark.Notes) ? "" : "\n" + Bookmark.Notes);
}
