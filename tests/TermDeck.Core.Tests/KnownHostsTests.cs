using TermDeck.Core.Ssh;
using Xunit;

namespace TermDeck.Core.Tests;

public class KnownHostsTests
{
    [Fact]
    public void Unknown_then_trusted_then_changed()
    {
        var path = Path.Combine(Path.GetTempPath(), "termdeck-kh-" + Guid.NewGuid() + ".json");
        try
        {
            var store = new KnownHostsStore(path);
            Assert.Equal(HostKeyStatus.Unknown, store.Check("srv", 22, "ssh-ed25519", "AAA").Status);

            store.Trust("srv", 22, "ssh-ed25519", "AAA");
            var reloaded = new KnownHostsStore(path);
            Assert.Equal(HostKeyStatus.Trusted, reloaded.Check("SRV", 22, "ssh-ed25519", "AAA").Status);
            Assert.Equal(HostKeyStatus.Unknown, reloaded.Check("srv", 2222, "ssh-ed25519", "AAA").Status);

            var (status, existing) = reloaded.Check("srv", 22, "ssh-ed25519", "BBB");
            Assert.Equal(HostKeyStatus.Changed, status);
            Assert.Equal("AAA", existing!.Fingerprint);

            reloaded.Trust("srv", 22, "ssh-ed25519", "BBB");
            Assert.Single(reloaded.All);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
