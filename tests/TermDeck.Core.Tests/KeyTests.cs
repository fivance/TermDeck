using TermDeck.Core.Keys;
using Xunit;

namespace TermDeck.Core.Tests;

public class KeyTests
{
    [Theory]
    [InlineData(KeyAlgorithm.Ed25519, "ssh-ed25519")]
    [InlineData(KeyAlgorithm.Rsa4096, "ssh-rsa")]
    [InlineData(KeyAlgorithm.EcdsaP256, "ecdsa-sha2-nistp256")]
    public void Generated_keys_load_in_sshnet_with_matching_public_key(KeyAlgorithm algorithm, string expectedType)
    {
        var generated = SshKeyGenerator.Generate(algorithm, "test@host");

        var info = SshKeyLoader.Inspect(generated.PrivateKeyText, null);

        Assert.Equal(expectedType, generated.KeyType);
        Assert.Equal(expectedType, info.KeyType);
        Assert.Equal(generated.PublicBlob, info.PublicBlob);
    }

    [Fact]
    public void Public_key_line_and_fingerprint_format()
    {
        var g = SshKeyGenerator.Generate(KeyAlgorithm.Ed25519, "me@pc");
        var line = SshKeyFormat.PublicKeyLine(g.PublicBlob, "me@pc");

        Assert.StartsWith("ssh-ed25519 AAAAC3NzaC1lZDI1NTE5", line);
        Assert.EndsWith(" me@pc", line);
        var fp = SshKeyFormat.Fingerprint(g.PublicBlob);
        Assert.Equal(43, fp.Length);
        Assert.DoesNotContain("=", fp);
    }

    [Fact]
    public void Garbage_is_rejected()
    {
        Assert.ThrowsAny<Exception>(() => SshKeyLoader.Inspect("not a key", null));
    }

    [Fact]
    public void KeyStore_round_trip()
    {
        var path = Path.Combine(Path.GetTempPath(), "termdeck-keys-" + Guid.NewGuid() + ".json");
        try
        {
            var store = new KeyStore(path);
            var key = new SshKey { Name = "laptop", KeyType = "ssh-ed25519", ProtectedPrivateKey = "x" };
            store.Add(key);

            var reloaded = new KeyStore(path);
            Assert.Equal("laptop", reloaded.Find(key.Id)!.Name);
            reloaded.Remove(key.Id);
            Assert.Empty(new KeyStore(path).Keys);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
