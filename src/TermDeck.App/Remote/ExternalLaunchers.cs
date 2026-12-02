using System.Diagnostics;
using Microsoft.Win32;
using TermDeck.Core.Models;

namespace TermDeck.App.Remote;

/// <summary>Starts the Windows Remote Desktop app (mstsc) for a bookmark.</summary>
public static class MstscLauncher
{
    public static void Launch(Bookmark b)
    {
        var lines = new List<string>
        {
            $"full address:s:{b.Host}:{b.Port}",
            "screen mode id:i:2",
            "prompt for credentials:i:0",
            "authentication level:i:2",
            "redirectclipboard:i:1",
        };
        if (!string.IsNullOrWhiteSpace(b.Username))
        {
            var user = string.IsNullOrWhiteSpace(b.Domain) ? b.Username : $"{b.Domain}\\{b.Username}";
            lines.Add($"username:s:{user}");
        }

        var dir = Path.Combine(Path.GetTempPath(), "TermDeck");
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, $"{Sanitize(b.Name)}.rdp");
        File.WriteAllLines(file, lines);

        Process.Start(new ProcessStartInfo("mstsc.exe", $"\"{file}\"") { UseShellExecute = true });

        // mstsc reads the file at start-up; tidy it away afterwards.
        _ = Task.Delay(TimeSpan.FromSeconds(30)).ContinueWith(_ => { try { File.Delete(file); } catch { } });
    }

    private static string Sanitize(string name)
    {
        var bad = Path.GetInvalidFileNameChars();
        var clean = new string(name.Select(c => bad.Contains(c) ? '_' : c).ToArray()).Trim();
        return clean.Length == 0 ? "connection" : clean;
    }
}

/// <summary>Finds and starts the installed TeamViewer client.</summary>
public static class TeamViewerLauncher
{
    public const string DownloadUrl = "https://www.teamviewer.com/en/download/windows/";

    public static string? FindExecutable()
    {
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            try
            {
                using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
                using var key = root.OpenSubKey(@"SOFTWARE\TeamViewer");
                if (key?.GetValue("InstallationDirectory") is string dir)
                {
                    var exe = Path.Combine(dir, "TeamViewer.exe");
                    if (File.Exists(exe)) return exe;
                }
            }
            catch { /* try the next place */ }
        }

        foreach (var pf in new[]
                 {
                     Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                     Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                     Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                 })
        {
            if (string.IsNullOrEmpty(pf)) continue;
            var exe = Path.Combine(pf, "TeamViewer", "TeamViewer.exe");
            if (File.Exists(exe)) return exe;
        }
        return null;
    }

    /// <summary>Opens a remote-control or file-transfer session. Throws if TeamViewer isn't installed.</summary>
    public static void Launch(string partnerId, string? password, bool fileTransfer)
    {
        var exe = FindExecutable() ?? throw new FileNotFoundException(
            "TeamViewer isn't installed on this PC. Install it from " + DownloadUrl);

        var psi = new ProcessStartInfo(exe) { UseShellExecute = false };
        psi.ArgumentList.Add("-i");
        psi.ArgumentList.Add(partnerId.Replace(" ", ""));
        if (!string.IsNullOrEmpty(password))
        {
            psi.ArgumentList.Add("--Password");
            psi.ArgumentList.Add(password);
        }
        if (fileTransfer)
        {
            psi.ArgumentList.Add("-m");
            psi.ArgumentList.Add("fileTransfer");
        }
        Process.Start(psi);
    }
}
