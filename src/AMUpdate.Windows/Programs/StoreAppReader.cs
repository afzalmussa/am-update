using System.Runtime.InteropServices;
using AMUpdate.Core.Logging;
using AMUpdate.Core.Programs;
using Windows.ApplicationModel;
using Windows.Management.Deployment;

namespace AMUpdate.Windows.Programs;

/// <summary>
/// Lists Microsoft Store apps and other Store-style packages for the person signed in. Only reads.
/// Parts of Windows itself, and pieces that other apps share, are left out.
/// </summary>
public sealed class StoreAppReader(IAppLog log) : IInstalledPrograms
{
    // winget's own copy of its catalogue, which Windows lists as if it were an app.
    private const string WingetCatalogueFamily = "Microsoft.Winget.";

    public IReadOnlyList<InstalledProgram> Read()
    {
        var found = new List<InstalledProgram>();
        var partsOfWindows = 0;
        try
        {
            // An empty name means "the person signed in", which doesn't need administrator permission.
            foreach (var package in new PackageManager().FindPackagesForUser(""))
            {
                try
                {
                    if (package.SignatureKind == PackageSignatureKind.System)
                    {
                        partsOfWindows++;
                    }
                    else if (ReadOne(package) is { } program)
                    {
                        found.Add(program);
                    }
                }
                catch (Exception ex) when (IsReadProblem(ex))
                {
                    log.Warning($"Couldn't read a Store app's details: {ex.Message}");
                }
            }
        }
        catch (Exception ex) when (IsReadProblem(ex))
        {
            log.Warning("Couldn't list the Store apps.", ex);
        }

        log.Info($"Windows lists {found.Count} Store apps. Left out {partsOfWindows} parts of Windows.");
        return found;
    }

    private InstalledProgram? ReadOne(Package package)
    {
        if (package.IsFramework || package.IsResourcePackage || package.IsOptional || package.IsBundle)
        {
            return null;
        }

        var id = package.Id;
        if (id.FamilyName.StartsWith(WingetCatalogueFamily, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var name = Text(() => package.DisplayName);
        if (name is null)
        {
            log.Info($"Left out {id.FamilyName}, a Store package with no name of its own.");
            return null;
        }

        var version = id.Version;
        return new InstalledProgram(name, Text(() => package.PublisherDisplayName), $"{version.Major}.{version.Minor}.{version.Build}.{version.Revision}")
        {
            Source = package.SignatureKind == PackageSignatureKind.Store ? ProgramSource.MicrosoftStore : ProgramSource.Package,
            Keys = [id.FamilyName],
        };
    }

    private static string? Text(Func<string> read)
    {
        try
        {
            var text = read()?.Trim();
            // Windows gives back the address of the name, rather than the name, when the app's files are incomplete.
            return string.IsNullOrEmpty(text) || text.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase) ? null : text;
        }
        catch (Exception ex) when (IsReadProblem(ex))
        {
            return null;
        }
    }

    private static bool IsReadProblem(Exception ex) =>
        ex is COMException or UnauthorizedAccessException or IOException or InvalidOperationException or ArgumentException;
}
