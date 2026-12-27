using AMUpdate.Core.OwnList;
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

    /// <summary>There's an update, but the person asked not to be offered it.</summary>
    Skipped,

    /// <summary>Not a program in its own right. It came with another program or with Windows, and nothing newer is known.</summary>
    Part,
}

public sealed record CheckedProgram(InstalledProgram Program, ProgramStatus Status)
{
    public string? LatestVersion { get; init; }

    /// <summary>The version AM Update can install, or null if it can only say that a newer one exists.</summary>
    public string? InstallVersion { get; init; }

    /// <summary>What updates it, when the status is <see cref="ProgramStatus.UpdatesItself"/>.</summary>
    public string? Updater { get; init; }

    /// <summary>winget's exact id, when winget recognised it.</summary>
    public string? WingetId { get; init; }

    /// <summary>Its line on AM Update's own list, when that's where the answer came from.</summary>
    public AppListEntry? Entry { get; init; }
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
public sealed class ProgramChecker(IReadOnlyList<IInstalledPrograms> sources, IWingetCatalogue winget, IAppListSource ownList, OwnUpdaters updaters, IAppLog log) : IProgramChecker
{
    public async Task<CheckResult> CheckAsync(CancellationToken cancellationToken = default)
    {
        var programs = await Task.Run(() => sources.SelectMany(s => s.Read()).ToList(), cancellationToken).ConfigureAwait(false);
        var listing = ownList.ReadAsync(cancellationToken);
        var recognised = await winget.ReadAsync(cancellationToken).ConfigureAwait(false);
        var list = await listing.ConfigureAwait(false);
        var result = new CheckResult(Combine(programs, recognised ?? [], list, updaters), recognised is not null);

        foreach (var item in result.Programs)
        {
            log.Info($"{item.Status}: {item.Program.Name}, installed {item.Program.Version ?? "unknown"}, latest {item.LatestVersion ?? "unknown"}, can install {item.InstallVersion ?? "none"}, " +
                     $"winget id {item.WingetId ?? "none"}, own list {item.Entry?.Id ?? "none"}{(item.Updater is null ? "" : $", updated by {item.Updater}")}, " +
                     $"{item.Program.Source}, listed by Windows as {string.Join(" and ", item.Program.Keys)}.");
        }

        log.Info($"Checked {result.Programs.Count} programs: " +
                 string.Join(", ", Enum.GetValues<ProgramStatus>().Select(s => $"{s} {result.Count(s)}")) + ".");
        return result;
    }

    internal static IReadOnlyList<CheckedProgram> Combine(IReadOnlyList<InstalledProgram> programs, IReadOnlyList<WingetProgram> recognised, AppList list, OwnUpdaters updaters) =>
        OncePerProgram(programs, recognised)
            .Select(p => Check(p, Match(p, recognised), list, updaters))
            .OrderBy(p => p.Status)
            .ThenBy(p => p.Program.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

    /// <summary>
    /// Some programs are in both of Windows' lists: once for the program, and once for a small package that adds it to
    /// the right-click menu or the Start menu. The package often has a version of its own, such as 1.0.0.0 for
    /// Notepad++, so counting it as a program would be wrong as well as confusing.
    /// </summary>
    private static IReadOnlyList<InstalledProgram> OncePerProgram(IReadOnlyList<InstalledProgram> programs, IReadOnlyList<WingetProgram> recognised)
    {
        var once = programs
            .GroupBy(p => (Name: p.Name.ToUpperInvariant(), p.Version))
            .Select(g => (g.FirstOrDefault(p => p.Source == ProgramSource.MicrosoftStore) ?? g.First()) with { Keys = g.SelectMany(p => p.Keys).ToList() })
            .ToList();

        foreach (var package in once.Where(p => p.Source == ProgramSource.Package).ToList())
        {
            // A package winget knows by its own name is a program in its own right.
            if (recognised.Any(w => w.PackageFamilyNames.Any(name => package.Keys.Contains(name, StringComparer.OrdinalIgnoreCase))))
            {
                continue;
            }

            var program = once.FindIndex(p => p.Source == ProgramSource.Installer && IsHelperFor(package.Name, p.Name));
            if (program >= 0)
            {
                once[program] = once[program] with { Keys = [.. once[program].Keys, .. package.Keys] };
                once.Remove(package);
            }
        }

        return once;
    }

    /// <summary>
    /// "WinRAR" goes with "WinRAR 7.13 (64-bit)", and "OneDrive" with "Microsoft OneDrive". "Microsoft Edge" doesn't
    /// go with "Microsoft Edge WebView2 Runtime", so only a version or something in brackets may follow the name.
    /// </summary>
    private static bool IsHelperFor(string packageName, string programName)
    {
        var package = WithoutMaker(packageName);
        var program = WithoutMaker(programName);
        if (!program.StartsWith(package, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var rest = program[package.Length..];
        return rest.Length == 0 || (rest.Length > 1 && rest[0] == ' ' && (rest[1] == '(' || char.IsAsciiDigit(rest[1])));
    }

    private static string WithoutMaker(string name)
    {
        const string Maker = "Microsoft ";
        return name.StartsWith(Maker, StringComparison.OrdinalIgnoreCase) ? name[Maker.Length..] : name;
    }

    private static CheckedProgram Check(InstalledProgram program, WingetProgram? match, AppList list, OwnUpdaters updaters)
    {
        if (updaters.For(program) is { } updater)
        {
            return new CheckedProgram(program, ProgramStatus.UpdatesItself) { Updater = updater };
        }

        // Drivers have their own rules and their own check, so what winget says about them isn't used.
        if (program.IsDriver || match?.LatestVersion is null)
        {
            if (!program.IsDriver && list.For(program) is { } entry && FromOwnList(program, entry) is { } answer)
            {
                return answer;
            }

            return new CheckedProgram(program, !program.IsDriver && updaters.IsPart(program) ? ProgramStatus.Part : ProgramStatus.CouldNotCheck);
        }

        var status = match switch
        {
            { InstalledVersion: null } => ProgramStatus.VersionUnknown,
            { HasUpdate: true } => ProgramStatus.UpdateAvailable,
            _ => ProgramStatus.UpToDate,
        };
        return new CheckedProgram(program, status)
        {
            LatestVersion = match.LatestVersion,
            InstallVersion = status == ProgramStatus.UpdateAvailable ? match.InstallVersion : null,
            WingetId = match.Id,
        };
    }

    /// <returns>Null if the installed version isn't made of plain numbers, so there's nothing to compare.</returns>
    private static CheckedProgram? FromOwnList(InstalledProgram program, AppListEntry entry)
    {
        var order = VersionOrder.Compare(program.Version, entry.Version);
        if (program.Version is not null && order is null)
        {
            return null;
        }

        var status = order switch
        {
            null => ProgramStatus.VersionUnknown,
            < 0 => ProgramStatus.UpdateAvailable,
            _ => ProgramStatus.UpToDate,
        };
        return new CheckedProgram(program, status)
        {
            LatestVersion = entry.Version,
            InstallVersion = status == ProgramStatus.UpdateAvailable ? entry.Version : null,
            Entry = entry,
        };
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
