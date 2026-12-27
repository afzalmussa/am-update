using System.Text.Json;
using System.Text.RegularExpressions;

namespace AMUpdate.AppListTool;

/// <summary>One program in data/app-list-rules.json: where its maker says what the newest version is, and where the installer is.</summary>
public sealed record Rule
{
    public required string Id { get; init; }

    public required string Name { get; init; }

    public required string Publisher { get; init; }

    /// <summary>"owner/repository" when the maker publishes on GitHub. The version is the newest release's tag.</summary>
    public string? GitHub { get; init; }

    /// <summary>Otherwise, the maker's page or file that has the version in it.</summary>
    public string? VersionPage { get; init; }

    /// <summary>What the version looks like there. The part in brackets is the version, and the newest match wins.</summary>
    public string? VersionPattern { get; init; }

    /// <summary>
    /// With a page, the installer's address, with {version} where the version goes. With GitHub, the name of the file
    /// in the release, where a * stands for anything.
    /// </summary>
    public required string Installer { get; init; }

    public required string Company { get; init; }

    public string Arguments { get; init; } = "";

    public string? Terms { get; init; }
}

public static class Rules
{
    public static IReadOnlyList<Rule> Parse(string json) =>
        JsonSerializer.Deserialize<RuleFile>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
        })?.Programs ?? throw new InvalidDataException("The rules file is empty.");

    /// <summary>The newest version a page mentions.</summary>
    public static string? FindVersion(string page, string pattern) =>
        Regex.Matches(page, pattern, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(5))
            .Select(m => m.Groups[1].Value)
            .Where(v => Core.Programs.VersionOrder.Compare(v, v) == 0)
            .Order(Comparer<string>.Create((a, b) => Core.Programs.VersionOrder.Compare(a, b) ?? 0))
            .LastOrDefault();

    private sealed record RuleFile(IReadOnlyList<Rule> Programs);
}
