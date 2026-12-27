namespace AMUpdate.Services;

/// <summary>A link shown inside a question, such as the maker's terms. Opening it doesn't answer the question.</summary>
public sealed record DialogLink(string Text, Action Open);

/// <summary>Shows windows and messages. Behind an interface so view models can be tested without a screen.</summary>
public interface IDialogService
{
    void ShowMessage(string title, string message);

    /// <summary>A yes/no question. "No" is the default button, so pressing Enter is the safe choice.</summary>
    bool Confirm(string heading, string body, string yesText, string noText, DialogLink? link = null);

    /// <summary>The licence window: enter a key, check it, remove this PC.</summary>
    void ShowLicence();
}
