using AMUpdate.Core.Logging;

namespace AMUpdate.Core.Programs;

/// <summary>What AM Update found out about one program. Every program gets exactly one of these.</summary>
public enum ProgramStatus
{
    UpdateAvailable,

    /// <summary>The newest version is known, but not which version is installed.</summary>
    VersionUnknown,

    /// <summary>Nothing AM Update asks knows this program's newest version.</summary>
    CouldNotCheck,

    /// <summary>Something else updates it, such as Steam or the Microsoft Store.</summary>
    UpdatesItself,

    UpToDate,
}

public sealed record CheckedProgram(InstalledProgram Program, ProgramStatus Status)
{
    public string? LatestVersion { get; init; }

    /// <summary>What updates it, when the status is <see cref="ProgramStatus.UpdatesItself"/>.</summary>
    public string? Updater { get; init; }

    /// <summary>winget's exact id, when winget recognised it.</summary>
    public string? WingetId { get; init; }
}

/// <param name="WingetAnswered">False if winget isn't on the PC or didn't work, so most programs couldn't be checked.</param>
public sealed record CheckResult(IReadOnlyList<CheckedProgram> Programs, bool WingetAnswered)
{
    public int Count(ProgramStatus status) => Programs.Count(p => p.Status == status);
}

public interface IProgramChecker
{
    Task<CheckResult> CheckAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Lists every installed program and gives each one a status. A program nothing recognises is still
/// listed, as "couldn't check", so nothing goes missing without the person knowing.
/// </summary>
public sealed class ProgramChecker(IReadOnlyList<IInstalledPrograms> sources, IWingetCatalogue winget, OwnUpdaters updaters, IAppLog log) : IProgramChecker
{
    public async Task<CheckResult> CheckAsync(CancellationToken cancellationToken = default)
    {
        var programs = await Task.Run(() => sources.SelectMany(s => s.Read()).ToList(), cancellationToken).ConfigureAwait(false);
        var recognised = await winget.ReadAsync(cancellationToken).ConfigureAwait(false);
        var result = new CheckResult(Combine(programs, recognised ?? [], updaters), recognised is not null);

        foreach (var item in result.Programs)
        {
            log.Info($"{item.Status}: {item.Program.Name}, installed {item.Program.Version ?? "unknown"}, latest {item.LatestVersion ?? "unknown"}, " +
                     $"winget id {item.WingetId ?? "none"}{(item.Updater is null ? "" : $", updated by {item.Updater}")}.");
        }

        log.Info($"Checked {result.Programs.Count} programs: " +
                 string.Join(", ", Enum.GetValues<ProgramStatus>().Select(s => $"{s} {result.Count(s)}")) + ".");
        return result;
    }

    internal static IReadOnlyList<CheckedProgram> Combine(IReadOnlyList<InstalledProgram> programs, IReadOnlyList<WingetProgram> recognised, OwnUpdaters updaters) =>
        OncePerProgram(programs)
            .Select(p => Check(p, Match(p, recognised), updaters))
            .OrderBy(p => p.Status)
            .ThenBy(p => p.Program.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

    /// <summary>
    /// Some programs, such as Microsoft Edge, are in both of Windows' lists. The same name and version is one program.
    /// </summary>
    private static IEnumerable<InstalledProgram> OncePerProgram(IReadOnlyList<InstalledProgram> programs) =>
        programs
            .GroupBy(p => (Name: p.Name.ToUpperInvariant(), p.Version))
            .Select(g => (g.FirstOrDefault(p => p.Source == ProgramSource.MicrosoftStore) ?? g.First()) with { Keys = g.SelectMany(p => p.Keys).ToList() });

    private static CheckedProgram Check(InstalledProgram program, WingetProgram? match, OwnUpdaters updaters)
    {
        if (updaters.For(program) is { } updater)
        {
            return new CheckedProgram(program, ProgramStatus.UpdatesItself) { Updater = updater };
        }

        // Drivers have their own rules and their own check, so what winget says about them isn't used.
        if (program.IsDriver || match?.LatestVersion is null)
        {
            return new CheckedProgram(program, ProgramStatus.CouldNotCheck);
        }

        var status = match switch
        {
            { InstalledVersion: null } => ProgramStatus.VersionUnknown,
            { HasUpdate: true } => ProgramStatus.UpdateAvailable,
            _ => ProgramStatus.UpToDate,
        };
        return new CheckedProgram(program, status) { LatestVersion = match.LatestVersion, WingetId = match.Id };
    }

    /// <summary>
    /// Pairs a program with winget's answer by Windows' own name for it, which is exact. Only if that's missing
    /// is the display name used, and then the version must agree too, so two copies aren't mixed up.
    /// </summary>
    private static WingetProgram? Match(InstalledProgram program, IReadOnlyList<WingetProgram> recognised) =>
        recognised.FirstOrDefault(w => w.ProductCodes.Concat(w.PackageFamilyNames).Any(code => program.Keys.Contains(code, StringComparer.OrdinalIgnoreCase)))
        ?? recognised.FirstOrDefault(w =>
            string.Equals(w.InstalledName, program.Name, StringComparison.OrdinalIgnoreCase)
            && string.Equals(w.InstalledVersion, program.Version, StringComparison.OrdinalIgnoreCase));
}
