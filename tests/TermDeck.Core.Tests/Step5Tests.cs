using TermDeck.Core.Credentials;
using TermDeck.Core.Exchange;
using TermDeck.Core.Logging;
using TermDeck.Core.Models;
using TermDeck.Core.Security;
using Xunit;

namespace TermDeck.Core.Tests;

public class ConnectionXmlTests
{
    // Reversible stand-in for DPAPI.
    private static string Protect(string s) => "P:" + s;
    private static string Unprotect(string s) => s.StartsWith("P:") ? s[2..] : throw new System.Security.Cryptography.CryptographicException();

    private static (List<string>, List<Bookmark>, List<Credential>) Sample()
    {
        var cred = new Credential { Name = "Work admin", Username = "admin", Domain = "CORP", ProtectedPassword = Protect("s3cret!"), Notes = "shared" };
        var b1 = new Bookmark { Name = "web <1> & \"co\"", Folder = "Work/Prod", Type = ConnectionType.Ssh, Host = "10.0.0.1", Port = 2222, Username = "root", ProtectedPassword = Protect("pw1"), TabColor = "#E5534B", TabBorderColor = "#3574F0", Notes = "line1\nline2" };
        var b2 = new Bookmark { Name = "desk", Type = ConnectionType.Rdp, Host = "pc1", Port = 3389, CredentialId = cred.Id };
        var b3 = new Bookmark { Name = "tv", Type = ConnectionType.TeamViewer, TeamViewerId = "123456789", Port = 0 };
        return (new List<string> { "Work", "Work/Prod", "Empty" }, new List<Bookmark> { b1, b2, b3 }, new List<Credential> { cred });
    }

    [Fact]
    public void RoundTripWithPassphrase()
    {
        var (folders, bookmarks, creds) = Sample();
        var xml = ConnectionXml.Export(folders, bookmarks, creds, Unprotect, "correct horse");
        Assert.DoesNotContain("pw1", xml);
        Assert.DoesNotContain("s3cret", xml);
        Assert.True(ConnectionXml.HasEncryptedSecrets(xml));

        var r = ConnectionXml.Import(xml, "correct horse", Protect);
        Assert.Contains("Empty", r.Folders);
        Assert.Contains("Work/Prod", r.Folders);
        Assert.Equal(3, r.Bookmarks.Count);
        var b1 = r.Bookmarks[0];
        Assert.Equal(bookmarks[0].Id, b1.Id);
        Assert.Equal("web <1> & \"co\"", b1.Name);
        Assert.Equal(2222, b1.Port);
        Assert.Equal("P:pw1", b1.ProtectedPassword);
        Assert.Equal("#E5534B", b1.TabColor);
        Assert.Equal("#3574F0", b1.TabBorderColor);
        Assert.Equal("line1\nline2", b1.Notes);
        Assert.Equal(creds[0].Id, r.Bookmarks[1].CredentialId);
        Assert.Equal("123456789", r.Bookmarks[2].TeamViewerId);
        Assert.Equal("P:s3cret!", r.Credentials[0].ProtectedPassword);
        Assert.Equal("CORP", r.Credentials[0].Domain);
        Assert.Equal(0, r.PasswordsSkipped);
    }

    [Fact]
    public void WrongPassphraseIsRejected()
    {
        var (f, b, c) = Sample();
        var xml = ConnectionXml.Export(f, b, c, Unprotect, "right");
        Assert.Throws<WrongPassphraseException>(() => ConnectionXml.Import(xml, "wrong", Protect));
    }

    [Fact]
    public void ImportWithoutPassphraseSkipsPasswords()
    {
        var (f, b, c) = Sample();
        var xml = ConnectionXml.Export(f, b, c, Unprotect, "right");
        var r = ConnectionXml.Import(xml, null, Protect);
        Assert.Equal(2, r.PasswordsSkipped);
        Assert.All(r.Bookmarks, x => Assert.Null(x.ProtectedPassword));
    }

    [Fact]
    public void ExportWithoutPassphraseHasNoSecrets()
    {
        var (f, b, c) = Sample();
        var xml = ConnectionXml.Export(f, b, c, Unprotect, null);
        Assert.False(ConnectionXml.HasEncryptedSecrets(xml));
        Assert.DoesNotContain("<Password>", xml);
        var r = ConnectionXml.Import(xml, null, Protect);
        Assert.Equal(3, r.Bookmarks.Count);
    }

    [Fact]
    public void RejectsOtherXml()
    {
        Assert.Throws<FormatException>(() => ConnectionXml.Import("<foo/>", null, Protect));
    }
}

public class CredentialTests
{
    [Fact]
    public void ApplyUsesCredentialLogin()
    {
        var dir = Directory.CreateTempSubdirectory();
        var store = new CredentialStore(Path.Combine(dir.FullName, "c.json"));
        var keyId = Guid.NewGuid();
        var c = new Credential { Name = "k", Username = "deploy", Auth = AuthMethod.Key, KeyId = keyId, Domain = "D" };
        store.Upsert(c);

        var ssh = new Bookmark { Type = ConnectionType.Ssh, Host = "h", Username = "old", CredentialId = c.Id };
        var applied = store.Apply(ssh);
        Assert.Equal("deploy", applied.Username);
        Assert.Equal(AuthMethod.Key, applied.Auth);
        Assert.Equal(keyId, applied.KeyId);
        Assert.Equal("old", ssh.Username); // original untouched

        var rdp = store.Apply(new Bookmark { Type = ConnectionType.Rdp, Host = "h", CredentialId = c.Id });
        Assert.Equal(AuthMethod.Password, rdp.Auth);
        Assert.Equal("D", rdp.Domain);

        var reloaded = new CredentialStore(Path.Combine(dir.FullName, "c.json"));
        Assert.Equal("deploy", reloaded.Find(c.Id)!.Username);

        var plain = new Bookmark { Host = "x" };
        Assert.Same(plain, store.Apply(plain));
    }
}

public class PasswordStrengthTests
{
    [Theory]
    [InlineData("", StrengthLevel.None)]
    [InlineData("123456", StrengthLevel.VeryWeak)]
    [InlineData("Password1!", StrengthLevel.VeryWeak)]
    [InlineData("aaaaaaaaaaaa", StrengthLevel.VeryWeak)]
    [InlineData("k7#Tq9!vLm2$Xw", StrengthLevel.Strong)]
    [InlineData("correct horse battery staple tuna", StrengthLevel.VeryStrong)]
    public void Levels(string pw, StrengthLevel expected)
    {
        var r = PasswordStrength.Evaluate(pw);
        if (expected == StrengthLevel.Strong) Assert.True(r.Level >= StrengthLevel.Strong, r.ToString());
        else Assert.Equal(expected, r.Level);
    }
}

public class SessionLogTests
{
    [Fact]
    public void StripsEscapes()
    {
        Assert.Equal("hello world", SessionLog.Clean("\x1b[1;32mhello\x1b[0m \x1b]0;title\x07world"));
        Assert.Equal("ab", SessionLog.Clean("abc\b"));
    }

    [Fact]
    public void WritesFileAcrossSplitEscapes()
    {
        var dir = Directory.CreateTempSubdirectory();
        string path;
        using (var log = SessionLog.Start(dir.FullName, "my server", "ssh root@h"))
        {
            log.Write("one \x1b[3");
            log.Write("1mred\x1b[0m\r\ntwo");
            path = log.FilePath;
        }
        var text = File.ReadAllText(path);
        Assert.Contains("one red", text);
        Assert.Contains("two", text);
        Assert.False(text.Contains('\x1b'), "escape left in log");
        Assert.Contains("my_server-", Path.GetFileName(path));
    }
}
