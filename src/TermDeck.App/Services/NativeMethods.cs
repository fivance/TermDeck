using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace TermDeck.App.Services;

internal static class NativeMethods
{
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X, Y; }

    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(POINT p);
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
    private const uint GA_ROOT = 2;

    /// <summary>Whether the mouse pointer is over <paramref name="window"/> (not covered by another window).</summary>
    public static bool IsCursorOverWindow(Window? window)
    {
        if (window is null) return false;
        try
        {
            var hwnd = new WindowInteropHelper(window).Handle;
            if (!GetCursorPos(out var p)) return false;
            var under = WindowFromPoint(p);
            return under != IntPtr.Zero && GetAncestor(under, GA_ROOT) == hwnd;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Makes the native title bar follow the app theme (Windows 10 20H1+ / 11).</summary>
    public static void UseDarkTitleBar(Window window)
    {
        if (new WindowInteropHelper(window).Handle != IntPtr.Zero) ApplyTitleBarTheme(window);
        else window.SourceInitialized += (_, _) => ApplyTitleBarTheme(window);
    }

    public static void ApplyTitleBarTheme(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;
        var on = ThemeManager.IsLight ? 0 : 1;
        try { DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref on, sizeof(int)); }
        catch { /* older Windows: keep default title bar */ }
    }
}
