using System.Runtime.InteropServices;
using AMUpdate.Core.Logging;
using AMUpdate.Core.Programs;
using Microsoft.Management.Deployment;
using WinRT;

namespace AMUpdate.Windows.Programs;

/// <summary>
/// Asks winget through the interface Microsoft provides for other programs, not by reading what it prints,
/// because the printed table cuts long names and ids short. Only the winget catalogue is used, not the
/// Microsoft Store one, because the Store updates its own apps.
/// </summary>
public sealed class WingetCatalogue(IAppLog log) : IWingetCatalogue
{
    private const string CatalogueName = "winget";

    // The first check downloads the catalogue, which can be slow on a poor connection.
    private static readonly TimeSpan Limit = TimeSpan.FromMinutes(4);

    public async Task<IReadOnlyList<WingetProgram>?> ReadAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            return await Task.Run(Read, cancellationToken).WaitAsync(Limit, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is COMException or TimeoutException or InvalidCastException or UnauthorizedAccessException or InvalidOperationException
                                       or FileNotFoundException or NotImplementedException)
        {
            log.Warning("winget isn't available on this PC, or didn't answer.", ex);
            return null;
        }
    }

    private IReadOnlyList<WingetProgram>? Read()
    {
        using var description = WingetDescription.Place(Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory, log);
        var manager = WingetFactory.CreateManager();
        var catalogue = manager.GetPackageCatalogByName(CatalogueName);
        if (catalogue is null)
        {
            log.Warning("winget is on this PC, but its usual catalogue has been removed.");
            return null;
        }

        // Start from what's installed, and let winget match each program to its catalogue.
        var options = WingetFactory.CreateCompositeOptions();
        options.Catalogs.Add(catalogue);
        options.CompositeSearchBehavior = CompositeSearchBehavior.LocalCatalogs;
        var connection = manager.CreateCompositePackageCatalog(options).Connect();
        if (connection.Status != ConnectResultStatus.Ok)
        {
            log.Warning($"winget couldn't open its catalogue: {connection.Status}.");
            return null;
        }

        var everything = WingetFactory.CreateFilter();
        everything.Field = PackageMatchField.Id;
        everything.Option = PackageFieldMatchOption.StartsWithCaseInsensitive;
        everything.Value = "";
        var search = WingetFactory.CreateFindOptions();
        search.Filters.Add(everything);
        var answer = connection.PackageCatalog.FindPackages(search);
        if (answer.Status != FindPackagesResultStatus.Ok)
        {
            log.Warning($"winget couldn't list the installed programs: {answer.Status}.");
            return null;
        }

        var found = new List<WingetProgram>();
        var matches = answer.Matches;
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
            ProductCodes = [.. installed.ProductCodes],
            PackageFamilyNames = [.. installed.PackageFamilyNames],
        };
    }

    private static string? Version(string? version) =>
        string.IsNullOrWhiteSpace(version) || version.Equals("Unknown", StringComparison.OrdinalIgnoreCase) ? null : version.Trim();
}

/// <summary>Starts winget's own objects. The ids are the ones Microsoft publishes in the winget source code.</summary>
internal static class WingetFactory
{
    private const uint LocalServer = 0x4;

    // Needed when the app happens to be running as administrator, because winget is installed per person.
    private const uint AllowLowerTrustRegistration = 0x4000000;

    private static readonly Guid Inspectable = new("AF86E2E0-B12D-4C6A-9C5A-D7AA65101E90");

    public static PackageManager CreateManager() => Create<PackageManager>("C53A4F16-787E-42A4-B304-29EFFB4BF597");

    public static CreateCompositePackageCatalogOptions CreateCompositeOptions() =>
        Create<CreateCompositePackageCatalogOptions>("526534B8-7E46-47C8-8416-B1685C327D37");

    public static FindPackagesOptions CreateFindOptions() => Create<FindPackagesOptions>("572DED96-9C60-4526-8F92-EE7D91D38C1A");

    public static PackageMatchFilter CreateFilter() => Create<PackageMatchFilter>("D02C9DAF-99DC-429C-B503-4E504E4AB000");

    private static T Create<T>(string classId)
    {
        var id = new Guid(classId);
        var context = Environment.IsPrivilegedProcess ? LocalServer | AllowLowerTrustRegistration : LocalServer;
        Marshal.ThrowExceptionForHR(CoCreateInstance(in id, IntPtr.Zero, context, in Inspectable, out var instance));
        try
        {
            return MarshalGeneric<T>.FromAbi(instance);
        }
        finally
        {
            Marshal.Release(instance);
        }
    }

    [DllImport("ole32.dll", ExactSpelling = true)]
    private static extern int CoCreateInstance(in Guid classId, IntPtr outer, uint context, in Guid interfaceId, out IntPtr instance);
}
