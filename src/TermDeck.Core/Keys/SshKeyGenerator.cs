using System.Security.Cryptography;
using Org.BouncyCastle.Crypto.Generators;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Security;

namespace TermDeck.Core.Keys;

public enum KeyAlgorithm
{
    Ed25519,
    Rsa4096,
    EcdsaP256,
}

public sealed record GeneratedKey(string PrivateKeyText, byte[] PublicBlob, string KeyType, int Bits);

/// <summary>Generates new SSH key pairs in formats SSH.NET and OpenSSH both read.</summary>
public static class SshKeyGenerator
{
    public static GeneratedKey Generate(KeyAlgorithm algorithm, string comment) => algorithm switch
    {
        KeyAlgorithm.Ed25519 => GenerateEd25519(comment),
        KeyAlgorithm.Rsa4096 => GenerateRsa(4096),
        KeyAlgorithm.EcdsaP256 => GenerateEcdsaP256(),
        _ => throw new ArgumentOutOfRangeException(nameof(algorithm)),
    };

    private static GeneratedKey GenerateRsa(int bits)
    {
        using var rsa = RSA.Create(bits);
        var p = rsa.ExportParameters(includePrivateParameters: false);
        var blob = new SshKeyFormat.Writer()
            .String("ssh-rsa")
            .MPInt(p.Exponent)
            .MPInt(p.Modulus)
            .ToArray();
        return new GeneratedKey(rsa.ExportRSAPrivateKeyPem() + "\n", blob, "ssh-rsa", bits);
    }

    private static GeneratedKey GenerateEcdsaP256()
    {
        using var ec = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var p = ec.ExportParameters(includePrivateParameters: false);
        var q = new byte[1 + p.Q.X!.Length + p.Q.Y!.Length];
        q[0] = 0x04;
        p.Q.X.CopyTo(q, 1);
        p.Q.Y.CopyTo(q, 1 + p.Q.X.Length);
        var blob = new SshKeyFormat.Writer()
            .String("ecdsa-sha2-nistp256")
            .String("nistp256")
            .String(q)
            .ToArray();
        return new GeneratedKey(ec.ExportECPrivateKeyPem() + "\n", blob, "ecdsa-sha2-nistp256", 256);
    }

    /// <summary>Ed25519 in the unencrypted "openssh-key-v1" format (what ssh-keygen writes).</summary>
    private static GeneratedKey GenerateEd25519(string comment)
    {
        var gen = new Ed25519KeyPairGenerator();
        gen.Init(new Ed25519KeyGenerationParameters(new SecureRandom()));
        var pair = gen.GenerateKeyPair();
        var seed = ((Ed25519PrivateKeyParameters)pair.Private).GetEncoded();
        var pub = ((Ed25519PublicKeyParameters)pair.Public).GetEncoded();

        var blob = new SshKeyFormat.Writer().String("ssh-ed25519").String(pub).ToArray();

        var check = (uint)RandomNumberGenerator.GetInt32(int.MaxValue);
        var priv = new SshKeyFormat.Writer()
            .UInt32(check).UInt32(check)
            .String("ssh-ed25519")
            .String(pub)
            .String(seed.Concat(pub).ToArray())
            .String(comment ?? "");
        for (byte pad = 1; priv.Length % 8 != 0; pad++) priv.Raw(new[] { pad });

        var file = new SshKeyFormat.Writer()
            .Raw("openssh-key-v1\0"u8)
            .String("none")
            .String("none")
            .String(ReadOnlySpan<byte>.Empty)
            .UInt32(1)
            .String(blob)
            .String(priv.ToArray())
            .ToArray();

        var b64 = Convert.ToBase64String(file);
        var lines = Enumerable.Range(0, (b64.Length + 69) / 70).Select(i => b64.Substring(i * 70, Math.Min(70, b64.Length - i * 70)));
        var text = "-----BEGIN OPENSSH PRIVATE KEY-----\n" + string.Join("\n", lines) + "\n-----END OPENSSH PRIVATE KEY-----\n";
        return new GeneratedKey(text, blob, "ssh-ed25519", 256);
    }
}
