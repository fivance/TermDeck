using System.Text.Json.Serialization;

namespace TermDeck.Core.Models;

/// <summary>A saved connection. Secrets are stored only in protected (encrypted) form.</summary>
public sealed class Bookmark
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";

    /// <summary>Folder path, nested with '/', e.g. "Work/Production". Empty = root.</summary>
    public string Folder { get; set; } = "";

    public ConnectionType Type { get; set; } = ConnectionType.Ssh;
    public string Host { get; set; } = "";
    public int Port { get; set; } = 22;
    public string Username { get; set; } = "";
    public AuthMethod Auth { get; set; } = AuthMethod.Password;

    /// <summary>Password encrypted with the current Windows user's key (DPAPI), base64.</summary>
    public string? ProtectedPassword { get; set; }

    /// <summary>Reference to a key in the key manager (step 2).</summary>
    public Guid? KeyId { get; set; }

    /// <summary>RDP only: Windows domain.</summary>
    public string? Domain { get; set; }

    /// <summary>TeamViewer only: partner ID.</summary>
    public string? TeamViewerId { get; set; }

    /// <summary>Saved credential to log in with (overrides username / password / key above).</summary>
    public Guid? CredentialId { get; set; }

    /// <summary>Tab colour as #RRGGBB, or null for the default.</summary>
    public string? TabColor { get; set; }

    /// <summary>Tab border colour as #RRGGBB, or null for none.</summary>
    public string? TabBorderColor { get; set; }

    public string Notes { get; set; } = "";
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DateTime? LastUsedUtc { get; set; }

    [JsonIgnore]
    public bool HasPassword => !string.IsNullOrEmpty(ProtectedPassword);

    [JsonIgnore]
    public string Target => Type switch
    {
        ConnectionType.TeamViewer => string.IsNullOrWhiteSpace(TeamViewerId) ? "(no ID)" : TeamViewerId!,
        _ => FormatHostTarget(),
    };

    private string FormatHostTarget()
    {
        var user = string.IsNullOrWhiteSpace(Username) ? "" : Username + "@";
        var port = Port > 0 && Port != ConnectionDefaults.DefaultPort(Type) ? ":" + Port : "";
        return user + Host + port;
    }

    public Bookmark Clone() => (Bookmark)MemberwiseClone();

    public static string NormalizeFolder(string? folder)
    {
        if (string.IsNullOrWhiteSpace(folder)) return "";
        var parts = folder.Replace('\\', '/')
            .Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return string.Join('/', parts);
    }
}
