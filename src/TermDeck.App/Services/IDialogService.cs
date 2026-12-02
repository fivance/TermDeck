using TermDeck.Core.Models;
using TermDeck.Core.Ssh;

namespace TermDeck.App.Services;

public interface IDialogService
{
    /// <summary>Shows the bookmark editor. Returns the edited copy, or null if cancelled.</summary>
    Bookmark? EditBookmark(Bookmark draft, IEnumerable<string> knownFolders, bool isNew);

    /// <summary>Asks for a line of text. <paramref name="validate"/> returns an error or null. Null result = cancelled.</summary>
    string? Prompt(string title, string message, string initialText, Func<string, string?>? validate = null);

    /// <summary>Asks for a password. Null = cancelled.</summary>
    (string Password, bool Save)? PromptPassword(string title, string message, bool offerSave);

    /// <summary>Asks for a new password/passphrase twice, with a strength meter. Null = cancelled.</summary>
    string? PromptNewPassword(string title, string message, string okText);

    void ShowCredentialManager();

    void ShowSettings();

    /// <summary>Answers a server prompt (keyboard-interactive). Echoed prompts use a normal text box.</summary>
    string? PromptSecret(string title, string message, bool echo);

    /// <summary>Asks whether to trust a new or changed server host key.</summary>
    bool ConfirmHostKey(HostKeyCheck check);

    void ShowKeyManager();

    /// <summary>A file being copied already exists at the target.</summary>
    TermDeck.Core.Files.ConflictChoice AskConflict(TermDeck.Core.Files.TransferConflict conflict);

    string? OpenFile(string title, string filter);

    string? SaveFile(string title, string filter, string fileName);

    bool Confirm(string message, string title);

    void ShowError(string message, string title);

    void ShowInfo(string message, string title);
}
