using TermDeck.Core.Models;
using Xunit;

namespace TermDeck.Core.Tests;

public class QuickConnectTests
{
    [Theory]
    [InlineData("root@10.0.0.5", ConnectionType.Ssh, "root", "10.0.0.5", 22)]
    [InlineData("admin@server:2222", ConnectionType.Ssh, "admin", "server", 2222)]
    [InlineData("server", ConnectionType.Ssh, "", "server", 22)]
    [InlineData("sftp://deploy@files.example.com", ConnectionType.Sftp, "deploy", "files.example.com", 22)]
    [InlineData("rdp://winbox", ConnectionType.Rdp, "", "winbox", 3389)]
    [InlineData("RDP://me@winbox:3390/", ConnectionType.Rdp, "me", "winbox", 3390)]
    [InlineData("u@[::1]:2200", ConnectionType.Ssh, "u", "::1", 2200)]
    [InlineData("fe80::1", ConnectionType.Ssh, "", "fe80::1", 22)]
    [InlineData("  me@host  ", ConnectionType.Ssh, "me", "host", 22)]
    public void Parses(string text, ConnectionType type, string user, string host, int port)
    {
        Assert.True(QuickConnectParser.TryParse(text, out var b, out var error), error);
        Assert.Equal(type, b!.Type);
        Assert.Equal(user, b.Username);
        Assert.Equal(host, b.Host);
        Assert.Equal(port, b.Port);
        Assert.False(string.IsNullOrEmpty(b.Name));
    }

    [Fact]
    public void RdpDomainUser()
    {
        Assert.True(QuickConnectParser.TryParse(@"rdp://CORP\fran@pc1", out var b, out _));
        Assert.Equal("CORP", b!.Domain);
        Assert.Equal("fran", b.Username);
    }

    [Theory]
    [InlineData("")]
    [InlineData("host:99999")]
    [InlineData("host:abc")]
    [InlineData("ftp://host")]
    [InlineData("[::1")]
    [InlineData("my host")]
    public void Rejects(string text)
    {
        Assert.False(QuickConnectParser.TryParse(text, out _, out var error));
        Assert.False(string.IsNullOrEmpty(error));
    }
}
