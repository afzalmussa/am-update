using System.Globalization;
using AMUpdate.Core.Makers;
using AMUpdate.Core.Pro;

namespace AMUpdate.Core.Drivers;

/// <summary>The words on the Drivers screen. Kept together so the wording rules can check them.</summary>
public static class DriversText
{
    public const string Checking = "Checking your drivers. Windows Update can take a few minutes to answer.";

    public const string WhatIsADriver = "A driver is the small program that lets Windows use one of the PC's parts, such as its graphics or Wi-Fi. If everything works, there's no rush to change one.";

    public const string NoWindowsUpdate =
        "Windows Update didn't answer, so AM Update couldn't look for newer drivers. Check your internet connection, open Settings > Windows Update to see if it's working there, then click Check again.";

    public const string Failed = "Something went wrong while checking your drivers. Nothing on this PC was changed. The details are in the log.";

    public const string FreeFromWindows =
        "Windows offers many of these drivers free of charge. They're under Settings > Windows Update > Advanced options > Optional updates.";

    public const string OpenOptionalUpdates = "Open optional updates";

    public static string Heading(DriverStatus status) => status switch
    {
        DriverStatus.UpdateAvailable => "Newer driver available",
        DriverStatus.MakerHasNewer => "Newer on the maker's website",
        DriverStatus.NeedsAttention => "Not working properly",
        DriverStatus.NothingNewer => "Nothing newer found",
        DriverStatus.Skipped => ProText.SkipHeading,
        DriverStatus.LeftAlone => "Left alone on purpose",
        DriverStatus.FromWindows => "Comes with Windows",
        _ => throw new ArgumentOutOfRangeException(nameof(status)),
    };

    public static string Explanation(DriverStatus status) => status switch
    {
        DriverStatus.UpdateAvailable => "Windows Update has a newer driver for each of these.",
        DriverStatus.MakerHasNewer => "Windows Update has nothing newer for these, but the maker of the PC or the graphics card does. The links above go to the right websites. If everything works, there's no need to change them.",
        DriverStatus.NeedsAttention => "Windows says there's something wrong with these, and Windows Update doesn't have a newer driver. The PC maker's website is the next place to look.",
        DriverStatus.NothingNewer => "Windows Update has no newer driver for these, and neither does the PC maker's list if AM Update could read one.",
        DriverStatus.Skipped => ProText.SkipExplanation,
        DriverStatus.LeftAlone => "These are the PC's own start-up software and the parts that run its drives. If an update to one of these goes wrong, the PC may not start, so AM Update never changes them. If you need to, use the PC maker's own instructions.",
        DriverStatus.FromWindows => "These use drivers that are part of Windows, which Windows Update looks after.",
        _ => throw new ArgumentOutOfRangeException(nameof(status)),
    };

    public static string Name(CheckedDriver item) => item.Count > 1 ? $"{item.Device.Name} ({item.Count} of these)" : item.Device.Name;

    public static string Detail(CheckedDriver item)
    {
        var device = item.Device;
        var numbered = DriverRules.NvidiaVersion(device) is { } nvidia ? $" ({nvidia})" : "";
        var now = device.HasNoDriver || device.DriverVersion is null
            ? "It doesn't have a driver."
            : $"You have {device.DriverVersion}{numbered}{Dated(device.DriverDate)}.";
        var problem = device.Problem is 0 or 28 ? "" : $" Windows reports a problem with it (code {device.Problem}).";
        var offer = item.Offer is { } offered ? $" Windows Update has {offered.Version ?? "a newer one"}{Dated(offered.Date)}." : "";
        var maker = item.FromMaker is { } own ? $" {own.Maker} has {own.Version}{Dated(own.Date)}." : "";
        return now + problem + offer + maker;
    }

    /// <summary>The line at the top. It says who was asked, because a maker can have a newer driver than Windows Update.</summary>
    public static string Summary(DriverCheckResult result)
    {
        var attention = result.Count(DriverStatus.NeedsAttention);
        var second = attention switch
        {
            0 => "",
            1 => " Windows says 1 device isn't working properly.",
            _ => $" Windows says {attention} devices aren't working properly.",
        };
        if (!result.WindowsUpdateAnswered)
        {
            return second.TrimStart();
        }

        return result.Count(DriverStatus.UpdateAvailable) switch
        {
            0 => "Windows Update has no newer drivers for this PC.",
            1 => "Windows Update has a newer driver for 1 device.",
            var count => $"Windows Update has newer drivers for {count} devices.",
        } + second;
    }

    public const string MakerHeading = "From the maker";

    /// <summary>What was asked about this PC, and where else to look. Empty if nothing is known about the PC.</summary>
    public static string Maker(DriverCheckResult result)
    {
        if (result.Pc?.Name is not { } name)
        {
            return "";
        }

        var maker = MakerSupport.ForPc(result.Pc);
        var app = maker?.App is { } own ? $" {Capital(own)} is its own app for this." : "";
        return result.Maker switch
        {
            MakerAnswer.Checked => $"This PC is a {name}. AM Update also checked {maker?.Name ?? "its maker"}'s own list of drivers for it.",
            MakerAnswer.Failed => $"This PC is a {name}. AM Update couldn't read {maker?.Name ?? "its maker"}'s list of drivers just now, so look on its website.{app}",
            _ when maker is null => $"This PC is a {name}.",
            _ => $"This PC is a {name}. {maker.Name} doesn't have a list of drivers AM Update can read, so look on its website.{app}",
        };
    }

    public static string Open(MakerSupport maker) => $"Open {maker.Name}'s driver page";

    private static string Capital(string text) => char.ToUpperInvariant(text[0]) + text[1..];

    private static string Dated(DateOnly? date) => date is { } day ? $", dated {day.ToString("d MMMM yyyy", CultureInfo.GetCultureInfo("en-GB"))}" : "";
}
