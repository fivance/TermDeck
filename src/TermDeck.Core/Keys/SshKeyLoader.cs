using System.Text;
using Renci.SshNet;
using Renci.SshNet.Common;
using Renci.SshNet.Security;

namespace TermDeck.Core.Keys;

public sealed class PassphraseRequiredException : Exception
{
    public PassphraseRequiredException() : base("This key is protected with a passphrase.") { }
}

public sealed record LoadedKeyInfo(string KeyType, int Bits, byte[] PublicBlob);

/// <summary>Reads private key text with SSH.NET (OpenSSH, PEM, PuTTY formats).</summary>
public static class SshKeyLoader
{
    public static PrivateKeyFile Open(string privateKeyText, string? passphrase)
    {
        var stream = new MemoryStream(Encoding.UTF8.GetBytes(privateKeyText));
        try
        {
            return string.IsNullOrEmpty(passphrase) ? new PrivateKeyFile(stream) : new PrivateKeyFile(stream, passphrase);
        }
        catch (SshPassPhraseNullOrEmptyException)
        {
            throw new PassphraseRequiredException();
        }
    }

    /// <summary>Validates a private key and extracts its public half.</summary>
    public static LoadedKeyInfo Inspect(string privateKeyText, string? passphrase)
    {
        var file = Open(privateKeyText, passphrase);
        var blob = PublicBlob(file);
        return new LoadedKeyInfo(SshKeyFormat.ReadKeyType(blob), file.Key.KeyLength, blob);
    }

    public static byte[] PublicBlob(PrivateKeyFile file)
    {
        // The first host algorithm is the plain key algorithm (others are rsa-sha2-* aliases or certificates).
        var algorithm = file.HostKeyAlgorithms.OfType<KeyHostAlgorithm>().First();
        return algorithm.Data;
    }
}
