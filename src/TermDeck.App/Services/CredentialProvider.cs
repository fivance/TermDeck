using System.Net.Sockets;
using Renci.SshNet.Common;
using Renci.SshNet.Messages.Transport;
using TermDeck.Core.Keys;
using TermDeck.Core.Models;
using TermDeck.Core.Ssh;

namespace TermDeck.App.Services;

/// <summary>
/// Works out how to log in for one tab: saved password, key from the key manager, or asking the user.
/// Remembers what was typed for reconnects, and forgets it after a failed login.
/// </summary>
public sealed class CredentialProvider
{
    private readonly AppServices _services;
    private readonly Action<Bookmark> _saveBookmark;
    private string? _sessionPassword;
    private string? _sessionUsername;
    private bool _ignoreSaved;

    public CredentialProvider(AppServices services, Action<Bookmark> saveBookmark)
    {
        _services = services;
        _saveBookmark = saveBookmark;
    }

    /// <summary>Credentials for <paramref name="b"/>, or null if the user cancelled a prompt.</summary>
    public SshCredentials? Resolve(Bookmark bookmark, string title)
    {
        // A saved credential supplies the login fields.
        var b = _services.Credentials.Apply(bookmark);
        var username = string.IsNullOrWhiteSpace(b.Username) ? _sessionUsername : b.Username;
        if (string.IsNullOrWhiteSpace(username))
        {
            username = _services.Dialogs.Prompt("Login", $"Username for {b.Host}:", Environment.UserName,
                v => string.IsNullOrWhiteSpace(v) ? "Enter a username." : null);
            if (username is null) return null;
            _sessionUsername = username;
        }

        if (b.Auth == AuthMethod.Key)
        {
            var key = _services.Keys.Find(b.KeyId)
                ?? throw new InvalidOperationException(
                    "This connection uses key login but no key is selected. Edit the connection (F2) and pick a key.");
            return new SshCredentials
            {
                Username = username,
                PrivateKeyText = _services.Protector.Unprotect(key.ProtectedPrivateKey),
                Passphrase = key.ProtectedPassphrase is null ? null : _services.Protector.Unprotect(key.ProtectedPassphrase),
            };
        }

        if (b.Auth == AuthMethod.Agent)
            throw new NotSupportedException("SSH agent login isn't supported yet. Use a password or a key from the key manager.");

        string password;
        if (b.HasPassword && !_ignoreSaved)
        {
            password = _services.Protector.Unprotect(b.ProtectedPassword!);
        }
        else if (_sessionPassword is not null && !_ignoreSaved)
        {
            password = _sessionPassword;
        }
        else
        {
            var result = _services.Dialogs.PromptPassword($"Password: {title}", $"Password for {username}@{b.Host}", offerSave: true);
            if (result is null) return null;
            password = result.Value.Password;
            if (result.Value.Save) SavePassword(bookmark, password);
        }
        return new SshCredentials { Username = username, Password = password };
    }

    /// <summary>Saves a typed password on the connection, or on its credential when it uses one.</summary>
    public void SavePassword(Bookmark bookmark, string password)
    {
        var protectedValue = _services.Protector.Protect(password);
        if (_services.Credentials.Find(bookmark.CredentialId) is { } credential)
        {
            var updated = credential.Clone();
            updated.ProtectedPassword = protectedValue;
            _services.Credentials.Upsert(updated);
        }
        else
        {
            bookmark.ProtectedPassword = protectedValue;
            _saveBookmark(bookmark);
        }
    }

    public void Succeeded(SshCredentials used)
    {
        if (!string.IsNullOrEmpty(used.Password)) _sessionPassword = used.Password;
        _ignoreSaved = false;
    }

    /// <summary>A friendly message for a connection error. Login failures make the next attempt ask again.</summary>
    public string Describe(Exception ex, Bookmark b)
    {
        switch (ex)
        {
            case SshAuthenticationException:
                _ignoreSaved = true;
                _sessionPassword = null;
                return "Login failed: wrong username, password or key.";
            case SshConnectionException { DisconnectReason: DisconnectReason.HostKeyNotVerifiable }:
                return "Connection cancelled: the server's host key was not trusted.";
            case SocketException se:
                return $"Could not reach {b.Host}:{b.Port} ({se.Message}).";
            case SshOperationTimeoutException:
                return $"Timed out connecting to {b.Host}:{b.Port}.";
            case PassphraseRequiredException:
                return "The key needs a passphrase. Re-import it in the key manager.";
            case SftpPermissionDeniedException:
                return "Permission denied.";
            case SftpPathNotFoundException:
                return "Not found: " + ex.Message;
            default:
                return ex.Message;
        }
    }

    public Func<HostKeyCheck, bool> HostKeyPrompt(System.Windows.Threading.Dispatcher dispatcher) =>
        check => dispatcher.Invoke(() => _services.Dialogs.ConfirmHostKey(check));

    public Func<string, bool, string?> InteractivePrompt(System.Windows.Threading.Dispatcher dispatcher, string title) =>
        (prompt, echo) => dispatcher.Invoke(() => _services.Dialogs.PromptSecret("Server prompt: " + title, prompt, echo));
}
