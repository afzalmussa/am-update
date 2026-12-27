using System.Text.Json;

namespace AMUpdate.Core.Programs;

/// <summary>One line of data/own-updaters.json.</summary>
public sealed record OwnUpdater
{
    public string Updater { get; init; } = "";

    public IReadOnlyList<string> KeyStarts { get; init; } = [];

    public IReadOnlyList<string> NameStarts { get; init; } = [];

    public IReadOnlyList<string> Publishers { get; init; } = [];

    public bool LooksAfter(InstalledProgram program) =>
        KeyStarts.Any(start => program.Keys.Any(key => key.StartsWith(start, StringComparison.OrdinalIgnoreCase)))
        || NameStarts.Any(start => program.Name.StartsWith(start, StringComparison.OrdinalIgnoreCase))
        || Publishers.Contains(program.Publisher, StringComparer.OrdinalIgnoreCase);
}

/// <summary>Knows which programs are updated by something else, such as Steam or the Microsoft Store.</summary>
public sealed class OwnUpdaters(IReadOnlyList<OwnUpdater> updaters)
{
    private const string ResourceName = "AMUpdate.own-updaters.json";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public IReadOnlyList<OwnUpdater> All { get; } = updaters;

    /// <summary>The list built into the app.</summary>
    public static OwnUpdaters BuiltIn()
    {
        using var stream = typeof(OwnUpdaters).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"Embedded file '{ResourceName}' is missing.");
        return new OwnUpdaters(JsonSerializer.Deserialize<UpdaterFile>(stream, JsonOptions)?.Updaters ?? []);
    }

    /// <summary>What updates this program, or null if nothing else does.</summary>
    public string? For(InstalledProgram program) =>
        program.Source == ProgramSource.MicrosoftStore
            ? "the Microsoft Store"
            : All.FirstOrDefault(u => u.LooksAfter(program))?.Updater;

    private sealed record UpdaterFile(IReadOnlyList<OwnUpdater> Updaters);
}
