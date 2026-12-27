using System.Runtime.InteropServices;
using AMUpdate.Core.Logging;
using AMUpdate.Core.Programs;
using Microsoft.Management.Deployment;

namespace AMUpdate.Windows.Programs;

/// <summary>
/// Asks winget through the interface Microsoft provides for other programs, not by reading what it prints,
/// because the printed table cuts long names and ids short. Only the winget catalogue is used, not the
/// Microsoft Store one, because the Store updates its own apps.
/// </summary>
public sealed class WingetCatalogue(IAppLog log) : IWingetCatalogue
{
    // The first check downloads the catalogue, which can be slow on a poor connection.
    private static readonly TimeSpan Limit = TimeSpan.FromMinutes(4);

    public async Task<IReadOnlyList<WingetProgram>?> ReadAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            return await Task.Run(Read, cancellationToken).WaitAsync(Limit, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (WingetSession.IsProblem(ex))
        {
            log.Warning("winget isn't available on this PC, or didn't answer.", ex);
            return null;
        }
    }

    private IReadOnlyList<WingetProgram>? Read()
    {
        using var session = WingetSession.Open(log);
        if (session is null)
        {
            return null;
        }

        var found = new List<WingetProgram>();
        var matches = session.Find("", PackageFieldMatchOption.StartsWithCaseInsensitive, log);
        for (var i = 0; i < matches.Count; i++)
        {
            try
            {
                var package = matches[i].CatalogPackage;
                if (ReadOne(package) is { } program)
                {
                    found.Add(program);
                }
                else
                {
                    log.Info($"winget has no match for {package.Id}.");
                }
            }
            catch (Exception ex) when (ex is COMException or InvalidCastException)
            {
                log.Warning($"winget couldn't give the details of one program: {ex.Message}");
            }
        }

        log.Info($"winget listed {matches.Count} installed items and recognised {found.Count} of them.");
        return found;
    }

    /// <returns>Null if the program isn't in winget's catalogue.</returns>
    private static WingetProgram? ReadOne(CatalogPackage package)
    {
        if (package.InstalledVersion is not { } installed || package.AvailableVersions.Count == 0)
        {
            return null;
        }

        // The newest is always first. winget also has a "suits this PC" answer, but it calls a program up to date
        // when the newest version only comes with a different kind of installer.
        var latest = Version(package.AvailableVersions[0].Version);
        return new WingetProgram(
            package.Id,
            installed.DisplayName,
            Version(installed.Version),
            latest,
            latest is not null && installed.CompareToVersion(latest) == CompareResult.Lesser)
        {
            InstallVersion = package.IsUpdateAvailable ? Version(package.DefaultInstallVersion?.Version) : null,
            ProductCodes = [.. installed.ProductCodes],
            PackageFamilyNames = [.. installed.PackageFamilyNames],
        };
    }

    private static string? Version(string? version) =>
        string.IsNullOrWhiteSpace(version) || version.Equals("Unknown", StringComparison.OrdinalIgnoreCase) ? null : version.Trim();
}
