using System.Globalization;
using AMUpdate.Core.Licensing;

namespace AMUpdate.Core.Pro;

/// <summary>The words on the Pro screen. Kept together so the wording rules can check them.</summary>
public static class ProText
{
    private static readonly CultureInfo UkEnglish = CultureInfo.GetCultureInfo("en-GB");

    public const string FreeHeading = "What AM Update Pro adds";

    public const string FreeIntro =
        "Checking everything and updating programs one at a time stay free. Pro is for keeping a PC up to date with less clicking. It's a one-off payment of " + LicenceText.Price + ", for up to 3 PCs, with no subscription.";

    public static IReadOnlyList<string> FreeList { get; } =
    [
        "Update everything you've ticked in one go, instead of one program at a time.",
        "Install newer drivers from Windows Update, with a restore point made first.",
        "A check every week that tells you when something new is out.",
        "Skip a version you don't want, or a program you'd rather leave alone.",
        "A list of everything AM Update has installed on this PC, which you can print.",
    ];

    public const string EverythingHeading = "Update everything in one go";

    public const string EverythingIntro =
        "Updates every program that's ticked on the Programs tab, one after another, then every driver that's ticked on the Drivers tab. Programs start ticked. Drivers don't, because there's no rush to change one that works.";

    public const string Stop = "Stop after this one";

    public const string StoppingAfter = "Stopping after this one.";

    public static string EverythingButton(int programs, int drivers) => (programs, drivers) switch
    {
        (0, 0) => "Nothing is ticked",
        _ => $"Update {Both(programs, drivers)}",
    };

    public static string TickedPrograms(int count) => Ticked("Update", count, "program");

    public static string TickedDrivers(int count) => Ticked("Install", count, "driver");

    private static string Ticked(string verb, int count, string what) => count switch
    {
        0 => "Nothing is ticked",
        1 => $"{verb} the ticked {what}",
        _ => $"{verb} the {count} ticked {what}s",
    };

    public static string ConfirmHeading(int programs, int drivers) => $"Update {Both(programs, drivers)}?";

    /// <param name="programs">Each program with the version it will get.</param>
    public static string ConfirmBody(IReadOnlyList<string> programs, IReadOnlyList<string> drivers)
    {
        var parts = new List<string>();
        if (programs.Count > 0)
        {
            parts.Add($"Programs: {List(programs)}.\n\n" +
                      "Save your work and close these first. Windows may ask for your permission more than once. Updating them means you agree to each maker's terms. To read those first, use the program's own Update button.");
        }

        if (drivers.Count > 0)
        {
            parts.Add($"Drivers: {List(drivers)}.\n\n" +
                      "A restore point is made before the first driver. If Windows can't make one, no drivers are installed. The screen may flicker, and sound, Wi-Fi or Bluetooth may stop for a moment. Keep a laptop plugged in.");
        }

        parts.Add("They're installed one at a time, which can take a while. Your PC won't restart until you say so.");
        return string.Join("\n\n", parts);
    }

    public const string Yes = "Update them";

    public const string No = "Not now";

    public static string Working(int number, int total, string name) => $"Updating {number} of {total}: {name}.";

    /// <param name="worked">How many went in.</param>
    /// <param name="others">How many were tried and didn't.</param>
    /// <param name="left">How many weren't tried, because the person stopped it first.</param>
    public static string Finished(int worked, int others, int left = 0)
    {
        var result = Finished(worked, others);
        return left == 0 ? result : $"{result} You stopped it before the other {left}.";
    }

    private static string Finished(int worked, int others) => (worked, others) switch
    {
        (0, 0) => "Stopped.",
        (_, 0) => $"Finished. {Count(worked, "update")} installed.",
        (0, _) => $"Finished. {(others == 1 ? "The update" : $"The {others} updates")} didn't go in. The reason is next to it on its own tab.",
        _ => $"Finished. {Count(worked, "update")} installed, and {others} didn't go in. The reason is next to it on its own tab.",
    };

    public const string SkipButton = "Skip";

    public const string SkipHeading = "Skipped";

    public const string SkipExplanation = "You asked AM Update not to offer these. You can change that on the Pro tab.";

    public const string SkipListHeading = "Skip list";

    public const string SkipListEmpty = "Nothing is skipped. To skip something, click Skip next to it on the Programs or Drivers tab.";

    public const string SkipEvery = "Skip newer ones too";

    public const string SkipRemove = "Offer it again";

    public static string Skipping(SkippedItem item) => item.EveryVersion ? "Skipping every version." : $"Skipping {(item.Version.Length == 0 ? "this version" : item.Version)}. A newer one will be offered.";

    public const string WeeklyHeading = "Weekly check";

    public const string WeeklyIntro =
        "Once a week, Windows starts AM Update quietly. If something has a newer version that it hasn't told you about before, it shows a message. It never installs anything by itself, and it only runs while you're signed in.";

    public const string WeeklyTaskDescription = "Checks for newer programs and drivers once a week, and never installs anything. Turn it off in AM Update, on the Pro tab.";

    public const string WeeklySwitch = "Check every week";

    public const string WeeklyFailedHeading = "The weekly check couldn't be changed";

    public const string WeeklyFailed = "Windows' Task Scheduler didn't accept the change. That can happen on a work or school PC. The details are in the log.";

    public static string WeeklyStatus(WeeklyCheckStatus status) => status switch
    {
        { IsOn: false } => "It's off.",
        { NextRun: { } next } => $"It's on. The next check is on {next.ToLocalTime().ToString("dddd d MMMM 'at' HH:mm", UkEnglish)}, or the next time the PC is on after that.",
        _ => "It's on.",
    };

    public static string Found(WeeklyNews news) => news is { Programs: 0, Drivers: 0 }
        ? "Nothing newer found."
        : $"Newer versions found for {Both(news.Programs, news.Drivers)}.";

    public static string NoticeHeading(WeeklyNews news) => $"There are newer versions for {Both(news.Programs, news.Drivers)}";

    public static string NoticeBody(WeeklyNews news) =>
        $"New since AM Update last told you: {List(news.New)}.\n\nNothing has been installed. Open AM Update to choose what to update.";

    public const string NoticeOpen = "Open AM Update";

    public const string NoticeLater = "Not now";

    public const string HistoryHeading = "What AM Update has installed";

    public const string HistoryEmpty = "Nothing yet. Updates you install will be listed here, newest first.";

    public const string HistoryPrint = "Print or save";

    public const string PrintFailedHeading = "The page to print couldn't be made";

    public const string PrintFailed = "AM Update couldn't write the page. The details are in the log.";

    public static string HistoryMore(int hidden) => $"{Count(hidden, "older one")} not shown here. They're on the printed list.";

    public static string When(DateTimeOffset when) => when.ToLocalTime().ToString("d MMMM yyyy, HH:mm", UkEnglish);

    public static string Versions(HistoryEntry entry) => entry switch
    {
        { From: { } from, To: { } to } => $"{from} to {to}",
        { To: { } to } => to,
        _ => "",
    };

    internal static string Both(int programs, int drivers) => (programs, drivers) switch
    {
        (_, 0) => Count(programs, "program"),
        (0, _) => Count(drivers, "driver"),
        _ => $"{Count(programs, "program")} and {Count(drivers, "driver")}",
    };

    internal static string Count(int count, string word) => $"{count} {word}{(count == 1 ? "" : "s")}";

    private static string List(IReadOnlyList<string> names)
    {
        const int Shown = 12;
        return names.Count <= Shown ? string.Join(", ", names) : $"{string.Join(", ", names.Take(Shown))} and {names.Count - Shown} more";
    }
}
