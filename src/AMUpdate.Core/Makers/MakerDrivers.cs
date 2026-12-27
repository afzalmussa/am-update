using AMUpdate.Core.Drivers;

namespace AMUpdate.Core.Makers;

/// <summary>A driver on the maker's own list for this model.</summary>
/// <param name="Maker">Such as "Dell".</param>
/// <param name="HardwareIds">The devices it's for. A longer id on the PC that starts with one of these fits too.</param>
public sealed record MakerDriver(string Maker, string Title, string Version, DateOnly? Date, IReadOnlyList<string> HardwareIds)
{
    /// <summary>What it is, for deciding what to leave alone, such as "Storage".</summary>
    public string? Category { get; init; }

    public bool Fits(Device device) =>
        HardwareIds.Any(id => device.HardwareIds.Any(own => own.StartsWith(id, StringComparison.OrdinalIgnoreCase) && (own.Length == id.Length || own[id.Length] == '&')));
}

/// <summary>How asking the maker went.</summary>
public enum MakerAnswer
{
    /// <summary>The maker's list for this model was read.</summary>
    Checked,

    /// <summary>The maker has no list the app can read, or this model isn't on it.</summary>
    NoList,

    /// <summary>There should be a list, but it couldn't be read just now.</summary>
    Failed,
}

public sealed record MakerCheck(MakerAnswer Answer, IReadOnlyList<MakerDriver> Drivers)
{
    public static MakerCheck None { get; } = new(MakerAnswer.NoList, []);
}

/// <summary>Reads one PC maker's list of drivers. Only reads, and only sends which model it's asking about.</summary>
public interface IMakerList
{
    bool Covers(PcModel pc);

    Task<MakerCheck> ReadAsync(PcModel pc, CancellationToken cancellationToken = default);
}

/// <summary>Picks the list for this PC, if there is one.</summary>
public interface IMakerDrivers
{
    PcModel Pc { get; }

    Task<MakerCheck> FindAsync(CancellationToken cancellationToken = default);
}

/// <summary>Opens the .cab files Dell packs its lists in.</summary>
public interface ICabinet
{
    /// <returns>The one file inside.</returns>
    Task<byte[]> OpenAsync(byte[] cabinet, CancellationToken cancellationToken = default);
}
