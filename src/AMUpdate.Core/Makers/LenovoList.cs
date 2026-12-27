using System.Globalization;
using System.Net;
using System.Xml.Linq;

namespace AMUpdate.Core.Makers;

/// <summary>
/// Lenovo publishes a list for each model number, and a file for each driver on it. They're the ones its own update
/// tools use, and they cover IdeaPad, Legion and Yoga as well as ThinkPad.
/// </summary>
/// <param name="windows">"Windows 11" or "Windows 10".</param>
public sealed class LenovoList(HttpClient http, string windows) : IMakerList
{
    public const string Site = "https://download.lenovo.com/";

    private const int AtOnce = 6;

    private static readonly string[] LeftAlone = ["BIOS", "Firmware", "Storage", "Software and Utilities", "Patch"];

    public bool Covers(PcModel pc) => pc.Sku is { Length: >= 4 } && pc.Maker?.StartsWith("Lenovo", StringComparison.OrdinalIgnoreCase) == true;

    public async Task<MakerCheck> ReadAsync(PcModel pc, CancellationToken cancellationToken = default)
    {
        // "21CBCTO1WW" is a model 21CB. The rest is how it was ordered.
        var model = Uri.EscapeDataString((pc.Sku ?? "")[..4].ToUpperInvariant());
        var address = $"{Site}catalog/{model}_{(windows == "Windows 11" ? "Win11" : "Win10")}.xml";
        using var response = await http.GetAsync(address, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden)
        {
            return MakerCheck.None;
        }

        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        var packages = FindPackages(await XDocument.LoadAsync(stream, LoadOptions.None, cancellationToken).ConfigureAwait(false));

        using var turn = new SemaphoreSlim(AtOnce);
        var drivers = await Task.WhenAll(packages.Select(async p =>
        {
            await turn.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                await using var file = await http.GetStreamAsync(p.Address, cancellationToken).ConfigureAwait(false);
                return ReadPackage(await XDocument.LoadAsync(file, LoadOptions.None, cancellationToken).ConfigureAwait(false), p.Category);
            }
            finally
            {
                turn.Release();
            }
        })).ConfigureAwait(false);
        return new MakerCheck(MakerAnswer.Checked, drivers.SelectMany(d => d).ToList());
    }

    internal static IReadOnlyList<(string Address, string Category)> FindPackages(XDocument list) =>
        list.Descendants("package")
            .Select(p => (Address: p.Element("location")?.Value.Trim() ?? "", Category: p.Element("category")?.Value.Trim() ?? ""))
            .Where(p => p.Address.StartsWith(Site, StringComparison.OrdinalIgnoreCase) && !LeftAlone.Any(word => p.Category.Contains(word, StringComparison.OrdinalIgnoreCase)))
            .ToList();

    // Sound chips are sometimes listed without the first part of the name Windows uses.
    private static string FullId(string id) => id.StartsWith("VEN_", StringComparison.OrdinalIgnoreCase) ? $@"HDAUDIO\FUNC_01&{id}" : id;

    /// <summary>
    /// A package lists the version of each driver in it, with the devices that version is for. "0.1^" only means that
    /// the device has to be there.
    /// </summary>
    internal static IReadOnlyList<MakerDriver> ReadPackage(XDocument package, string category)
    {
        var root = package.Root;
        if (root is null || (string?)root.Element("PackageType")?.Attribute("type") != "2")
        {
            return [];
        }

        var title = root.Element("Title")?.Elements("Desc").FirstOrDefault()?.Value.Trim() ?? "Driver";
        DateOnly? date = DateOnly.TryParseExact(root.Element("ReleaseDate")?.Value.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : null;
        return root.Descendants("_Driver")
            .Select(d => (
                Version: (d.Element("Version")?.Value ?? "").Trim().TrimEnd('^'),
                Ids: d.Elements("HardwareID").Select(h => FullId(h.Value.Trim())).Where(h => h.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList()))
            .Where(d => d.Ids.Count > 0 && d.Version.Count(c => c == '.') == 3)
            .Select(d => new MakerDriver("Lenovo", title, d.Version, date, d.Ids) { Category = category })
            .ToList();
    }
}
