using TermDeck.Core.Models;

namespace TermDeck.Core.Credentials;

/// <summary>A named login (username plus password or key) that many connections can share.</summary>
public sealed class Credential
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string Username { get; set; } = "";

    /// <summary>Windows domain, used by Remote Desktop.</summary>
    public string? Domain { get; set; }

    public AuthMethod Auth { get; set; } = AuthMethod.Password;

    /// <summary>DPAPI-protected password (or TeamViewer password).</summary>
    public string? ProtectedPassword { get; set; }

    /// <summary>Key from the key manager, when <see cref="Auth"/> is Key.</summary>
    public Guid? KeyId { get; set; }

    public string Notes { get; set; } = "";

    public bool HasPassword => !string.IsNullOrEmpty(ProtectedPassword);

    public string Summary
    {
        get
        {
            var user = string.IsNullOrWhiteSpace(Domain) ? Username : $"{Domain}\\{Username}";
            var how = Auth == AuthMethod.Key ? "key" : HasPassword ? "password" : "asks for password";
            return string.IsNullOrWhiteSpace(user) ? how : $"{user} · {how}";
        }
    }

    public Credential Clone() => (Credential)MemberwiseClone();
}
