using TermDeck.Core.Credentials;
using TermDeck.Core.Storage;
using TermDeck.Core.Keys;
using TermDeck.Core.Security;
using TermDeck.Core.Ssh;

namespace TermDeck.App.Services;

/// <summary>Shared services handed to view models.</summary>
public sealed record AppServices(
    IDialogService Dialogs,
    ISecretProtector Protector,
    KeyStore Keys,
    KnownHostsStore KnownHosts,
    CredentialStore Credentials,
    AppSettings Settings);
