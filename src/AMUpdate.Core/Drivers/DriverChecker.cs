using AMUpdate.Core.Logging;
using AMUpdate.Core.Makers;
using AMUpdate.Core.OwnList;
using AMUpdate.Core.Programs;

namespace AMUpdate.Core.Drivers;

/// <summary>What AM Update found out about one device. Every device gets exactly one of these.</summary>
public enum DriverStatus
{
    UpdateAvailable,

    /// <summary>Windows Update has nothing newer, but the maker of the PC or the graphics card does.</summary>
    MakerHasNewer,

    /// <summary>It has no driver, or Windows says it isn't working, and Windows Update has nothing newer for it.</summary>
    NeedsAttention,

    /// <summary>Windows Update has nothing newer. The maker of the PC or the part still might.</summary>
    NothingNewer,

    /// <summary>There's a newer driver, but the person asked not to be offered it.</summary>
    Skipped,

    /// <summary>Firmware and drive controllers, which AM Update never changes.</summary>
    LeftAlone,

    /// <summary>Uses a driver that's part of Windows, so it's updated along with Windows.</summary>
    FromWindows,
}

/// <param name="Count">How many identical devices this stands for, such as two of the same monitor.</param>
public sealed record CheckedDriver(Device Device, DriverStatus Status, OfferedDriver? Offer = null, int Count = 1)
{
    /// <summary>What the maker of the PC or the graphics card has, when it's newer than the driver in use.</summary>
    public MakerDriver? FromMaker { get; init; }
}

/// <param name="WindowsUpdateAnswered">False if Windows Update couldn't be asked, so nothing newer could be found.</param>
public sealed record DriverCheckResult(IReadOnlyList<CheckedDriver> Drivers, bool WindowsUpdateAnswered)
{
    public PcModel? Pc { get; init; }

    public MakerAnswer Maker { get; init; } = MakerAnswer.NoList;

    public int Count(DriverStatus status) => Drivers.Count(d => d.Status == status);
}

public interface IDriverChecker
{
    Task<DriverCheckResult> CheckAsync(CancellationToken cancellationToken = default);
}

/// <summary>Lists every device and compares its driver with what Windows Update and the makers have. Only reads.</summary>
public sealed class DriverChecker(IDeviceList devices, IDriverOffers offers, IMakerDrivers maker, IAppListSource ownList, IAppLog log) : IDriverChecker
{
    public async Task<DriverCheckResult> CheckAsync(CancellationToken cancellationToken = default)
    {
        var asking = offers.FindAsync(cancellationToken);
        var askingMaker = maker.FindAsync(cancellationToken);
        var listing = ownList.ReadAsync(cancellationToken);
        var list = await devices.ReadAsync(cancellationToken).ConfigureAwait(false);
        var offered = await asking.ConfigureAwait(false);
        var fromMaker = await askingMaker.ConfigureAwait(false);
        var graphics = (await listing.ConfigureAwait(false)).Graphics;

        foreach (var offer in offered ?? [])
        {
            var fits = list.Where(d => DriverRules.Fits(d, offer)).ToList();
            log.Info($"Windows Update offers {offer.Title}, class {offer.Class}, dated {offer.Date:yyyy-MM-dd}, by {offer.Provider}, for {string.Join(", ", offer.HardwareIds)}. " +
                     (fits.Count == 0 ? "No device here says it's for it." : $"Fits {string.Join(" and ", fits.Select(d => $"{d.Name} ({d.DriverVersion ?? "no driver"}, {d.DriverDate:yyyy-MM-dd}, newer: {DriverRules.IsNewer(d, offer)}, left alone: {DriverRules.IsLeftAlone(d) || DriverRules.IsLeftAlone(offer)})"))}."));
        }

        var result = new DriverCheckResult(Combine(list, offered ?? [], fromMaker.Drivers, graphics), offered is not null) { Pc = maker.Pc, Maker = fromMaker.Answer };
        foreach (var item in result.Drivers)
        {
            log.Info($"{item.Status}: {item.Device.Name}{(item.Count > 1 ? $" x{item.Count}" : "")}, {item.Device.Class}, driver {item.Device.DriverVersion ?? "none"} of {item.Device.DriverDate:yyyy-MM-dd} by {item.Device.Provider ?? "unknown"}, problem {item.Device.Problem}, offered {item.Offer?.Title ?? "nothing"}, maker has {(item.FromMaker is { } own ? $"{own.Maker} {own.Title} {own.Version} of {own.Date:yyyy-MM-dd}" : "nothing newer")}.");
        }

        log.Info($"Checked {list.Count} devices: {string.Join(", ", Enum.GetValues<DriverStatus>().Select(s => $"{s} {result.Count(s)}"))}.");
        return result;
    }

    internal static IReadOnlyList<CheckedDriver> Combine(
        IReadOnlyList<Device> devices, IReadOnlyList<OfferedDriver> offers, IReadOnlyList<MakerDriver> fromMaker, IReadOnlyList<GraphicsEntry> graphics) =>
        devices
            .Select(d => Check(d, offers, fromMaker, graphics))
            .GroupBy(c => (c.Device.Name, c.Device.DriverVersion, c.Device.Problem, c.Status, c.Offer?.Id, c.FromMaker?.Version))
            .Select(g => g.First() with { Count = g.Count() })
            .OrderBy(c => c.Status)
            .ThenBy(c => c.Device.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

    private static CheckedDriver Check(Device device, IReadOnlyList<OfferedDriver> offers, IReadOnlyList<MakerDriver> fromMaker, IReadOnlyList<GraphicsEntry> graphics)
    {
        if (DriverRules.IsLeftAlone(device))
        {
            return new CheckedDriver(device, DriverStatus.LeftAlone);
        }

        var best = offers
            .Where(o => DriverRules.Fits(device, o) && DriverRules.IsNewer(device, o) && !DriverRules.IsLeftAlone(o))
            .OrderByDescending(o => o.Date)
            .FirstOrDefault();
        var own = NewestFromMaker(device, fromMaker) ?? NewestGraphics(device, graphics);
        if (best is not null || own is not null)
        {
            return new CheckedDriver(device, best is null ? DriverStatus.MakerHasNewer : DriverStatus.UpdateAvailable, best) { FromMaker = own };
        }

        return new CheckedDriver(device, device switch
        {
            { Problem: not 0 } => DriverStatus.NeedsAttention,
            _ when string.Equals(device.Provider, "Microsoft", StringComparison.OrdinalIgnoreCase) => DriverStatus.FromWindows,
            _ => DriverStatus.NothingNewer,
        });
    }

    private static MakerDriver? NewestFromMaker(Device device, IReadOnlyList<MakerDriver> drivers) =>
        drivers
            .Where(d => d.Fits(device) && DriverRules.IsNewer(device, d) && DriverRules.IsLeftAlone(null, d.Title, d.Category) == false)
            .OrderBy(d => d.Version, Comparer<string>.Create((a, b) => VersionOrder.Compare(a, b) ?? 0))
            .ThenBy(d => d.Date)
            .LastOrDefault();

    private static MakerDriver? NewestGraphics(Device device, IReadOnlyList<GraphicsEntry> graphics) =>
        DriverRules.NvidiaVersion(device) is { } current
        && graphics.FirstOrDefault(g => g.Fits(device.Name)) is { } entry
        && VersionOrder.Compare(entry.Version, current) > 0
            ? new MakerDriver(entry.Maker, "Graphics driver", entry.Version, null, [])
            : null;
}
