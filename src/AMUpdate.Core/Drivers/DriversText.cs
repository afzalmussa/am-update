using System.Globalization;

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
        DriverStatus.NeedsAttention => "Not working properly",
        DriverStatus.NothingNewer => "Nothing newer from Windows Update",
        DriverStatus.LeftAlone => "Left alone on purpose",
        DriverStatus.FromWindows => "Comes with Windows",
        _ => throw new ArgumentOutOfRangeException(nameof(status)),
    };

    public static string Explanation(DriverStatus status) => status switch
    {
        DriverStatus.UpdateAvailable => "Windows Update has a newer driver for each of these.",
        DriverStatus.NeedsAttention => "Windows says there's something wrong with these, and Windows Update doesn't have a newer driver. The PC maker's website is the next place to look.",
        DriverStatus.NothingNewer => "Windows Update has no newer driver for these. The maker of the PC or the part sometimes publishes one earlier.",
        DriverStatus.LeftAlone => "These are the PC's own start-up software and the parts that run its drives. If an update to one of these goes wrong, the PC may not start, so AM Update never changes them. If you need to, use the PC maker's own instructions.",
        DriverStatus.FromWindows => "These use drivers that are part of Windows, which Windows Update looks after.",
        _ => throw new ArgumentOutOfRangeException(nameof(status)),
    };

    public static string Name(CheckedDriver item) => item.Count > 1 ? $"{item.Device.Name} ({item.Count} of these)" : item.Device.Name;

    public static string Detail(CheckedDriver item)
    {
        var device = item.Device;
        var now = device.HasNoDriver || device.DriverVersion is null
            ? "It doesn't have a driver."
            : $"You have {device.DriverVersion}{Dated(device.DriverDate)}.";
        var problem = device.Problem is 0 or 28 ? "" : $" Windows reports a problem with it (code {device.Problem}).";
        return item.Offer is { } offer
            ? $"{now}{problem} Windows Update has {offer.Version ?? "a newer one"}{Dated(offer.Date)}."
            : now + problem;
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

    private static string Dated(DateOnly? date) => date is { } day ? $", dated {day.ToString("d MMMM yyyy", CultureInfo.GetCultureInfo("en-GB"))}" : "";
}
