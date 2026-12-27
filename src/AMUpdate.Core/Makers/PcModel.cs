using System.Text.RegularExpressions;
using AMUpdate.Core.Logging;
using AMUpdate.Core.Platform;

namespace AMUpdate.Core.Makers;

/// <summary>Who made this PC and which model it is, as its BIOS says. For a PC somebody built, that's the motherboard.</summary>
/// <param name="Sku">The maker's own number for the model. Dell's lists go by it.</param>
public sealed partial record PcModel(string? Maker, string? Model, string? Sku, string? BoardMaker, string? BoardModel)
{
    public const string BiosKey = @"HARDWARE\DESCRIPTION\System\BIOS";

    /// <summary>Such as "Dell XPS 15 9520", or null if the BIOS doesn't say.</summary>
    public string? Name => Join(Maker, Model) ?? Join(BoardMaker, BoardModel);

    public static PcModel Read(IRegistryReader registry, IAppLog log)
    {
        string? Text(string name) =>
            (registry.GetValue(RegistryRoot.LocalMachine, BiosKey, name) as string)?.Trim() is { Length: > 0 } value && !Placeholder().IsMatch(value) ? value : null;

        var maker = Text("SystemManufacturer");
        // Lenovo puts its short model number here and the name people know in the next one.
        var model = Text("SystemProductName");
        var family = Text("SystemVersion");
        var isLenovo = maker?.Contains("Lenovo", StringComparison.OrdinalIgnoreCase) == true;
        var pc = new PcModel(maker, isLenovo ? family ?? model : model, isLenovo ? model : Text("SystemSKU"), Text("BaseBoardManufacturer"), Text("BaseBoardProduct"));
        log.Info($"This PC: {pc.Maker} {pc.Model}, number {pc.Sku}, board {pc.BoardMaker} {pc.BoardModel}.");
        return pc;
    }

    private static string? Join(string? maker, string? model)
    {
        if (maker is null || model is null)
        {
            return maker ?? model;
        }

        // "Dell Inc." and "Dell XPS 15" shouldn't become "Dell Inc. Dell XPS 15".
        var known = MakerSupport.ForPcMaker(maker)?.Name ?? CompanyEnding().Replace(maker, "");
        return model.StartsWith(known, StringComparison.OrdinalIgnoreCase) ? model : $"{known} {model}";
    }

    // What a PC somebody built says instead of its maker.
    [GeneratedRegex(@"^(System manufacturer|System Product Name|System Version|SKU|To be filled by O\.?E\.?M\.?|Default string|O\.?E\.?M\.?|Not Applicable|None)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Placeholder();

    [GeneratedRegex(@",? (?:Inc\.?|Corp\.?|Corporation|Co\.,? Ltd\.?|Ltd\.?)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CompanyEnding();
}
