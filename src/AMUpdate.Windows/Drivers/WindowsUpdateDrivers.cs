using System.Runtime.InteropServices;
using AMUpdate.Core.Drivers;
using AMUpdate.Core.Logging;
using Microsoft.CSharp.RuntimeBinder;

namespace AMUpdate.Windows.Drivers;

/// <summary>
/// Asks the Windows Update that's part of Windows which drivers it has for this PC. It's the same question Settings
/// asks for its optional updates. Whatever a workplace has set up for its PCs is respected.
/// </summary>
public sealed class WindowsUpdateDrivers(IAppLog log) : IDriverOffers
{
    // Drivers the person chose to hide in Windows are left hidden.
    internal const string Question = "IsInstalled=0 and IsHidden=0 and Type='Driver'";

    public Task<IReadOnlyList<OfferedDriver>?> FindAsync(CancellationToken cancellationToken = default) => Task.Run(Find, cancellationToken);

    private IReadOnlyList<OfferedDriver>? Find()
    {
        try
        {
            dynamic searcher = OpenSession().CreateUpdateSearcher();
            var answer = searcher.Search(Question);
            log.Info($"Windows Update answered with result {(int)answer.ResultCode} and {(int)answer.Updates.Count} drivers.");
            var found = new List<OfferedDriver>();
            for (var i = 0; i < answer.Updates.Count; i++)
            {
                found.Add(ReadOne(answer.Updates.Item(i)));
            }

            return found;
        }
        catch (Exception ex) when (IsProblem(ex))
        {
            log.Error("Windows Update couldn't be asked about drivers.", ex);
            return null;
        }
    }

    internal static bool IsProblem(Exception ex) => ex is COMException or RuntimeBinderException or InvalidOperationException or UnauthorizedAccessException or InvalidCastException;

    internal static dynamic OpenSession()
    {
        var type = Type.GetTypeFromProgID("Microsoft.Update.Session") ?? throw new InvalidOperationException("Windows Update isn't on this PC.");
        dynamic session = Activator.CreateInstance(type) ?? throw new InvalidOperationException("Windows Update didn't start.");
        session.ClientApplicationID = "AM Update";
        return session;
    }

    internal static OfferedDriver ReadOne(dynamic update)
    {
        var ids = new List<string>();
        if ((string?)update.DriverHardwareID is { Length: > 0 } main)
        {
            ids.Add(main);
        }

        // One download can hold drivers for several devices.
        try
        {
            var entries = update.WindowsDriverUpdateEntries;
            for (var i = 0; i < entries.Count; i++)
            {
                ids.Add((string)entries.Item(i).DriverHardwareID);
            }
        }
        catch (Exception ex) when (IsProblem(ex))
        {
            // Older versions of Windows only give the first one.
        }

        return new OfferedDriver((string)update.Identity.UpdateID, (int)update.Identity.RevisionNumber, (string)update.Title)
        {
            HardwareIds = ids.Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
            Class = (string?)update.DriverClass,
            Provider = (string?)update.DriverProvider,
            Date = DateOnly.FromDateTime((DateTime)update.DriverVerDate),
            Size = (long)(decimal)update.MaxDownloadSize is var size and > 0 ? size : null,
        };
    }
}
