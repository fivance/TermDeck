using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using TermDeck.Core.Credentials;
using TermDeck.Core.Models;

namespace TermDeck.Core.Exchange;

/// <summary>What an XML file contained.</summary>
public sealed class ConnectionExport
{
    public List<string> Folders { get; } = new();
    public List<Bookmark> Bookmarks { get; } = new();
    public List<Credential> Credentials { get; } = new();
    /// <summary>Passwords that were in the file but couldn't be stored (no passphrase).</summary>
    public int PasswordsSkipped { get; set; }
}

public sealed class WrongPassphraseException : Exception
{
    public WrongPassphraseException() : base("The passphrase is wrong.") { }
}

/// <summary>
/// Exports / imports all connections, folders and credentials as XML.
/// Passwords are only exported when a passphrase is given; they are then encrypted with
/// AES-256-GCM using a key derived from the passphrase (PBKDF2-SHA256), so the file can move to another PC.
/// </summary>
public static class ConnectionXml
{
    public const int Version = 1;
    private const int Iterations = 310_000;
    private const string CheckText = "TermDeck";

    public static string Export(
        IEnumerable<string> folders,
        IEnumerable<Bookmark> bookmarks,
        IEnumerable<Credential> credentials,
        Func<string, string> unprotect,
        string? passphrase)
    {
        byte[]? key = null;
        var root = new XElement("TermDeck",
            new XAttribute("version", Version),
            new XAttribute("exported", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture)));

        if (!string.IsNullOrEmpty(passphrase))
        {
            var salt = RandomNumberGenerator.GetBytes(16);
            key = DeriveKey(passphrase, salt, Iterations);
            root.Add(new XElement("Encryption",
                new XAttribute("algorithm", "AES-256-GCM"),
                new XAttribute("kdf", "PBKDF2-SHA256"),
                new XAttribute("iterations", Iterations),
                new XAttribute("salt", Convert.ToBase64String(salt)),
                new XAttribute("check", Encrypt(key, CheckText))));
        }

        string? Secret(string? protectedValue)
        {
            if (key is null || string.IsNullOrEmpty(protectedValue)) return null;
            try { return Encrypt(key, unprotect(protectedValue)); }
            catch (CryptographicException) { return null; } // saved on another account: skip
        }

        root.Add(new XElement("Folders",
            folders.OrderBy(f => f, StringComparer.OrdinalIgnoreCase).Select(f => new XElement("Folder", new XAttribute("path", f)))));

        root.Add(new XElement("Credentials", credentials.Select(c => new XElement("Credential",
            Attr("id", c.Id),
            Attr("name", c.Name),
            Attr("username", c.Username),
            Attr("domain", c.Domain),
            Attr("auth", c.Auth),
            Attr("keyId", c.KeyId),
            Elem("Password", Secret(c.ProtectedPassword)),
            Elem("Notes", c.Notes)))));

        root.Add(new XElement("Connections", bookmarks.Select(b => new XElement("Connection",
            Attr("id", b.Id),
            Attr("name", b.Name),
            Attr("folder", b.Folder),
            Attr("type", b.Type),
            Attr("host", b.Host),
            Attr("port", b.Port),
            Attr("username", b.Username),
            Attr("auth", b.Auth),
            Attr("keyId", b.KeyId),
            Attr("credentialId", b.CredentialId),
            Attr("domain", b.Domain),
            Attr("teamViewerId", b.TeamViewerId),
            Attr("tabColor", b.TabColor),
            Attr("tabBorderColor", b.TabBorderColor),
            Attr("created", b.CreatedUtc.ToString("o", CultureInfo.InvariantCulture)),
            Elem("Password", Secret(b.ProtectedPassword)),
            Elem("Notes", b.Notes)))));

        var doc = new XDocument(new XDeclaration("1.0", "utf-8", null),
            new XComment(" TermDeck connections. Passwords, if present, are encrypted with the export passphrase. "),
            root);
        var sb = new StringBuilder();
        using (var w = new Utf8StringWriter(sb)) doc.Save(w);
        return sb.ToString();
    }

    /// <summary>True when the file has encrypted passwords (so a passphrase is needed to import them).</summary>
    public static bool HasEncryptedSecrets(string xml) => XDocument.Parse(xml).Root?.Element("Encryption") is not null;

    /// <param name="passphrase">Null to import without passwords.</param>
    /// <param name="protect">Re-protects imported passwords for this PC (DPAPI).</param>
    public static ConnectionExport Import(string xml, string? passphrase, Func<string, string> protect)
    {
        var doc = XDocument.Parse(xml);
        var root = doc.Root;
        if (root is null || root.Name != "TermDeck")
            throw new FormatException("This isn't a TermDeck connections file.");

        byte[]? key = null;
        if (root.Element("Encryption") is { } enc && passphrase is not null)
        {
            var salt = Convert.FromBase64String((string?)enc.Attribute("salt") ?? "");
            var iterations = (int?)enc.Attribute("iterations") ?? Iterations;
            key = DeriveKey(passphrase, salt, iterations);
            try
            {
                if (Decrypt(key, (string?)enc.Attribute("check") ?? "") != CheckText) throw new WrongPassphraseException();
            }
            catch (CryptographicException) { throw new WrongPassphraseException(); }
            catch (FormatException) { throw new WrongPassphraseException(); }
        }

        var result = new ConnectionExport();
        string? Secret(XElement parent)
        {
            var value = (string?)parent.Element("Password");
            if (string.IsNullOrEmpty(value)) return null;
            if (key is null) { result.PasswordsSkipped++; return null; }
            return protect(Decrypt(key, value));
        }

        foreach (var f in root.Element("Folders")?.Elements("Folder") ?? Enumerable.Empty<XElement>())
        {
            var path = Bookmark.NormalizeFolder((string?)f.Attribute("path"));
            if (path.Length > 0) result.Folders.Add(path);
        }

        foreach (var c in root.Element("Credentials")?.Elements("Credential") ?? Enumerable.Empty<XElement>())
        {
            result.Credentials.Add(new Credential
            {
                Id = GuidOr(c, "id") ?? Guid.NewGuid(),
                Name = Str(c, "name"),
                Username = Str(c, "username"),
                Domain = NullIfEmpty(Str(c, "domain")),
                Auth = EnumOr(c, "auth", AuthMethod.Password),
                KeyId = GuidOr(c, "keyId"),
                ProtectedPassword = Secret(c),
                Notes = (string?)c.Element("Notes") ?? "",
            });
        }

        foreach (var x in root.Element("Connections")?.Elements("Connection") ?? Enumerable.Empty<XElement>())
        {
            var type = EnumOr(x, "type", ConnectionType.Ssh);
            var b = new Bookmark
            {
                Id = GuidOr(x, "id") ?? Guid.NewGuid(),
                Name = Str(x, "name"),
                Folder = Bookmark.NormalizeFolder(Str(x, "folder")),
                Type = type,
                Host = Str(x, "host"),
                Port = int.TryParse(Str(x, "port"), out var port) ? port : ConnectionDefaults.DefaultPort(type),
                Username = Str(x, "username"),
                Auth = EnumOr(x, "auth", AuthMethod.Password),
                KeyId = GuidOr(x, "keyId"),
                CredentialId = GuidOr(x, "credentialId"),
                Domain = NullIfEmpty(Str(x, "domain")),
                TeamViewerId = NullIfEmpty(Str(x, "teamViewerId")),
                TabColor = NullIfEmpty(Str(x, "tabColor")),
                TabBorderColor = NullIfEmpty(Str(x, "tabBorderColor")),
                CreatedUtc = DateTime.TryParse(Str(x, "created"), CultureInfo.InvariantCulture,
                    DateTimeStyles.RoundtripKind, out var created) ? created : DateTime.UtcNow,
                ProtectedPassword = Secret(x),
                Notes = (string?)x.Element("Notes") ?? "",
            };
            if (string.IsNullOrWhiteSpace(b.Name)) b.Name = b.Target;
            result.Bookmarks.Add(b);
            if (b.Folder.Length > 0) result.Folders.Add(b.Folder);
        }
        return result;
    }

    // ---------- helpers ----------

    private static XAttribute? Attr(string name, object? value) => value switch
    {
        null => null,
        string s when s.Length == 0 => null,
        _ => new XAttribute(name, value is Enum e ? e.ToString() : Convert.ToString(value, CultureInfo.InvariantCulture)!),
    };

    private static XElement? Elem(string name, string? value) => string.IsNullOrEmpty(value) ? null : new XElement(name, value);

    private static string Str(XElement e, string attr) => (string?)e.Attribute(attr) ?? "";
    private static string? NullIfEmpty(string s) => string.IsNullOrWhiteSpace(s) ? null : s;
    private static Guid? GuidOr(XElement e, string attr) => Guid.TryParse(Str(e, attr), out var g) ? g : null;
    private static T EnumOr<T>(XElement e, string attr, T fallback) where T : struct, Enum =>
        Enum.TryParse<T>(Str(e, attr), ignoreCase: true, out var v) ? v : fallback;

    private static byte[] DeriveKey(string passphrase, byte[] salt, int iterations) =>
        Rfc2898DeriveBytes.Pbkdf2(passphrase, salt, iterations, HashAlgorithmName.SHA256, 32);

    private static string Encrypt(byte[] key, string plaintext)
    {
        var nonce = RandomNumberGenerator.GetBytes(12);
        var plain = Encoding.UTF8.GetBytes(plaintext);
        var cipher = new byte[plain.Length];
        var tag = new byte[16];
        using (var aes = new AesGcm(key, 16)) aes.Encrypt(nonce, plain, cipher, tag);
        return Convert.ToBase64String(nonce.Concat(cipher).Concat(tag).ToArray());
    }

    private static string Decrypt(byte[] key, string base64)
    {
        var data = Convert.FromBase64String(base64);
        if (data.Length < 28) throw new CryptographicException("Too short.");
        var nonce = data[..12];
        var tag = data[^16..];
        var cipher = data[12..^16];
        var plain = new byte[cipher.Length];
        using (var aes = new AesGcm(key, 16)) aes.Decrypt(nonce, cipher, tag, plain);
        return Encoding.UTF8.GetString(plain);
    }

    private sealed class Utf8StringWriter : StringWriter
    {
        public Utf8StringWriter(StringBuilder sb) : base(sb, CultureInfo.InvariantCulture) { }
        public override Encoding Encoding => Encoding.UTF8;
    }
}
