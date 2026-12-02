namespace TermDeck.Core.Models;

public static class BookmarkFilter
{
    /// <summary>
    /// Every whitespace-separated term must appear in the name, host, user, folder, type or notes.
    /// </summary>
    public static bool Matches(Bookmark b, string? query)
    {
        if (string.IsNullOrWhiteSpace(query)) return true;
        var haystack = string.Join('\n',
            b.Name, b.Host, b.Username, b.Folder, b.TeamViewerId ?? "", b.Notes,
            ConnectionDefaults.DisplayName(b.Type), b.Type.ToString());
        return query.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .All(term => haystack.Contains(term, StringComparison.OrdinalIgnoreCase));
    }
}
