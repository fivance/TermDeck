using System.Text;

namespace TermDeck.Core.Logging;

/// <summary>
/// Simple daily log file (termdeck-yyyyMMdd.log). Thread-safe, never throws, keeps 30 days.
/// Never log passwords or keys.
/// </summary>
public static class AppLog
{
    private static readonly object Gate = new();
    private static string _directory = Storage.AppPaths.DefaultLogDirectory;
    private static bool _enabled;
    private static DateTime _lastCleanup;

    public static string Directory => _directory;
    public static bool Enabled => _enabled;

    public static string CurrentFile => Path.Combine(_directory, $"termdeck-{DateTime.Now:yyyyMMdd}.log");

    public static void Configure(string? directory, bool enabled)
    {
        lock (Gate)
        {
            _directory = string.IsNullOrWhiteSpace(directory) ? Storage.AppPaths.DefaultLogDirectory : directory!;
            _enabled = enabled;
        }
    }

    public static void Info(string message) => Write("INFO ", message, null);
    public static void Warn(string message, Exception? ex = null) => Write("WARN ", message, ex);
    public static void Error(string message, Exception? ex = null) => Write("ERROR", message, ex);

    private static void Write(string level, string message, Exception? ex)
    {
        if (!_enabled) return;
        var sb = new StringBuilder();
        sb.Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff")).Append(' ').Append(level).Append(' ')
          .Append(message.Replace("\r", " ").Replace("\n", " "));
        if (ex is not null) sb.AppendLine().Append("    ").Append(ex.ToString().Replace("\n", "\n    "));
        sb.AppendLine();
        try
        {
            lock (Gate)
            {
                System.IO.Directory.CreateDirectory(_directory);
                File.AppendAllText(CurrentFile, sb.ToString());
                if (DateTime.Now - _lastCleanup > TimeSpan.FromHours(12)) Cleanup();
            }
        }
        catch
        {
            // Logging must never break the app.
        }
    }

    private static void Cleanup()
    {
        _lastCleanup = DateTime.Now;
        foreach (var f in System.IO.Directory.EnumerateFiles(_directory, "termdeck-*.log"))
        {
            try { if (File.GetLastWriteTime(f) < DateTime.Now.AddDays(-30)) File.Delete(f); } catch { }
        }
    }
}
