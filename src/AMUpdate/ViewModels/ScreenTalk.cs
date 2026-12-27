using AMUpdate.Core.DriverInstalls;
using AMUpdate.Services;

namespace AMUpdate.ViewModels;

/// <summary>Shows how an install is going and asks its questions, on the window's own thread.</summary>
internal sealed class ScreenTalk(DriverViewModel driver, IDialogService dialogs) : IDriverTalk
{
    private readonly SynchronizationContext? _screen = SynchronizationContext.Current;

    public void Report(DriverProgress progress) => OnScreen(() => driver.Show(progress.Stage));

    public Task<bool> AskAsync(DriverQuestion question, string? detail = null)
    {
        var answer = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        OnScreen(() =>
        {
            try
            {
                answer.SetResult(question switch
                {
                    DriverQuestion.SwitchOnProtection => dialogs.Confirm(
                        DriverInstallText.SwitchOnHeading, DriverInstallText.SwitchOnBody, DriverInstallText.SwitchOnYes, DriverInstallText.SwitchOnNo),
                    DriverQuestion.Terms => dialogs.Confirm(DriverInstallText.TermsHeading, detail ?? "", DriverInstallText.TermsYes, DriverInstallText.TermsNo),
                    _ => false,
                });
            }
            catch (Exception ex)
            {
                answer.SetException(ex);
            }
        });
        return answer.Task;
    }

    private void OnScreen(Action action)
    {
        if (_screen is null)
        {
            action();
        }
        else
        {
            _screen.Post(_ => action(), null);
        }
    }
}
