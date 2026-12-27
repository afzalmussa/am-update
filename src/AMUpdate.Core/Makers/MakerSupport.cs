using System.Text.RegularExpressions;

namespace AMUpdate.Core.Makers;

/// <summary>Where a maker keeps its drivers. Only makers' own sites, never driver download sites.</summary>
/// <param name="App">The maker's own app for drivers and updates, if it has one.</param>
public sealed record MakerSupport(string Name, string? App, string Address)
{
    private static readonly (string Pattern, MakerSupport Support)[] PcMakers =
    [
        (@"\bDell\b|Alienware", new("Dell", "SupportAssist", "https://www.dell.com/support")),
        (@"\bHP\b|Hewlett", new("HP", "HP Support Assistant", "https://support.hp.com")),
        ("Lenovo", new("Lenovo", "Lenovo Vantage", "https://pcsupport.lenovo.com")),
        (@"\bASUS", new("ASUS", "MyASUS", "https://www.asus.com/support")),
        (@"\bAcer\b", new("Acer", "Acer Care Center", "https://www.acer.com/gb-en/support")),
        (@"\bMSI\b|Micro-Star", new("MSI", "MSI Center", "https://www.msi.com")),
        ("Gigabyte", new("Gigabyte", null, "https://www.gigabyte.com/uk/Support")),
        ("ASRock", new("ASRock", null, "https://www.asrock.com/support/")),
        ("Microsoft", new("Microsoft", "the Surface app", "https://support.microsoft.com/surface")),
        ("Samsung", new("Samsung", "Samsung Update", "https://www.samsung.com/uk/support/")),
    ];

    private static readonly (string Pattern, MakerSupport Support)[] GraphicsMakers =
    [
        ("NVIDIA|GeForce|Quadro", new("NVIDIA", "the NVIDIA app", "https://www.nvidia.com/en-gb/drivers/")),
        (@"\bAMD\b|Radeon", new("AMD", "AMD Software", "https://www.amd.com/en/support/download/drivers.html")),
        (@"\bIntel\b", new("Intel", "Intel Driver & Support Assistant", "https://www.intel.com/content/www/us/en/support/detect.html")),
    ];

    /// <summary>The PC's maker, or for a PC somebody built, its motherboard's maker.</summary>
    public static MakerSupport? ForPc(PcModel pc) => ForPcMaker(pc.Maker) ?? ForPcMaker(pc.BoardMaker);

    internal static MakerSupport? ForPcMaker(string? maker) => Find(PcMakers, maker);

    public static MakerSupport? ForGraphics(string? name) => Find(GraphicsMakers, name);

    private static MakerSupport? Find((string Pattern, MakerSupport Support)[] makers, string? text) =>
        string.IsNullOrWhiteSpace(text)
            ? null
            : makers.FirstOrDefault(m => Regex.IsMatch(text, m.Pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)).Support;
}
