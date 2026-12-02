using Microsoft.Web.WebView2.Core;
using TermDeck.Core.Storage;

namespace TermDeck.App.Terminal;

/// <summary>One shared WebView2 environment (browser process) for all terminal tabs.</summary>
internal static class WebViewEnvironment
{
    private static Task<CoreWebView2Environment>? _environment;

    public static Task<CoreWebView2Environment> GetAsync() =>
        _environment ??= CoreWebView2Environment.CreateAsync(null, AppPaths.WebViewDataDirectory);
}
