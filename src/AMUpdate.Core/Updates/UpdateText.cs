using AMUpdate.Core.Programs;

namespace AMUpdate.Core.Updates;

/// <summary>The words shown while updating a program. Kept together so the wording rules can check them.</summary>
public static class UpdateText
{
    public const string Preparing = "Looking up the update.";

    public const string Yes = "Update";

    public const string No = "Not now";

    public const string ReadTerms = "Read the maker's terms";

    public const string GoneHeading = "That update isn't available any more";

    public const string Gone = "AM Update couldn't find the update just now. Click Check again to refresh the list. Nothing on this PC was changed.";

    public const string GoneShort = "Not updated, because the update couldn't be found just now. Click Check again to refresh the list.";

    public const string Waiting = "Waiting its turn.";

    /// <summary>Shown when an installer has been running for a while. It may be waiting behind another window.</summary>
    public const string Slow =
        "This one is taking longer than most. Look on the taskbar for a window or a flashing shield that's waiting for you. If there isn't one, it may just be slow.";

    public const string Leave = "Stop waiting";

    /// <summary>Shown when an earlier installer has to finish first, such as one left open when AM Update was closed.</summary>
    public static string Behind(string name) =>
        $"An earlier installer, for {name}, has to finish first. Look on the taskbar for its window. If it's stuck, click \"{Leave}\" and this one goes ahead.";

    public const string CloseHeading = "Close while an update is running?";

    public const string Close =
        "An update hasn't finished. If you close AM Update now, a download stops, but an installer that's running carries on and you won't see whether it worked. It's better to wait.";

    public const string CloseYes = "Close anyway";

    public const string CloseNo = "Wait";

    public static string ConfirmHeading(UpdateOffer offer) => $"Update {offer.Program.Program.Name}?";

    public static string ConfirmBody(UpdateOffer offer)
    {
        var program = offer.Program.Program;
        var from = program.Version is null ? "" : $" You have {program.Version}.";
        var newest = offer.Program.LatestVersion is { } latest && latest != offer.Version
            ? $" There's also {latest}, but it comes with a different kind of installer that can't update your copy."
            : "";
        return $"AM Update will download version {offer.Version} and install it.{from}{newest}\n\n" +
               $"If {program.Name} is open, save your work and close it first. Windows may ask for your permission, because most programs are installed for everyone who uses the PC.\n\n" +
               "Installing it means you agree to its maker's terms. To go back to the old version, you'd need to uninstall the new one and install the old one yourself.";
    }

    public static string Progress(UpdateProgress progress) => progress switch
    {
        { Stage: UpdateStage.Downloading, Percent: { } percent } => $"Downloading, {percent}% done.",
        { Stage: UpdateStage.Downloading } => "Downloading.",
        { Stage: UpdateStage.Installing } => "Installing. Windows may ask for your permission.",
        { Behind: { } name } => Behind(name),
        _ => "Getting ready.",
    };

    public static string Result(UpdateOffer offer, UpdateResult result) => result.Outcome switch
    {
        UpdateOutcome.Updated => $"Updated to {offer.Version}.",
        UpdateOutcome.UpdatedNeedsRestart => $"Updated to {offer.Version}. Restart your PC to finish.",
        UpdateOutcome.AlreadyUpToDate => "It turned out to be up to date already.",
        UpdateOutcome.RestartFirst => "Not updated, because Windows needs a restart first. Restart your PC, then try again.",
        UpdateOutcome.Cancelled => "Not updated, because permission wasn't given or the installer was closed. Your copy is unchanged.",
        UpdateOutcome.InUse => "Not updated, because it's open. Close it, then try again.",
        UpdateOutcome.Busy => "Not updated, because Windows is installing something else. Wait a few minutes, then try again.",
        UpdateOutcome.NoInternet => "Not updated, because the download didn't work. Check your internet connection, then try again.",
        UpdateOutcome.NotEnoughSpace => "Not updated, because there isn't enough free space on this PC.",
        UpdateOutcome.NotAllowed => "Not updated, because settings on this PC don't allow it. That's usual on a work or school PC.",
        UpdateOutcome.NotAvailable => "Not updated. The new version doesn't have an installer that suits your copy, so get it from the maker's website.",
        UpdateOutcome.WrongFile => "Not updated. The downloaded file wasn't exactly the one AM Update expected, so AM Update didn't open it. This often fixes itself within a day.",
        UpdateOutcome.OtherCompany => "Not updated. The new version is signed by a different company from your copy, so AM Update didn't open it. Check the maker's website to see if that's expected.",
        UpdateOutcome.LeftRunning => "AM Update stopped waiting for its installer, so it may not have finished. If the installer has a window open, finish it or close it, then click Check again.",
        UpdateOutcome.WayCleared => "Not updated yet. An earlier installer was in the way, and AM Update has stopped waiting for it. Try again.",
        UpdateOutcome.Blocked => "Not updated, because an earlier installer still hasn't finished. Restart your PC, then try again. Your copy is unchanged.",
        UpdateOutcome.Failed => "Not updated. The installer didn't finish. The details are in the log.",
        _ => throw new ArgumentOutOfRangeException(nameof(result)),
    };
}
