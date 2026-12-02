using System.Windows;
using TermDeck.App.Services;
using TermDeck.Core.Files;

namespace TermDeck.App.Views;

public partial class ConflictDialog : Window
{
    public ConflictDialog(TransferConflict c)
    {
        InitializeComponent();
        NativeMethods.UseDarkTitleBar(this);
        PathText.Text = c.TargetPath;
        ExistingText.Text = $"{TransferJob.FormatSize(c.TargetSize)}  ·  {c.TargetModified:yyyy-MM-dd HH:mm}";
        NewText.Text = $"{TransferJob.FormatSize(c.SourceSize)}  ·  {c.SourceModified:yyyy-MM-dd HH:mm}";
    }

    public ConflictChoice Choice { get; private set; } = ConflictChoice.Cancel;

    private void Close(ConflictChoice choice)
    {
        Choice = choice;
        DialogResult = true;
    }

    private void OnOverwrite(object sender, RoutedEventArgs e) => Close(ConflictChoice.Overwrite);
    private void OnOverwriteAll(object sender, RoutedEventArgs e) => Close(ConflictChoice.OverwriteAll);
    private void OnSkip(object sender, RoutedEventArgs e) => Close(ConflictChoice.Skip);
    private void OnSkipAll(object sender, RoutedEventArgs e) => Close(ConflictChoice.SkipAll);
    private void OnCancel(object sender, RoutedEventArgs e) => Close(ConflictChoice.Cancel);
}
