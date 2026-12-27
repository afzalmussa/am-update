using System.Globalization;
using System.Xml.Linq;

namespace AMUpdate.Core.Makers;

/// <summary>
/// Dell publishes one index of every model, and a list for each. They're the same lists its own update tools use, and
/// they cover its home models as well as its business ones.
/// </summary>
/// <param name="windows">"Windows 11" or "Windows 10".</param>
public sealed class DellList(HttpClient http, ICabinet cabinet, string windows) : IMakerList
{
    public const string Site = "https://downloads.dell.com/";

    private const string Index = Site + "catalog/CatalogIndexPC.cab";

    private static readonly XNamespace Dell = "openmanage/cm/dm";

    // The parts that run the PC's drives.
    private static readonly string[] LeftAlone = ["Serial ATA", "Storage", "SAS RAID", "BIOS"];

    public bool Covers(PcModel pc) =>
        pc.Sku is not null && pc.Maker is { } maker
        && (maker.StartsWith("Dell", StringComparison.OrdinalIgnoreCase) || maker.StartsWith("Alienware", StringComparison.OrdinalIgnoreCase));

    public async Task<MakerCheck> ReadAsync(PcModel pc, CancellationToken cancellationToken = default)
    {
        var index = await FetchAsync(Index, cancellationToken).ConfigureAwait(false);
        return FindList(index, pc.Sku!) is { } path
            ? new MakerCheck(MakerAnswer.Checked, ReadList(await FetchAsync(Site + path, cancellationToken).ConfigureAwait(false), windows))
            : MakerCheck.None;
    }

    internal static string? FindList(XDocument index, string sku) =>
        index.Descendants(Dell + "GroupManifest")
            .Where(g => g.Descendants(Dell + "Model").Any(m => string.Equals((string?)m.Attribute("systemID"), sku, StringComparison.OrdinalIgnoreCase)))
            .Select(g => (string?)g.Element(Dell + "ManifestInformation")?.Attribute("path"))
            .FirstOrDefault(p => p is not null);

    internal static IReadOnlyList<MakerDriver> ReadList(XDocument list, string windows)
    {
        var found = new List<MakerDriver>();
        foreach (var item in list.Descendants(Dell + "SoftwareComponent").Where(c => (string?)c.Element(Dell + "ComponentType")?.Attribute("value") == "DRVR"))
        {
            var category = Display(item.Element(Dell + "Category"));
            var ids = item.Descendants(Dell + "Device").SelectMany(HardwareIds).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (ids.Count == 0
                || (string?)item.Attribute("vendorVersion") is not { } version
                || LeftAlone.Contains(category, StringComparer.OrdinalIgnoreCase)
                || !item.Descendants(Dell + "OperatingSystem").Any(o => IsFor(Display(o), windows)))
            {
                continue;
            }

            DateOnly? date = DateOnly.TryParseExact((string?)item.Attribute("releaseDate"), "MMMM dd, yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : null;
            found.Add(new MakerDriver("Dell", Display(item.Element(Dell + "Name")) ?? "Driver", version, date, ids) { Category = category });
        }

        return found;
    }

    private static bool IsFor(string? system, string windows) =>
        system is not null && system.StartsWith(windows, StringComparison.OrdinalIgnoreCase)
        && !system.Contains("ARM", StringComparison.OrdinalIgnoreCase) && !system.Contains("32", StringComparison.Ordinal);

    private static IEnumerable<string> HardwareIds(XElement device)
    {
        foreach (var pci in device.Elements(Dell + "PCIInfo"))
        {
            var (vendor, part) = ((string?)pci.Attribute("vendorID"), (string?)pci.Attribute("deviceID"));
            if (string.IsNullOrEmpty(vendor) || string.IsNullOrEmpty(part))
            {
                continue;
            }

            var (subVendor, subPart) = ((string?)pci.Attribute("subVendorID"), (string?)pci.Attribute("subDeviceID"));
            var exact = string.IsNullOrEmpty(subVendor) || string.IsNullOrEmpty(subPart) ? "" : $"&SUBSYS_{subPart}{subVendor}";
            // Sound chips are listed the same way as other parts, but Windows calls them something else.
            yield return $@"PCI\VEN_{vendor}&DEV_{part}{exact}";
            yield return $@"HDAUDIO\FUNC_01&VEN_{vendor}&DEV_{part}{(exact.Length == 0 ? "" : $"&SUBSYS_{subVendor}{subPart}")}";
        }

        foreach (var other in device.Elements(Dell + "Generic").Select(g => g.Value.Trim()).Where(g => g.Contains('\\')))
        {
            yield return other;
        }
    }

    private static string? Display(XElement? element) => element?.Element(Dell + "Display")?.Value.Trim();

    private async Task<XDocument> FetchAsync(string address, CancellationToken cancellationToken)
    {
        var file = await http.GetByteArrayAsync(address, cancellationToken).ConfigureAwait(false);
        using var opened = new MemoryStream(await cabinet.OpenAsync(file, cancellationToken).ConfigureAwait(false));
        return await XDocument.LoadAsync(opened, LoadOptions.None, cancellationToken).ConfigureAwait(false);
    }
}
