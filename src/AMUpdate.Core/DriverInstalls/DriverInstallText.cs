using System.Globalization;
using AMUpdate.Core.Drivers;
using AMUpdate.Core.Licensing;

namespace AMUpdate.Core.DriverInstalls;

/// <summary>The words shown while installing a driver. Kept together so the wording rules can check them.</summary>
public static class DriverInstallText
{
    public const string Install = "Install";

    public const string Yes = "Install";

    public const string No = "Not now";

    public const string ProHeading = "Install these from here with Pro";

    public const string ProOffer =
        "AM Update Pro makes a restore point, then downloads and installs the drivers you choose from Windows Update. It's a one-off payment of " + LicenceText.Price + ", with no subscription.";

    public const string ProButton = "Get Pro or enter a licence key";

    public static string ConfirmHeading(CheckedDriver driver) => $"Install a driver for {driver.Device.Name}?";

    public static string ConfirmBody(CheckedDriver driver)
    {
        var offer = driver.Offer;
        var size = offer?.Size is > 0 and var bytes ? $" The download is up to {Size(bytes)}." : "";
        var now = driver.Device.HasNoDriver || driver.Device.DriverVersion is not { } version ? "" : $" You have {version}.";
        return $"AM Update will install version {offer?.Version ?? "unknown"} from Windows Update.{now}{size}\n\n" +
               "First it makes a restore point, so there's a way back. If Windows can't make one, nothing is installed. Windows will ask for your permission.\n\n" +
               "Save your work before you start. The screen may flicker, and sound, Wi-Fi or Bluetooth may stop for a moment. Keep a laptop plugged in. Your PC won't restart until you say so.";
    }

    public static string Progress(DriverStage stage) => stage switch
    {
        DriverStage.Permission => "Waiting for your permission. Look for a question from Windows.",
        DriverStage.Checking => "Asking Windows Update for the driver.",
        DriverStage.RestorePoint => "Making a restore point. This can take a few minutes.",
        DriverStage.Downloading => "Downloading. Windows doesn't say how far it's got.",
        DriverStage.Installing => "Installing. Please leave the PC on until this finishes.",
        _ => throw new ArgumentOutOfRangeException(nameof(stage)),
    };

    public const string Stopping = "Stopping. Nothing will be installed.";

    public static string Result(DriverOutcome outcome, string? version = null) => outcome switch
    {
        DriverOutcome.Installed => $"Installed{(version is null ? "" : " " + version)}.",
        DriverOutcome.InstalledNeedsRestart => $"Installed{(version is null ? "" : " " + version)}. Restart your PC to finish.",
        DriverOutcome.InstalledWithProblem => "Installed, but Windows now says this device isn't working properly. Restart your PC first. If that doesn't help, use one of the ways back at the bottom of this page.",
        DriverOutcome.Gone => "Not installed. Windows Update doesn't have anything newer for this device any more. Click Check again to refresh the list.",
        DriverOutcome.LeftAlone => "Not installed. This is one AM Update leaves alone on purpose.",
        DriverOutcome.ProtectionOff => "Not installed, because System Protection is off, so there'd be no way back.",
        DriverOutcome.ProtectionBlocked => "Not installed, because System Restore isn't available on this PC, so there'd be no way back. That's usual on a work or school PC. You can still get the driver from Windows' own optional updates.",
        DriverOutcome.RestorePointFailed => "Not installed, because Windows couldn't make a restore point. Check there's some free space on the C: drive, then try again. The details are in the log.",
        DriverOutcome.RestartFirst => "Not installed, because Windows needs a restart first. Restart your PC, then try again.",
        DriverOutcome.TermsRefused => "Not installed, because you didn't agree to its terms.",
        DriverOutcome.DownloadFailed => "Not installed, because the download didn't work. Check your internet connection, then try again.",
        DriverOutcome.Failed => "Windows couldn't install it. Restart your PC, then click Check again to see which driver it has. The details are in the log.",
        DriverOutcome.NotStarted => "Not installed.",
        DriverOutcome.PermissionRefused => "Not installed, because permission wasn't given.",
        DriverOutcome.LostTouch => "AM Update didn't hear how this went. Restart your PC, then click Check again to see which driver it has.",
        _ => throw new ArgumentOutOfRangeException(nameof(outcome)),
    };

    public const string SwitchOnHeading = "Switch on System Protection?";

    public const string SwitchOnBody =
        "Windows can only make a restore point if System Protection is on, and it's off for the drive Windows is on. AM Update won't change a driver without one.\n\n" +
        "Switching it on lets Windows keep restore points on that drive, using a small share of its space. It doesn't change your files, and it stays on afterwards. " +
        "To switch it off again, search the Start menu for Create a restore point, choose the drive and click Configure.";

    public const string SwitchOnYes = "Switch it on";

    public const string SwitchOnNo = "Leave it off";

    public const string TermsHeading = "Do you agree to this driver's terms?";

    public const string TermsYes = "I agree";

    public const string TermsNo = "I don't agree";

    public const string RestartHeading = "Restart your PC to finish";

    public const string RestartBody = "A driver you installed starts working fully after a restart. Save your work first. AM Update won't restart the PC by itself.";

    public const string RestartButton = "Restart now";

    public const string RestartAskHeading = "Restart your PC now?";

    public const string RestartAskBody = "Everything that's open will close, so save your work first.";

    public const string RestartYes = "Restart";

    public const string RestartNo = "Later";

    public const string UndoHeading = "If something isn't right afterwards";

    public const string UndoDriver =
        "To put back one device's old driver, open Device Manager and double-click the device. On its Driver tab, click Roll Back Driver. If that button is grey, Windows hasn't kept the old driver, so use a restore point.";

    public const string UndoRestore =
        "To put Windows back to how it was, open System Restore and choose the restore point. Your documents and photos stay as they are, but programs and drivers installed since then are removed.";

    public const string UndoStuck =
        "If the PC won't start properly, switch it off and on again a few times until Windows shows its repair screen. System Restore is there under Troubleshoot > Advanced options.";

    public const string OpenDeviceManager = "Open Device Manager";

    public const string OpenSystemRestore = "Open System Restore";

    public static string LastPoint(RestorePoint point) =>
        $"The restore point to choose is \"{point.Description}\", made on {point.Created.ToLocalTime().ToString("d MMMM yyyy 'at' HH:mm", CultureInfo.GetCultureInfo("en-GB"))}.";

    public const string CloseHeading = "Close while a driver is being installed?";

    public const string Close =
        "If you close AM Update now, the driver being installed will still finish, but you won't see whether it worked. It's better to wait.";

    private static string Size(long bytes) => bytes >= 1_000_000_000
        ? $"{(bytes / 1_000_000_000.0).ToString("0.#", CultureInfo.InvariantCulture)} GB"
        : $"{Math.Max(1, bytes / 1_000_000)} MB";
}
