using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using System.Security.Principal;
using AMUpdate.Core.DriverInstalls;
using AMUpdate.Core.Logging;

namespace AMUpdate.Windows.Drivers;

/// <summary>
/// Starts a second copy of AM Update with administrator permission just for the installing. Windows asks the person
/// first. The window itself never has that permission.
/// </summary>
public sealed class DriverHelper(string program, IAppLog log) : IDriverUpdater
{
    // Windows' code for the person choosing No when asked for permission.
    private const int SaidNo = 1223;

    private static readonly TimeSpan TimeToConnect = TimeSpan.FromSeconds(60);

    public async Task<DriverRun> InstallAsync(IReadOnlyList<DriverRequest> wanted, IDriverTalk talk, CancellationToken stop = default)
    {
        talk.Report(new DriverProgress(null, DriverStage.Permission));
        var name = Guid.NewGuid().ToString("N");
        await using var pipe = new NamedPipeServerStream(FullName(name), PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        Process? helper;
        try
        {
            helper = await Task.Run(() => Process.Start(new ProcessStartInfo(program, [HelperArgument, name]) { UseShellExecute = true, Verb = "runas" }), CancellationToken.None).ConfigureAwait(false);
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == SaidNo)
        {
            log.Info("The person said no when Windows asked for permission.");
            return DriverRun.All(wanted, DriverOutcome.PermissionRefused);
        }
        catch (Win32Exception ex)
        {
            log.Error("The part that installs drivers couldn't start.", ex);
            return DriverRun.All(wanted, DriverOutcome.PermissionRefused);
        }

        using (helper)
        using (var giveUp = new CancellationTokenSource(TimeToConnect))
        {
            try
            {
                await pipe.WaitForConnectionAsync(giveUp.Token).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is OperationCanceledException or IOException)
            {
                log.Error("The part that installs drivers started but didn't get in touch.", ex);
                return DriverRun.All(wanted, DriverOutcome.LostTouch);
            }

            return await WindowEnd.RunAsync(pipe, wanted, talk, log, stop).ConfigureAwait(false);
        }
    }

    /// <summary>The command-line argument that makes a copy of AM Update do the installing instead of opening a window.</summary>
    public const string HelperArgument = AMUpdate.Core.Configuration.AppOptions.InstallDriversFlag;

    /// <summary>What the second copy does: connects back to the window, installs what it's asked to and ends.</summary>
    public static async Task RunAsync(string name)
    {
        // The window can see who this is, but can't act with its permission.
        await using var pipe = new NamedPipeClientStream(".", FullName(name), PipeDirection.InOut, PipeOptions.Asynchronous, TokenImpersonationLevel.Identification);
        using var giveUp = new CancellationTokenSource(TimeToConnect);
        await pipe.ConnectAsync(giveUp.Token).ConfigureAwait(false);
        await HelperEnd.RunAsync(pipe, (end, wanted, stop) =>
            Task.Run(() => new DriverInstallRunner(new WindowsDriverSource(end), new WindowsDeviceList(end), new RestorePointMaker(new WindowsRestorePoints(), end), end).RunAsync(wanted, end, stop), CancellationToken.None))
            .ConfigureAwait(false);
    }

    private static string FullName(string name) => "AMSoftware.Update." + name;
}
