using AMUpdate.Core.Logging;
using AMUpdate.Core.Platform;
using AMUpdate.Core.Programs;

namespace AMUpdate.UI.Tests;

internal sealed class MemoryLog : IAppLog
{
    public List<string> Lines { get; } = [];

    public string LogDirectory => "logs";

    public string CurrentLogFile => Path.Combine(LogDirectory, "update-2026-12-27.log");

    public void Write(LogLevel level, string message, Exception? exception = null)
    {
        lock (Lines)
        {
            Lines.Add($"{level}: {message}{(exception is null ? "" : $" {exception}")}");
        }
    }
}

internal sealed class FakeShell : IShell
{
    public List<string> Opened { get; } = [];

    public void OpenFolder(string path) => Opened.Add(path);

    public void OpenFile(string path) => Opened.Add(path);

    public void OpenWebsite(string address) => Opened.Add(address);
}

internal sealed class FakeChecker : IProgramChecker
{
    public CheckResult Result { get; set; } = new(Samples.Programs, true);

    public Exception? Problem { get; set; }

    /// <summary>Holds the check open, so a test can look at the screen while it runs.</summary>
    public TaskCompletionSource? Gate { get; set; }

    public async Task<CheckResult> CheckAsync(CancellationToken cancellationToken = default)
    {
        if (Gate is not null)
        {
            await Gate.Task;
        }

        return Problem is null ? Result : throw Problem;
    }
}

internal static class Samples
{
    public static IReadOnlyList<CheckedProgram> Programs { get; } =
    [
        Item("7-Zip 24.08 (x64)", "Igor Pavlov", "24.08", ProgramStatus.UpdateAvailable, "25.01"),
        Item("VLC media player", "VideoLAN", "3.0.20", ProgramStatus.UpdateAvailable, "3.0.21"),
        Item("Label Maker", "Small Tools Ltd", null, ProgramStatus.VersionUnknown, "5.1", "https://www.example.com/label-maker"),
        Item("Realtek High Definition Audio Driver", "Realtek Semiconductor Corp.", "6.0.9549.1", ProgramStatus.CouldNotCheck, driver: true),
        Item("Village Accounts 2019", "Village Software", "19.2", ProgramStatus.CouldNotCheck, website: "https://www.example.org/"),
        Item("Stardew Valley", "ConcernedApe", null, ProgramStatus.UpdatesItself, updater: "Steam"),
        Item("Windows Calculator", "Microsoft Corporation", "11.2502.2.0", ProgramStatus.UpdatesItself, updater: "the Microsoft Store"),
        Item("Mozilla Firefox (x64 en-GB)", "Mozilla", "146.0", ProgramStatus.UpToDate, "146.0"),
        Item("Mozilla Maintenance Service", "Mozilla", "146.0", ProgramStatus.Part),
    ];

    private static CheckedProgram Item(string name, string publisher, string? version, ProgramStatus status, string? latest = null,
        string? website = null, string? updater = null, bool driver = false) =>
        new(new InstalledProgram(name, publisher, version) { Website = website, IsDriver = driver }, status) { LatestVersion = latest, Updater = updater };
}
