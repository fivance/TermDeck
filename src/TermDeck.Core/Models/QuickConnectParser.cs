namespace TermDeck.Core.Models;

/// <summary>Turns "user@host:port" style text into an unsaved bookmark.</summary>
public static class QuickConnectParser
{
    /// <summary>
    /// Accepts <c>[scheme://][user@]host[:port]</c> where scheme is ssh, sftp or rdp (default ssh).
    /// IPv6 hosts go in brackets: <c>[::1]:2222</c>. For RDP the user may be <c>DOMAIN\user</c>.
    /// </summary>
    public static bool TryParse(string? text, out Bookmark? bookmark, out string? error)
    {
        bookmark = null;
        error = null;
        var s = (text ?? "").Trim();
        if (s.Length == 0) { error = "Type a host, e.g. root@10.0.0.5"; return false; }

        var type = ConnectionType.Ssh;
        var schemeEnd = s.IndexOf("://", StringComparison.Ordinal);
        if (schemeEnd >= 0)
        {
            var scheme = s[..schemeEnd].ToLowerInvariant();
            type = scheme switch
            {
                "ssh" => ConnectionType.Ssh,
                "sftp" => ConnectionType.Sftp,
                "rdp" => ConnectionType.Rdp,
                _ => (ConnectionType)(-1),
            };
            if ((int)type < 0) { error = $"Unknown type \"{scheme}\". Use ssh://, sftp:// or rdp://."; return false; }
            s = s[(schemeEnd + 3)..].TrimEnd('/');
        }

        var user = "";
        var at = s.LastIndexOf('@');
        if (at >= 0)
        {
            user = s[..at];
            s = s[(at + 1)..];
        }

        string host;
        var port = ConnectionDefaults.DefaultPort(type);
        string? portText = null;
        if (s.StartsWith('['))
        {
            var close = s.IndexOf(']');
            if (close < 0) { error = "Missing ] after the IPv6 address."; return false; }
            host = s[1..close];
            var rest = s[(close + 1)..];
            if (rest.Length > 0)
            {
                if (!rest.StartsWith(':')) { error = "Unexpected text after the address."; return false; }
                portText = rest[1..];
            }
        }
        else
        {
            var colon = s.IndexOf(':');
            if (colon >= 0 && s.IndexOf(':', colon + 1) >= 0)
            {
                host = s; // bare IPv6 without a port
            }
            else if (colon >= 0)
            {
                host = s[..colon];
                portText = s[(colon + 1)..];
            }
            else host = s;
        }

        if (portText is not null && (!int.TryParse(portText, out port) || port is < 1 or > 65535))
        {
            error = "The port must be a number from 1 to 65535.";
            return false;
        }
        if (host.Length == 0 || host.Any(char.IsWhiteSpace))
        {
            error = "That doesn't look like a host name.";
            return false;
        }

        string? domain = null;
        var slash = user.IndexOf('\\');
        if (type == ConnectionType.Rdp && slash > 0)
        {
            domain = user[..slash];
            user = user[(slash + 1)..];
        }

        bookmark = new Bookmark
        {
            Type = type,
            Host = host,
            Port = port,
            Username = user,
            Domain = domain,
            Auth = AuthMethod.Password,
        };
        bookmark.Name = bookmark.Target;
        return true;
    }
}
