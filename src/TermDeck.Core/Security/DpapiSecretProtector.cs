using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;

namespace TermDeck.Core.Security;

/// <summary>
/// Encrypts secrets with Windows DPAPI, scoped to the current Windows user.
/// Only this user on this machine can decrypt them.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class DpapiSecretProtector : ISecretProtector
{
    private static readonly byte[] Entropy = "TermDeck.secrets.v1"u8.ToArray();

    public string Protect(string plaintext)
    {
        var bytes = Encoding.UTF8.GetBytes(plaintext);
        var encrypted = ProtectedData.Protect(bytes, Entropy, DataProtectionScope.CurrentUser);
        return Convert.ToBase64String(encrypted);
    }

    public string Unprotect(string protectedValue)
    {
        var encrypted = Convert.FromBase64String(protectedValue);
        var bytes = ProtectedData.Unprotect(encrypted, Entropy, DataProtectionScope.CurrentUser);
        return Encoding.UTF8.GetString(bytes);
    }
}
