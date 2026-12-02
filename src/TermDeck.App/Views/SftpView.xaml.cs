using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using TermDeck.App.Services;
using TermDeck.App.ViewModels;

namespace TermDeck.App.Views;

public partial class SftpView : UserControl
{
    private bool _started;

    public SftpView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => { ApplyShortcuts(); AttachPanel(); };
        Shortcuts.Changed += ApplyShortcuts;
        Unloaded += (_, _) => { if (Vm is null) Shortcuts.Changed -= ApplyShortcuts; };
    }

    private void ApplyShortcuts()
    {
        if (Vm is { } vm)
            Shortcuts.Apply(this, Shortcuts.FilesScope, vm,
                new Dictionary<string, ICommand> { ["Filter"] = new RelayCommand(FocusFilter) });
    }

    /// <summary>Ctrl+F: put the cursor in the active pane's filter box.</summary>
    private void FocusFilter()
    {
        if (Vm is not { } vm) return;
        (vm.Remote?.IsActive == true ? RightPane : LeftPane).FocusFilter();
    }

    private SftpTabViewModel? Vm => DataContext as SftpTabViewModel;
    private SftpTabViewModel? _attached;

    private void AttachPanel()
    {
        if (_attached is not null) _attached.PropertyChanged -= OnVmPropertyChanged;
        _attached = Vm;
        if (_attached is not null) _attached.PropertyChanged += OnVmPropertyChanged;
        UpdateTerminalPanel();
    }

    private void OnVmPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SftpTabViewModel.IsTerminalPanelOpen) or nameof(SftpTabViewModel.PanelTerminal))
            UpdateTerminalPanel();
    }

    private void UpdateTerminalPanel()
    {
        var vm = Vm;
        var open = vm?.IsTerminalPanelOpen == true && vm.PanelTerminal is not null;
        if (open && TerminalHost.Content is null)
            TerminalHost.Content = new TerminalView { DataContext = vm!.PanelTerminal };

        TerminalPanel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        TerminalSplitter.Visibility = TerminalPanel.Visibility;
        TerminalRow.MinHeight = open ? 90 : 0;
        TerminalRow.Height = open
            ? new GridLength(Math.Clamp(App.Settings.FileBrowserTerminalHeight, 90, Math.Max(120, ActualHeight - 200)))
            : new GridLength(0);
        if (!open && IsLoaded)
            (vm?.Remote?.IsActive == true ? RightPane : LeftPane).FocusList();
    }

    private void OnTerminalSplitterDragCompleted(object sender, System.Windows.Controls.Primitives.DragCompletedEventArgs e)
    {
        if (TerminalRow.ActualHeight >= 90) App.Settings.FileBrowserTerminalHeight = TerminalRow.ActualHeight;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_started || Vm is not { } vm) return;
        _started = true;
        await vm.StartAsync();
        LeftPane.FocusList();
    }

    /// <summary>Tab key: jump to the other pane, like Total Commander.</summary>
    public void SwitchPane()
    {
        if (Vm is not { HasRemote: true } vm) return;
        vm.SwitchPaneCommand.Execute(null);
        (vm.Remote!.IsActive ? RightPane : LeftPane).FocusList();
    }
}
