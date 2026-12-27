using System.IO.Enumeration;
using System.Text.Json;
using AMUpdate.Core.Programs;

namespace AMUpdate.Core.OwnList;

/// <summary>One program on AM Update's own list: how to recognise it, its newest version, and the maker's installer.</summary>
public sealed record AppListEntry
{
    public required string Id { get; init; }

    /// <summary>The whole name Windows shows for it. A * stands for anything, such as a version number in the name.</summary>
    public required string Name { get; init; }

    /// <summary>The maker's name as Windows lists it. A * stands for anything.</summary>
    public required string Publisher { get; init; }

    public required string Version { get; init; }

    /// <summary>The maker's own download, always https.</summary>
    public required string Address { get; init; }

    /// <summary>The fingerprint of that exact file. Nothing else is ever opened.</summary>
    public required string Sha256 { get; init; }

    public required long Size { get; init; }

    /// <summary>The company that signed the installer, exactly as its certificate says.</summary>
    public required string Company { get; init; }

    /// <summary>What makes the installer run quietly.</summary>
    public string Arguments { get; init; } = "";

    public string? Terms { get; init; }

    public bool IsMsi => new Uri(Address).AbsolutePath.EndsWith(".msi", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Only 64-bit copies match, because the list only has 64-bit installers. And a Windows Installer file only matches
    /// a copy that came from one, or the PC would end up with two copies side by side.
    /// </summary>
    public bool Matches(InstalledProgram program) =>
        program is { Source: ProgramSource.Installer, Is32Bit: false }
        && (IsMsi == false || program.Keys.Any(k => Guid.TryParseExact(k, "B", out _)))
        && FileSystemName.MatchesSimpleExpression(Name, program.Name)
        && FileSystemName.MatchesSimpleExpression(Publisher, program.Publisher ?? "");
}

/// <summary>The newest graphics driver on its maker's website. AM Update only says it's there.</summary>
public sealed record GraphicsEntry
{
    public required string Id { get; init; }

    /// <summary>Such as "NVIDIA".</summary>
    public required string Maker { get; init; }

    /// <summary>The graphics cards it's for, by the name Windows shows. A * stands for anything.</summary>
    public required IReadOnlyList<string> Names { get; init; }

    /// <summary>In the maker's own numbering, such as 566.36.</summary>
    public required string Version { get; init; }

    public bool Fits(string name) => Names.Any(n => FileSystemName.MatchesSimpleExpression(n, name));
}

/// <summary>AM Update's own list, for programs winget doesn't recognise. Made once a day and signed.</summary>
public sealed record AppList(DateTimeOffset Made, IReadOnlyList<AppListEntry> Programs)
{
    public IReadOnlyList<GraphicsEntry> Graphics { get; init; } = [];

    public static AppList Empty { get; } = new(DateTimeOffset.MinValue, []);

    internal static JsonSerializerOptions Json { get; } = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public AppListEntry? For(InstalledProgram program) => Programs.FirstOrDefault(e => e.Matches(program));
}

public interface IAppListSource
{
    /// <returns>An empty list if it can't be reached or can't be trusted. The check carries on without it.</returns>
    Task<AppList> ReadAsync(CancellationToken cancellationToken = default);
}
