namespace AMUpdate.Core.Programs;

/// <summary>A program winget recognises on this PC, with what its catalogue says about it.</summary>
/// <param name="Id">The catalogue's exact name for it, such as "Mozilla.Firefox".</param>
/// <param name="LatestVersion">The newest version in the catalogue, or null if the catalogue doesn't say.</param>
/// <param name="HasUpdate">winget's own answer to whether the installed version is older than the newest one.</param>
public sealed record WingetProgram(string Id, string InstalledName, string? InstalledVersion, string? LatestVersion, bool HasUpdate)
{
    /// <summary>The version winget can install over the copy on this PC, or null if it can't. Not always the newest one.</summary>
    public string? InstallVersion { get; init; }

    /// <summary>The program's entries in Windows' list of installed programs.</summary>
    public IReadOnlyList<string> ProductCodes { get; init; } = [];

    /// <summary>Set for Store-style packages.</summary>
    public IReadOnlyList<string> PackageFamilyNames { get; init; } = [];
}

/// <summary>
/// Asks winget, the app installer that comes with Windows 10 and 11, which installed programs it recognises.
/// The comparison happens on this PC against a copy of the catalogue, so the list of programs isn't sent anywhere.
/// </summary>
public interface IWingetCatalogue
{
    /// <returns>Null if winget isn't on this PC or couldn't answer.</returns>
    Task<IReadOnlyList<WingetProgram>?> ReadAsync(CancellationToken cancellationToken = default);
}
