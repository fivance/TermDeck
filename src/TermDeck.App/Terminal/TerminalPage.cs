using System.Reflection;
using System.Text;

namespace TermDeck.App.Terminal;

/// <summary>Builds the self-contained HTML page (xterm.js + bridge) from embedded resources.</summary>
internal static class TerminalPage
{
    private static readonly Lazy<string> Html = new(Build);

    public static string Content => Html.Value;

    private static string Build()
    {
        var sb = new StringBuilder(600_000);
        sb.Append("<!doctype html><html><head><meta charset=\"utf-8\"><style>");
        sb.Append(Resource("xterm.css"));
        sb.Append("html,body{margin:0;height:100%;background:#1E1F22;overflow:hidden}");
        sb.Append("#terminal{position:absolute;top:6px;left:8px;right:2px;bottom:2px}");
        sb.Append(".xterm-viewport::-webkit-scrollbar{width:8px}");
        sb.Append(".xterm-viewport::-webkit-scrollbar-thumb{background:#ffffff40;border-radius:4px}");
        sb.Append("</style></head><body><div id=\"terminal\"></div>");
        foreach (var script in new[] { "xterm.js", "addon-fit.js", "addon-web-links.js", "bridge.js" })
            sb.Append("<script>").Append(Resource(script)).Append("</script>");
        sb.Append("</body></html>");
        return sb.ToString();
    }

    private static string Resource(string name)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("web." + name)
            ?? throw new InvalidOperationException($"Missing embedded resource web.{name}");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }
}
