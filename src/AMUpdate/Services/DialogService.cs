using System.Windows;
using AMUpdate.Views;

namespace AMUpdate.Services;

public sealed class DialogService : IDialogService
{
    public void ShowMessage(string title, string message) => MessageWindow.Show(ActiveWindow(), title, message);

    public bool Confirm(string heading, string body, string yesText, string noText, DialogLink? link = null) =>
        // The main (default) button is the safe "no", so pressing Enter never starts anything.
        ChoiceWindow.Show(ActiveWindow(), new Choice(heading, body, PrimaryText: noText, SecondaryText: yesText, ExtraText: link?.Text, ExtraAction: link?.Open))
            == ChoiceResult.Secondary;

    private static Window? ActiveWindow() =>
        Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive) ?? Application.Current?.MainWindow;
}
