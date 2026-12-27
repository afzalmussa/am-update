using AMUpdate.Core.Drivers;
using AMUpdate.Core.Logging;
using AMUpdate.Core.Programs;

namespace AMUpdate.Core.Pro;

/// <summary>Something the person doesn't want offered.</summary>
/// <param name="Key">What it's recognised by next time.</param>
/// <param name="Version">The version that was skipped.</param>
/// <param name="EveryVersion">Skip newer ones as well, not just this one.</param>
public sealed record SkippedItem(string Key, string Name, string Version, bool EveryVersion = false);

/// <summary>
/// The programs and drivers the person asked not to be offered. A skipped one is still listed, in its own group, and a
/// version that's newer than the skipped one is offered again unless the person said to skip those too.
/// </summary>
public sealed class SkipList(string path, IAppLog log)
{
    private readonly JsonFile<List<SkippedItem>> _file = new(path, log);

    public event Action? Changed;

    public IReadOnlyList<SkippedItem> Items => _file.Read();

    public void Skip(CheckedProgram program) => Save([.. Without(KeyOf(program)), new SkippedItem(KeyOf(program), program.Program.Name, program.LatestVersion ?? "")]);

    public void Skip(CheckedDriver driver) => Save([.. Without(KeyOf(driver)), new SkippedItem(KeyOf(driver), driver.Device.Name, VersionOf(driver))]);

    public void SetEveryVersion(string key, bool every) => Save([.. Items.Select(i => i.Key == key ? i with { EveryVersion = every } : i)]);

    public void Remove(string key) => Save([.. Without(key)]);

    /// <summary>Moves what's skipped out of the programs with an update, into a group of its own.</summary>
    public CheckResult Apply(CheckResult result)
    {
        var skipped = Items;
        return result with
        {
            Programs = result.Programs
                .Select(p => p.Status == ProgramStatus.UpdateAvailable && Covers(skipped, KeyOf(p), p.LatestVersion ?? "") ? p with { Status = ProgramStatus.Skipped } : p)
                .OrderBy(p => p.Status)
                .ToList(),
        };
    }

    public DriverCheckResult Apply(DriverCheckResult result)
    {
        var skipped = Items;
        return result with
        {
            Drivers = result.Drivers
                .Select(d => d.Status == DriverStatus.UpdateAvailable && Covers(skipped, KeyOf(d), VersionOf(d)) ? d with { Status = DriverStatus.Skipped } : d)
                .OrderBy(d => d.Status)
                .ToList(),
        };
    }

    // winget's id stays the same from version to version, and the name often has the version in it.
    internal static string KeyOf(CheckedProgram program) => "program " + (program.WingetId ?? program.Entry?.Id ?? program.Program.Name);

    internal static string KeyOf(CheckedDriver driver) => $"driver {driver.Device.Class} {driver.Device.Name}";

    internal static string VersionOf(CheckedDriver driver) => driver.Offer?.Version ?? driver.Offer?.Id ?? "";

    private static bool Covers(IReadOnlyList<SkippedItem> items, string key, string version) =>
        items.FirstOrDefault(i => i.Key == key) is { } item && (item.EveryVersion || item.Version == version);

    private IEnumerable<SkippedItem> Without(string key) => Items.Where(i => i.Key != key);

    private void Save(List<SkippedItem> items)
    {
        _file.Write(items);
        Changed?.Invoke();
    }
}
