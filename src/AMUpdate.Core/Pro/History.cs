using AMUpdate.Core.DriverInstalls;
using AMUpdate.Core.Logging;

namespace AMUpdate.Core.Pro;

public enum HistoryKind
{
    Program,
    Driver,
    WeeklyCheck,
}

/// <summary>One thing AM Update did on this PC, or tried to.</summary>
/// <param name="Result">What the screen said about it.</param>
public sealed record HistoryEntry(DateTimeOffset When, HistoryKind Kind, string Name, string Result)
{
    public string? From { get; init; }

    public string? To { get; init; }

    /// <summary>The restore point made before a driver was installed.</summary>
    public RestorePoint? Point { get; init; }
}

/// <summary>Everything AM Update installed on this PC, newest first. It's kept on this PC and nowhere else.</summary>
public sealed class History(string path, IAppLog log)
{
    /// <summary>Several years' worth for most people. The oldest go first.</summary>
    public const int Most = 1000;

    private readonly JsonFile<List<HistoryEntry>> _file = new(path, log);

    public event Action? Changed;

    public IReadOnlyList<HistoryEntry> Read() => _file.Read();

    public void Add(HistoryEntry entry)
    {
        _file.Write([entry, .. _file.Read().Take(Most - 1)]);
        Changed?.Invoke();
    }

    /// <summary>The restore point to go back to for the newest driver that was installed, or null.</summary>
    public RestorePoint? LastPoint() => Read().FirstOrDefault(e => e.Point is not null)?.Point;
}
