using TermDeck.Core.Models;
using Xunit;

namespace TermDeck.Core.Tests;

public class BookmarkModelTests
{
    [Theory]
    [InlineData(null, "")]
    [InlineData("  ", "")]
    [InlineData("Work", "Work")]
    [InlineData(" Work / Prod /", "Work/Prod")]
    [InlineData(@"Work\Prod", "Work/Prod")]
    [InlineData("//a//b", "a/b")]
    public void NormalizeFolder(string? input, string expected) =>
        Assert.Equal(expected, Bookmark.NormalizeFolder(input));

    [Fact]
    public void Target_hides_default_port_and_shows_custom_port()
    {
        Assert.Equal("root@srv", new Bookmark { Type = ConnectionType.Ssh, Host = "srv", Port = 22, Username = "root" }.Target);
        Assert.Equal("srv:2222", new Bookmark { Type = ConnectionType.Ssh, Host = "srv", Port = 2222 }.Target);
        Assert.Equal("123", new Bookmark { Type = ConnectionType.TeamViewer, TeamViewerId = "123" }.Target);
    }

    [Fact]
    public void Clone_is_independent()
    {
        var a = new Bookmark { Name = "a" };
        var b = a.Clone();
        b.Name = "b";
        Assert.Equal("a", a.Name);
        Assert.Equal(a.Id, b.Id);
    }

    [Theory]
    [InlineData("", true)]
    [InlineData("web", true)]
    [InlineData("WEB prod", true)]
    [InlineData("10.0.0", true)]
    [InlineData("sftp", true)]
    [InlineData("rdp", false)]
    [InlineData("web staging", false)]
    public void Filter_matches_all_terms(string query, bool expected)
    {
        var b = new Bookmark { Name = "web-01", Folder = "Work/Prod", Host = "10.0.0.5", Type = ConnectionType.Sftp };
        Assert.Equal(expected, BookmarkFilter.Matches(b, query));
    }
}
