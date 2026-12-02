namespace TermDeck.Core.Storage;

public static class AppPaths
{
    public static string DataDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TermDeck");

    public static string BookmarksFile => Path.Combine(DataDirectory, "bookmarks.json");

    public static string KeysFile => Path.Combine(DataDirectory, "keys.json");

    public static string KnownHostsFile => Path.Combine(DataDirectory, "known_hosts.json");

    public static string CredentialsFile => Path.Combine(DataDirectory, "credentials.json");

    public static string DefaultLogDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TermDeck", "logs");

    public static string WebViewDataDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TermDeck", "WebView2");
}
