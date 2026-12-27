using AMUpdate.Core.Logging;

namespace AMUpdate.Core.Drivers;

/// <summary>What AM Update found out about one device. Every device gets exactly one of these.</summary>
public enum DriverStatus
{
    UpdateAvailable,

    /// <summary>It has no driver, or Windows says it isn't working, and Windows Update has nothing newer for it.</summary>
    NeedsAttention,

    /// <summary>Windows Update has nothing newer. The maker of the PC or the part still might.</summary>
    NothingNewer,

    /// <summary>Firmware and drive controllers, which AM Update never changes.</summary>
    LeftAlone,

    /// <summary>Uses a driver that's part of Windows, so it's updated along with Windows.</summary>
    FromWindows,
}

/// <param name="Count">How many identical devices this stands for, such as two of the same monitor.</param>
public sealed record CheckedDriver(Device Device, DriverStatus Status, OfferedDriver? Offer = null, int Count = 1);

/// <param name="WindowsUpdateAnswered">False if Windows Update couldn't be asked, so nothing newer could be found.</param>
public sealed record DriverCheckResult(IReadOnlyList<CheckedDriver> Drivers, bool WindowsUpdateAnswered)
{
    public int Count(DriverStatus status) => Drivers.Count(d => d.Status == status);
}

public interface IDriverChecker
{
    Task<DriverCheckResult> CheckAsync(CancellationToken cancellationToken = default);
}

/// <summary>Lists every device and compares its driver with what Windows Update offers. Only reads.</summary>
public sealed class DriverChecker(IDeviceList devices, IDriverOffers offers, IAppLog log) : IDriverChecker
{
    public async Task<DriverCheckResult> CheckAsync(CancellationToken cancellationToken = default)
    {
        var asking = offers.FindAsync(cancellationToken);
        var list = await devices.ReadAsync(cancellationToken).ConfigureAwait(false);
        var offered = await asking.ConfigureAwait(false);

        foreach (var offer in offered ?? [])
        {
            var fits = list.Where(d => DriverRules.Fits(d, offer)).ToList();
            log.Info($"Windows Update offers {offer.Title}, class {offer.Class}, dated {offer.Date:yyyy-MM-dd}, by {offer.Provider}, for {string.Join(", ", offer.HardwareIds)}. " +
                     (fits.Count == 0 ? "No device here says it's for it." : $"Fits {string.Join(" and ", fits.Select(d => $"{d.Name} ({d.DriverVersion ?? "no driver"}, {d.DriverDate:yyyy-MM-dd}, newer: {DriverRules.IsNewer(d, offer)}, left alone: {DriverRules.IsLeftAlone(d) || DriverRules.IsLeftAlone(offer)})"))}."));
        }

        var result = new DriverCheckResult(Combine(list, offered ?? []), offered is not null);
        foreach (var item in result.Drivers)
        {
            log.Info($"{item.Status}: {item.Device.Name}{(item.Count > 1 ? $" x{item.Count}" : "")}, {item.Device.Class}, driver {item.Device.DriverVersion ?? "none"} of {item.Device.DriverDate:yyyy-MM-dd} by {item.Device.Provider ?? "unknown"}, problem {item.Device.Problem}, offered {item.Offer?.Title ?? "nothing"}.");
        }

        log.Info($"Checked {list.Count} devices: {string.Join(", ", Enum.GetValues<DriverStatus>().Select(s => $"{s} {result.Count(s)}"))}.");
        return result;
    }

    internal static IReadOnlyList<CheckedDriver> Combine(IReadOnlyList<Device> devices, IReadOnlyList<OfferedDriver> offers) =>
        devices
            .Select(d => Check(d, offers))
            .GroupBy(c => (c.Device.Name, c.Device.DriverVersion, c.Device.Problem, c.Status, c.Offer?.Id))
            .Select(g => g.First() with { Count = g.Count() })
            .OrderBy(c => c.Status)
            .ThenBy(c => c.Device.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

    private static CheckedDriver Check(Device device, IReadOnlyList<OfferedDriver> offers)
    {
        if (DriverRules.IsLeftAlone(device))
        {
            return new CheckedDriver(device, DriverStatus.LeftAlone);
        }

        var best = offers
            .Where(o => DriverRules.Fits(device, o) && DriverRules.IsNewer(device, o) && !DriverRules.IsLeftAlone(o))
            .OrderByDescending(o => o.Date)
            .FirstOrDefault();
        if (best is not null)
        {
            return new CheckedDriver(device, DriverStatus.UpdateAvailable, best);
        }

        return new CheckedDriver(device, device switch
        {
            { Problem: not 0 } => DriverStatus.NeedsAttention,
            _ when string.Equals(device.Provider, "Microsoft", StringComparison.OrdinalIgnoreCase) => DriverStatus.FromWindows,
            _ => DriverStatus.NothingNewer,
        });
    }
}
