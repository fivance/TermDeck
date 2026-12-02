using System.Text;
using TermDeck.Core.Keys;
using TermDeck.Core.Ssh;
using Xunit;

namespace TermDeck.Core.Tests;

/// <summary>
/// Runs against a real SSH server when TERMDECK_SSH_HOST etc. are set; otherwise does nothing.
/// </summary>
public class SshIntegrationTests
{
    private static string? Env(string name) => Environment.GetEnvironmentVariable(name);

    private static bool Configured => Env("TERMDECK_SSH_HOST") is not null;

    private static (SshTerminalSession Session, StringBuilder Output, TaskCompletionSource<string?> Closed, List<HostKeyCheck> Checks) NewSession(string khPath)
    {
        var session = new SshTerminalSession(new KnownHostsStore(khPath));
        var output = new StringBuilder();
        var closed = new TaskCompletionSource<string?>();
        var checks = new List<HostKeyCheck>();
        session.Output += s => { lock (output) output.Append(s); };
        session.Closed += e => closed.TrySetResult(e);
        session.ConfirmHostKey = c => { checks.Add(c); return true; };
        return (session, output, closed, checks);
    }

    private static async Task WaitFor(StringBuilder output, string text)
    {
        for (var i = 0; i < 100; i++)
        {
            lock (output) if (output.ToString().Contains(text)) return;
            await Task.Delay(100);
        }
        lock (output) Assert.Fail($"Timed out waiting for '{text}'. Output so far:\n{output}");
    }

    [Fact]
    public async Task Password_login_runs_commands_and_closes_on_exit()
    {
        if (!Configured) return;
        var kh = Path.GetTempFileName();
        var (session, output, closed, checks) = NewSession(kh);
        using (session)
        {
            await session.ConnectAsync(Env("TERMDECK_SSH_HOST")!, int.Parse(Env("TERMDECK_SSH_PORT")!),
                new SshCredentials { Username = Env("TERMDECK_SSH_USER")!, Password = Env("TERMDECK_SSH_PASSWORD") }, 100, 30);

            Assert.Single(checks);
            Assert.Equal(HostKeyStatus.Unknown, checks[0].Status);

            session.Write("echo term=$TERM sum=$((40+2)) ünï\r");
            await WaitFor(output, "term=xterm-256color sum=42 ünï");

            session.Resize(132, 40);
            session.Write("stty size\r");
            await WaitFor(output, "40 132");

            session.Write("exit\r");
            var result = await closed.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Null(result);
        }

        // Second connection: the host key is now known, so no prompt.
        var second = NewSession(kh);
        using (second.Session)
        {
            await second.Session.ConnectAsync(Env("TERMDECK_SSH_HOST")!, int.Parse(Env("TERMDECK_SSH_PORT")!),
                new SshCredentials { Username = Env("TERMDECK_SSH_USER")!, Password = Env("TERMDECK_SSH_PASSWORD") }, 80, 24);
            Assert.Empty(second.Checks);
        }
        File.Delete(kh);
    }

    [Fact]
    public async Task Wrong_password_fails()
    {
        if (!Configured) return;
        var (session, _, _, _) = NewSession(Path.GetTempFileName());
        using (session)
        {
            await Assert.ThrowsAnyAsync<Exception>(() => session.ConnectAsync(Env("TERMDECK_SSH_HOST")!,
                int.Parse(Env("TERMDECK_SSH_PORT")!),
                new SshCredentials { Username = Env("TERMDECK_SSH_USER")!, Password = "wrong" }, 80, 24));
        }
    }

    [Theory]
    [InlineData(KeyAlgorithm.Ed25519)]
    [InlineData(KeyAlgorithm.Rsa4096)]
    [InlineData(KeyAlgorithm.EcdsaP256)]
    public async Task Generated_key_logs_in(KeyAlgorithm algorithm)
    {
        if (!Configured || Env("TERMDECK_SSH_AUTHKEYS") is not { } authKeys) return;
        var key = SshKeyGenerator.Generate(algorithm, "termdeck-test");
        lock (typeof(SshIntegrationTests))
            File.AppendAllText(authKeys, SshKeyFormat.PublicKeyLine(key.PublicBlob, "termdeck-test") + "\n");

        var (session, output, _, _) = NewSession(Path.GetTempFileName());
        using (session)
        {
            await session.ConnectAsync(Env("TERMDECK_SSH_HOST")!, int.Parse(Env("TERMDECK_SSH_PORT")!),
                new SshCredentials { Username = Env("TERMDECK_SSH_USER")!, PrivateKeyText = key.PrivateKeyText }, 80, 24);
            session.Write("echo key-ok-$((1+1))\r");
            await WaitFor(output, "key-ok-2");
        }
    }
}
