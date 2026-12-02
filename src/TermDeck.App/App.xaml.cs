using System.Windows;
using System.Windows.Threading;
using TermDeck.App.Services;
using TermDeck.App.ViewModels;
using TermDeck.App.Views;
using TermDeck.Core.Credentials;
using TermDeck.Core.Keys;
using TermDeck.Core.Logging;
using TermDeck.Core.Security;
using TermDeck.Core.Ssh;
using TermDeck.Core.Storage;

namespace TermDeck.App;

public partial class App : Application
{
    /// <summary>The user's preferences (loaded at start-up, saved by the main view model).</summary>
    public static AppSettings Settings { get; private set; } = new();

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnUnhandledException;

        Settings = AppSettings.Load(AppSettings.DefaultPath);
        AppLog.Configure(Settings.LogDirectory, Settings.AppLogging);
        AppLog.Info($"TermDeck {typeof(App).Assembly.GetName().Version} starting");
        AppDomain.CurrentDomain.UnhandledException += (_, a) => AppLog.Error("Unhandled exception", a.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, a) => { AppLog.Warn("Unobserved task exception", a.Exception); a.SetObserved(); };
        ThemeManager.Apply(Settings);

        var protector = new DpapiSecretProtector();
        var store = new BookmarkStore(AppPaths.BookmarksFile);
        var keys = new KeyStore(AppPaths.KeysFile);
        var knownHosts = new KnownHostsStore(AppPaths.KnownHostsFile);
        var credentials = new CredentialStore(AppPaths.CredentialsFile);
        var dialogs = new DialogService(protector, keys, knownHosts, credentials);
        var services = new AppServices(dialogs, protector, keys, knownHosts, credentials, Settings);
        var vm = new MainViewModel(store, services, Settings, AppSettings.DefaultPath);
        dialogs.KeyUsage = vm.KeyUsage;
        dialogs.CredentialUsage = vm.CredentialUsage;
        dialogs.SettingsHandler = () =>
        {
            var settingsVm = new SettingsViewModel(Settings, vm.SaveSettings, vm.ImportConnectionsCommand, vm.ExportConnectionsCommand);
            new SettingsWindow { DataContext = settingsVm, Owner = Current.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive) ?? MainWindow }.ShowDialog();
        };

        var window = new MainWindow { DataContext = vm };
        MainWindow = window;
        window.Show();

        if (vm.StartupWarning is not null)
            dialogs.ShowError(vm.StartupWarning, "Connections file recovered");
    }

    protected override void OnExit(ExitEventArgs e)
    {
        AppLog.Info("TermDeck exiting");
        base.OnExit(e);
    }

    private static void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        AppLog.Error("Unhandled UI exception", e.Exception);
        MessageBox.Show(e.Exception.ToString(), "TermDeck: unexpected error",
            MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
