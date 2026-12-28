using System.Runtime.InteropServices;
using AMUpdate.Core.Logging;
using Microsoft.Management.Deployment;
using Windows.Foundation;
using WinRT;

namespace AMUpdate.Windows.Programs;

/// <summary>A conversation with winget. Keep it until the last answer has been used, then dispose of it.</summary>
internal sealed class WingetSession : IDisposable
{
    private const string CatalogueName = "winget";

    private readonly WingetDescription _description;
    private readonly PackageCatalogInfo _catalogue;

    private WingetSession(WingetDescription description, PackageManager manager, PackageCatalogInfo catalogue, PackageCatalog installed)
    {
        _description = description;
        _catalogue = catalogue;
        Manager = manager;
        Installed = installed;
    }

    public PackageManager Manager { get; }

    /// <summary>What's installed on this PC, with winget's match for each program in its catalogue.</summary>
    public PackageCatalog Installed { get; }

    /// <summary>True for the errors that mean winget is missing or not working, rather than a mistake in this app.</summary>
    public static bool IsProblem(Exception ex) =>
        ex is COMException or TimeoutException or InvalidCastException or UnauthorizedAccessException or InvalidOperationException
            or FileNotFoundException or NotImplementedException;

    /// <returns>Null if winget's catalogue couldn't be opened. The reason is in the log.</returns>
    public static WingetSession? Open(IAppLog log)
    {
        var description = WingetDescription.Place(Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory, log);
        try
        {
            var manager = WingetFactory.CreateManager();
            var catalogue = manager.GetPackageCatalogByName(CatalogueName);
            if (catalogue is null)
            {
                log.Warning("winget is on this PC, but its usual catalogue has been removed.");
                description.Dispose();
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
                description.Dispose();
                return null;
            }

            return new WingetSession(description, manager, catalogue.Info, connection.PackageCatalog);
        }
        catch
        {
            description.Dispose();
            throw;
        }
    }

    /// <summary>Finds installed programs by winget's id. An empty id with "starts with" finds them all.</summary>
    public IReadOnlyList<MatchResult> Find(string id, PackageFieldMatchOption option, IAppLog log)
    {
        var filter = WingetFactory.CreateFilter();
        filter.Field = PackageMatchField.Id;
        filter.Option = option;
        filter.Value = id;
        var search = WingetFactory.CreateFindOptions();
        search.Filters.Add(filter);
        var answer = Installed.FindPackages(search);
        if (answer.Status != FindPackagesResultStatus.Ok)
        {
            throw new InvalidOperationException($"winget couldn't list the installed programs: {answer.Status}.");
        }

        return InOrder(answer.Matches);
    }

    /// <summary>
    /// What winget is installing now or has queued, for any app. winget runs on its own, so this includes an installer that
    /// was still open when AM Update was last closed.
    /// </summary>
    public IReadOnlyList<CatalogPackage> Unfinished()
    {
        var connection = Manager.GetLocalPackageCatalog(LocalPackageCatalog.InstallingPackages).Connect();
        if (connection.Status != ConnectResultStatus.Ok)
        {
            return [];
        }

        var filter = WingetFactory.CreateFilter();
        filter.Field = PackageMatchField.Id;
        filter.Option = PackageFieldMatchOption.StartsWithCaseInsensitive;
        filter.Value = "";
        var search = WingetFactory.CreateFindOptions();
        search.Filters.Add(filter);
        return InOrder(connection.PackageCatalog.FindPackages(search).Matches).Select(m => m.CatalogPackage).ToList();
    }

    /// <summary>An install that's already going on. Cancelling it makes winget stop waiting, but doesn't close the installer.</summary>
    /// <returns>Null if winget isn't installing it any more.</returns>
    public IAsyncOperationWithProgress<InstallResult, InstallProgress>? Follow(CatalogPackage package) => Manager.GetInstallProgress(package, _catalogue);

    /// <summary>winget's lists of its own objects can only be read by position. A foreach over one fails.</summary>
    public static IReadOnlyList<T> InOrder<T>(IReadOnlyList<T> list)
    {
        var items = new T[list.Count];
        for (var i = 0; i < items.Length; i++)
        {
            items[i] = list[i];
        }

        return items;
    }

    public void Dispose() => _description.Dispose();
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

    public static InstallOptions CreateInstallOptions() => Create<InstallOptions>("1095F097-EB96-453B-B4E6-1613637F3B14");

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
