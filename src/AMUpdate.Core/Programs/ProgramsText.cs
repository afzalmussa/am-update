using AMUpdate.Core.Pro;

namespace AMUpdate.Core.Programs;

/// <summary>The words on the Programs screen. Kept together so the wording rules can check them.</summary>
public static class ProgramsText
{
    public const string Checking = "Checking your programs. The first check can take a minute or two.";

    public const string NoWinget =
        "AM Update uses winget, the app installer that comes with Windows, to look up the latest versions. It isn't working on this PC, so most programs couldn't be checked. " +
        "Open the Microsoft Store, search for App Installer, install or update it, then click Check again. If that doesn't help, move AM Update to your Downloads folder and open it from there.";

    public const string Failed = "Something went wrong while checking your programs. Nothing on this PC was changed. The details are in the log.";

    public static string Heading(ProgramStatus status) => status switch
    {
        ProgramStatus.UpdateAvailable => "Update available",
        ProgramStatus.VersionUnknown => "Version unknown",
        ProgramStatus.CouldNotCheck => "Couldn't check",
        ProgramStatus.UpdatesItself => "Updated by something else",
        ProgramStatus.UpToDate => "Up to date",
        ProgramStatus.Skipped => ProText.SkipHeading,
        ProgramStatus.Part => "Parts of other programs",
        _ => throw new ArgumentOutOfRangeException(nameof(status)),
    };

    public static string Explanation(ProgramStatus status) => status switch
    {
        ProgramStatus.UpdateAvailable => "There's a newer version of each of these. Click Update to see what will be installed. Nothing changes until you say yes.",
        ProgramStatus.VersionUnknown => "These programs don't tell Windows which version they are. Compare the latest version with the one shown inside the program, often under Help, then About.",
        ProgramStatus.CouldNotCheck => "AM Update couldn't find the latest version of these. If there's a link, it goes to the website the program gave Windows.",
        ProgramStatus.UpdatesItself => "Something else on this PC updates these, so AM Update leaves them alone.",
        ProgramStatus.UpToDate => "You have the latest version AM Update knows about.",
        ProgramStatus.Skipped => ProText.SkipExplanation,
        ProgramStatus.Part => "These aren't programs you'd open. They came with other programs or with Windows, and are normally updated along with them. AM Update couldn't look up a newer version.",
        _ => throw new ArgumentOutOfRangeException(nameof(status)),
    };

    public static string Detail(CheckedProgram item) => item.Status switch
    {
        ProgramStatus.UpdateAvailable when item.InstallVersion is null =>
            $"You have {item.Program.Version ?? "an older version"}. The latest is {item.LatestVersion}, but it comes with a different kind of installer, so get it from the maker's website.",
        ProgramStatus.UpdateAvailable or ProgramStatus.Skipped => $"You have {item.Program.Version ?? "an older version"}. The latest is {item.LatestVersion}.",
        ProgramStatus.VersionUnknown => $"The latest is {item.LatestVersion}.",
        ProgramStatus.UpdatesItself => $"Updated by {item.Updater}.",
        ProgramStatus.CouldNotCheck when item.Program.IsDriver => $"{Installed(item)} This is for one of the PC's own parts, so look on the Drivers tab.",
        _ => Installed(item),
    };

    /// <summary>
    /// The line at the top. It never says everything is up to date while some programs weren't checked.
    /// Parts of other programs aren't counted, because they aren't something a person would call a program.
    /// </summary>
    public static string Summary(CheckResult result)
    {
        var total = result.Programs.Count - result.Count(ProgramStatus.Part);
        var updates = result.Count(ProgramStatus.UpdateAvailable);
        var unsure = result.Count(ProgramStatus.CouldNotCheck) + result.Count(ProgramStatus.VersionUnknown);
        var first = updates switch
        {
            0 when unsure == 0 => $"No updates found for your {Programs(total)}.",
            0 => $"No updates found in the programs AM Update could check, out of {total}.",
            1 => $"1 of your {Programs(total)} has an update.",
            _ => $"{updates} of your {Programs(total)} have an update.",
        };
        return unsure == 0 ? first : $"{first} AM Update couldn't be sure about {unsure}.";
    }

    private static string Programs(int count) => count == 1 ? "1 program" : $"{count} programs";

    private static string Installed(CheckedProgram item) =>
        item.Program.Version is null ? "It doesn't say which version it is." : $"You have {item.Program.Version}.";
}
