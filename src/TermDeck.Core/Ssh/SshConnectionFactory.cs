using Renci.SshNet;
using TermDeck.Core.Keys;

namespace TermDeck.Core.Ssh;

/// <summary>Shared setup for SSH and SFTP clients: authentication methods and host key checking.</summary>
public static class SshConnectionFactory
{
    public static ConnectionInfo CreateConnectionInfo(string host, int port, SshCredentials c,
        Func<string, bool, string?>? keyboardInteractivePrompt)
    {
        var info = new ConnectionInfo(host, port, c.Username, BuildAuthMethods(c, keyboardInteractivePrompt))
        {
            Timeout = TimeSpan.FromSeconds(15),
        };
        return info;
    }

    /// <summary>Verifies the server key against known hosts, asking <paramref name="confirm"/> when it's new or changed.</summary>
    public static void AttachHostKeyCheck(BaseClient client, KnownHostsStore knownHosts, string host, int port,
        Func<HostKeyCheck, bool>? confirm)
    {
        client.HostKeyReceived += (_, e) =>
        {
            var (status, existing) = knownHosts.Check(host, port, e.HostKeyName, e.FingerPrintSHA256);
            if (status == HostKeyStatus.Trusted)
            {
                e.CanTrust = true;
                return;
            }
            var check = new HostKeyCheck(host, port, e.HostKeyName, e.FingerPrintSHA256, status, existing?.Fingerprint);
            e.CanTrust = confirm?.Invoke(check) == true;
            if (e.CanTrust) knownHosts.Trust(host, port, e.HostKeyName, e.FingerPrintSHA256);
        };
    }

    private static AuthenticationMethod[] BuildAuthMethods(SshCredentials c, Func<string, bool, string?>? prompt)
    {
        if (!string.IsNullOrEmpty(c.PrivateKeyText))
        {
            var key = SshKeyLoader.Open(c.PrivateKeyText, c.Passphrase);
            return new AuthenticationMethod[] { new PrivateKeyAuthenticationMethod(c.Username, key) };
        }

        var password = c.Password ?? "";
        var passwordUsed = false;
        var interactive = new KeyboardInteractiveAuthenticationMethod(c.Username);
        interactive.AuthenticationPrompt += (_, e) =>
        {
            foreach (var p in e.Prompts)
            {
                var looksLikePassword = !p.IsEchoed && p.Request.Contains("assword", StringComparison.OrdinalIgnoreCase);
                if (looksLikePassword && !passwordUsed)
                {
                    p.Response = password;
                    passwordUsed = true;
                }
                else
                {
                    p.Response = prompt?.Invoke(p.Request.Trim(), p.IsEchoed) ?? "";
                }
            }
        };
        return new AuthenticationMethod[] { new PasswordAuthenticationMethod(c.Username, password), interactive };
    }
}
