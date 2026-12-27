using System.Text.RegularExpressions;
using AMUpdate.Core.Makers;
using AMUpdate.Core.Programs;

namespace AMUpdate.Core.Drivers;

/// <summary>Which drivers AM Update will never touch, and which of two drivers is newer.</summary>
public static partial class DriverRules
{
    // Windows' names for the kinds of device whose driver, if it goes wrong, can stop the PC from starting.
    private static readonly string[] LeftAloneClasses = ["Firmware", "SCSIAdapter", "HDC", "DiskDrive", "Volume", "NvmeDisk"];

    // Added to another driver rather than replacing it, so its version can't be compared with the one in use.
    private const string ExtraPart = "Extension";

    /// <summary>
    /// The PC's own firmware (BIOS), and the drivers for the drive Windows starts from. Those are best updated with
    /// the PC maker's instructions to hand, so AM Update lists them but never offers to change them.
    /// </summary>
    public static bool IsLeftAlone(string? deviceClass, params string?[] names) =>
        LeftAloneClasses.Contains(deviceClass, StringComparer.OrdinalIgnoreCase) || names.Any(n => n is not null && LeftAloneName().IsMatch(n));

    public static bool IsLeftAlone(Device device) => IsLeftAlone(device.Class, device.Name);

    public static bool IsLeftAlone(OfferedDriver offer) => IsLeftAlone(offer.Class, offer.Title);

    public static bool Fits(Device device, OfferedDriver offer) =>
        !string.Equals(offer.Class, ExtraPart, StringComparison.OrdinalIgnoreCase)
        && offer.HardwareIds.Any(id => device.HardwareIds.Contains(id, StringComparer.OrdinalIgnoreCase));

    /// <summary>
    /// True only if there's no doubt. A driver with an older date is never newer. From the same maker the version must
    /// be higher as well. Version numbers from two makers can't be compared, so then the date has to be later.
    /// </summary>
    public static bool IsNewer(Device device, OfferedDriver offer)
    {
        if (device.HasNoDriver || device is { DriverVersion: null, DriverDate: null })
        {
            return true;
        }

        if (offer.Date is not { } offered || device.DriverDate is not { } current || offered < current)
        {
            return false;
        }

        return SameMaker(device.Provider, offer.Provider) && VersionOrder.Compare(offer.Version, device.DriverVersion) is { } order
            ? order > 0
            : offered > current;
    }

    /// <summary>
    /// Whether the PC maker's driver is newer. Its version has to be written the same way as the one in use, because
    /// makers sometimes give the version of the whole download instead. A driver that's part of Windows and works is
    /// left out, or every small part of the motherboard would be listed.
    /// </summary>
    public static bool IsNewer(Device device, MakerDriver driver)
    {
        if (device.HasNoDriver)
        {
            return true;
        }

        return device.DriverVersion is { } current
            && string.Equals(device.Provider, "Microsoft", StringComparison.OrdinalIgnoreCase) == false
            && IsWrittenTheSameWay(current, driver.Version)
            && VersionOrder.Compare(driver.Version, current) > 0
            && (driver.Date is null || device.DriverDate is null || driver.Date >= device.DriverDate);
    }

    /// <summary>
    /// Dell gives its Wi-Fi download version 50.26.820.2552, when the driver inside is 24.80.0.2. A first number that
    /// jumps like that belongs to something else.
    /// </summary>
    private static bool IsWrittenTheSameWay(string current, string offered)
    {
        var (first, second) = (current.Split('.'), offered.Split('.'));
        return first.Length == second.Length
            && long.TryParse(first[0], out var now) && long.TryParse(second[0], out var next)
            && next <= now + (now / 4) + 2;
    }

    /// <summary>
    /// The version in NVIDIA's own numbering, which is on its website. Windows' "32.0.15.6636" is NVIDIA's "566.36".
    /// </summary>
    public static string? NvidiaVersion(Device device)
    {
        if (device is not { Class: "Display", Provider: "NVIDIA", DriverVersion: { } version })
        {
            return null;
        }

        var digits = version.Replace(".", "", StringComparison.Ordinal);
        return digits.Length > 5 && digits.All(char.IsAsciiDigit) ? $"{digits[^5..^2]}.{digits[^2..]}" : null;
    }

    // "Intel" and "Intel Corporation" are the same maker.
    private static bool SameMaker(string? first, string? second) =>
        first is not null && second is not null && string.Equals(FirstWord(first), FirstWord(second), StringComparison.OrdinalIgnoreCase);

    private static string FirstWord(string name) => name.Split(' ', ',', '(')[0];

    [GeneratedRegex(@"\b(?:firmware|BIOS|UEFI|RAID|NVMe|AHCI|SATA|VMD|Rapid Storage|RST|Volume Management Device|storage controller)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LeftAloneName();
}
