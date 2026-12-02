using System.Text;
using System.Text.RegularExpressions;

namespace TermDeck.Core.Logging;

/// <summary>Writes a terminal session's text (without colour codes) to a file.</summary>
public sealed partial class SessionLog : IDisposable
{
    private readonly object _gate = new();
    private readonly StreamWriter _writer;
    private readonly StringBuilder _carry = new();
    private readonly Timer _flush;
    private bool _disposed;

    public string FilePath { get; }

    private SessionLog(string path)
    {
        FilePath = path;
        _writer = new StreamWriter(new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read), new UTF8Encoding(false));
        _flush = new Timer(_ => Flush(), null, 2000, 2000);
    }

    /// <summary>Creates logs\sessions\&lt;name&gt;-yyyyMMdd-HHmmss.log under <paramref name="logDirectory"/>.</summary>
    public static SessionLog Start(string logDirectory, string sessionName, string header)
    {
        var dir = Path.Combine(logDirectory, "sessions");
        Directory.CreateDirectory(dir);
        var bad = Path.GetInvalidFileNameChars();
        var safe = new string(sessionName.Select(c => bad.Contains(c) || c == ' ' ? '_' : c).ToArray());
        if (safe.Length > 60) safe = safe[..60];
        var log = new SessionLog(Path.Combine(dir, $"{safe}-{DateTime.Now:yyyyMMdd-HHmmss}.log"));
        log.Line($"=== {header} — started {DateTime.Now:yyyy-MM-dd HH:mm:ss} ===");
        return log;
    }

    public void Write(string terminalText)
    {
        lock (_gate)
        {
            if (_disposed) return;
            _carry.Append(terminalText);
            // Keep an unfinished escape sequence for the next chunk.
            var text = _carry.ToString();
            var cut = text.LastIndexOf('\x1b');
            string ready;
            if (cut >= 0 && text.Length - cut < 32 && !EscapeEnd().IsMatch(text[cut..]))
            {
                ready = text[..cut];
                _carry.Clear().Append(text[cut..]);
            }
            else
            {
                ready = text;
                _carry.Clear();
            }
            _writer.Write(Clean(ready));
        }
    }

    public void Line(string text)
    {
        lock (_gate)
        {
            if (_disposed) return;
            _writer.Write(Environment.NewLine + text + Environment.NewLine);
        }
    }

    /// <summary>Removes ANSI/VT escape sequences and stray control characters.</summary>
    public static string Clean(string s)
    {
        s = Ansi().Replace(s, "");
        var sb = new StringBuilder(s.Length);
        foreach (var c in s)
        {
            if (c == '\n') sb.Append(Environment.NewLine);
            else if (c == '\t' || c >= ' ' && c != '\x7f') sb.Append(c);
            else if (c == '\b' && sb.Length > 0 && sb[^1] != '\n') sb.Length--;
        }
        return sb.ToString();
    }

    private void Flush()
    {
        lock (_gate)
        {
            if (_disposed) return;
            try { _writer.Flush(); } catch { }
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            _flush.Dispose();
            try
            {
                _writer.Write(Environment.NewLine + $"=== ended {DateTime.Now:yyyy-MM-dd HH:mm:ss} ===" + Environment.NewLine);
                _writer.Dispose();
            }
            catch { }
        }
    }

    // CSI, OSC (BEL or ST terminated), and two-character escapes.
    [GeneratedRegex(@"\x1b\[[0-?]*[ -/]*[@-~]|\x1b\][^\x07\x1b]*(\x07|\x1b\\)|\x1b[PX^_][^\x1b]*\x1b\\|\x1b[()][0-9A-Za-z]|\x1b[@-Z\\-_=>78]")]
    private static partial Regex Ansi();

    [GeneratedRegex(@"^\x1b(\[[0-?]*[ -/]*[@-~]|\][^\x07\x1b]*(\x07|\x1b\\)|[()][0-9A-Za-z]|[@-Z\\-_=>78])")]
    private static partial Regex EscapeEnd();
}
