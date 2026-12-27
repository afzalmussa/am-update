using System.Text.RegularExpressions;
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

    // "Intel" and "Intel Corporation" are the same maker.
    private static bool SameMaker(string? first, string? second) =>
        first is not null && second is not null && string.Equals(FirstWord(first), FirstWord(second), StringComparison.OrdinalIgnoreCase);

    private static string FirstWord(string name) => name.Split(' ', ',', '(')[0];

    [GeneratedRegex(@"\b(?:firmware|BIOS|UEFI|RAID|NVMe|AHCI|SATA|VMD|Rapid Storage|RST|Volume Management Device|storage controller)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LeftAloneName();
}
