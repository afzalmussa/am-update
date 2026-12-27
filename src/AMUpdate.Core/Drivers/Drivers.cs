namespace AMUpdate.Core.Drivers;

/// <summary>One of the PC's own parts, or something plugged into it, as Device Manager lists it.</summary>
/// <param name="Id">Windows' own name for this exact device.</param>
/// <param name="Class">The kind of device, in Windows' words, such as "Display" or "Net".</param>
public sealed record Device(string Id, string Name, string? Class)
{
    public string? DriverVersion { get; init; }

    public DateOnly? DriverDate { get; init; }

    /// <summary>Who wrote the driver. "Microsoft" for the ones that come with Windows.</summary>
    public string? Provider { get; init; }

    /// <summary>Device Manager's code when something is wrong with it, or 0. 28 means it has no driver.</summary>
    public int Problem { get; init; }

    /// <summary>What the device calls itself. A driver says which of these it's for.</summary>
    public IReadOnlyList<string> HardwareIds { get; init; } = [];

    public bool HasNoDriver => Problem == 28;
}

/// <summary>A driver Windows Update offers for this PC.</summary>
/// <param name="Id">Windows Update's own name for it, with its revision.</param>
/// <param name="Title">Such as "Realtek - MEDIA - 6.0.9669.1".</param>
public sealed record OfferedDriver(string Id, int Revision, string Title)
{
    public IReadOnlyList<string> HardwareIds { get; init; } = [];

    public string? Class { get; init; }

    public string? Provider { get; init; }

    public DateOnly? Date { get; init; }

    /// <summary>In bytes, or null if Windows Update doesn't say.</summary>
    public long? Size { get; init; }

    /// <summary>Windows Update only gives a driver's version at the end of its title.</summary>
    public string? Version => Title.Split(" - ")[^1].Trim() is var last && IsVersion(last) ? last : null;

    private static bool IsVersion(string text) => text.Contains('.', StringComparison.Ordinal) && Programs.VersionOrder.Compare(text, text) == 0;
}

/// <summary>Lists the devices in and connected to this PC. Only reads.</summary>
public interface IDeviceList
{
    Task<IReadOnlyList<Device>> ReadAsync(CancellationToken cancellationToken = default);
}

/// <summary>Asks Windows Update which drivers it has for this PC. Doesn't download or install anything.</summary>
public interface IDriverOffers
{
    /// <returns>Null if Windows Update didn't answer.</returns>
    Task<IReadOnlyList<OfferedDriver>?> FindAsync(CancellationToken cancellationToken = default);
}
