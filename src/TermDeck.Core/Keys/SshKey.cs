using System.Text.Json.Serialization;

namespace TermDeck.Core.Keys;

/// <summary>A private key kept in TermDeck's key manager. The private part is DPAPI-encrypted.</summary>
public sealed class SshKey
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";

    /// <summary>SSH key type, e.g. "ssh-ed25519", "ssh-rsa", "ecdsa-sha2-nistp256".</summary>
    public string KeyType { get; set; } = "";

    /// <summary>Key size in bits, for display.</summary>
    public int Bits { get; set; }

    /// <summary>Public key in OpenSSH authorized_keys format ("type base64 comment").</summary>
    public string PublicKey { get; set; } = "";

    /// <summary>SHA256 fingerprint, unpadded base64 (as shown by ssh-keygen -l).</summary>
    public string Fingerprint { get; set; } = "";

    public string Comment { get; set; } = "";

    /// <summary>Private key file text (OpenSSH / PEM / PuTTY), DPAPI-protected.</summary>
    public string ProtectedPrivateKey { get; set; } = "";

    /// <summary>Passphrase for an imported encrypted key, DPAPI-protected. Null if the key isn't encrypted.</summary>
    public string? ProtectedPassphrase { get; set; }

    public string Origin { get; set; } = "";
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;

    [JsonIgnore]
    public string DisplayType => KeyType switch
    {
        "ssh-ed25519" => "Ed25519",
        "ssh-rsa" => $"RSA {Bits}",
        "ecdsa-sha2-nistp256" => "ECDSA P-256",
        "ecdsa-sha2-nistp384" => "ECDSA P-384",
        "ecdsa-sha2-nistp521" => "ECDSA P-521",
        _ => KeyType,
    };
}
