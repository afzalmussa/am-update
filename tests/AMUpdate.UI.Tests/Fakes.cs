using AMUpdate.Core.DriverInstalls;
using AMUpdate.Core.Configuration;
using AMUpdate.Core.Drivers;
using AMUpdate.Core.Licensing;
using AMUpdate.Core.Logging;
using AMUpdate.Core.Makers;
using AMUpdate.Core.Platform;
using AMUpdate.Core.Pro;
using AMUpdate.Core.Programs;
using AMUpdate.Core.Updates;
using AMUpdate.Services;
using AMUpdate.ViewModels;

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

    public void OpenSettings(string address) => Opened.Add(address);

    public void OpenDeviceManager() => Opened.Add("Device Manager");

    public void OpenSystemRestore() => Opened.Add("System Restore");

    public void Restart() => Opened.Add("Restart");

    /// <summary>False when the PC has no email program.</summary>
    public bool HasEmail { get; set; } = true;

    public bool OpenEmail(string address)
    {
        Opened.Add(address);
        return HasEmail;
    }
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

internal sealed class FakeDriverChecker : IDriverChecker
{
    public DriverCheckResult Result { get; set; } = new(Samples.Drivers, true)
    {
        Pc = new PcModel("LENOVO", "Legion Pro 5 16IRX8", "82WK", null, null),
        Maker = MakerAnswer.Checked,
    };

    public Exception? Problem { get; set; }

    public Task<DriverCheckResult> CheckAsync(CancellationToken cancellationToken = default) => Problem is null ? Task.FromResult(Result) : throw Problem;
}

internal sealed class FakeUpdater : IProgramUpdater
{
    public List<string> Updated { get; } = [];

    public UpdateResult Result { get; set; } = new(UpdateOutcome.Updated);

    /// <summary>One that doesn't work, when the others do.</summary>
    public string? Broken { get; set; }

    /// <summary>False when the update has gone by the time the person clicks.</summary>
    public bool IsThere { get; set; } = true;

    /// <summary>Holds the download open, so a test can look at the screen while it runs.</summary>
    public TaskCompletionSource? Gate { get; set; }

    public UpdateProgress Step { get; set; } = new(UpdateStage.Downloading, 40);

    public Task<UpdateOffer?> PrepareAsync(CheckedProgram program, CancellationToken cancellationToken = default) =>
        Task.FromResult(IsThere ? new UpdateOffer(program, program.InstallVersion!, "https://www.example.com/terms") : null);

    public async Task<UpdateResult> UpdateAsync(UpdateOffer offer, IProgress<UpdateProgress> progress, CancellationToken cancellationToken = default, CancellationToken leave = default)
    {
        Updated.Add(offer.Program.Program.Name);
        if (offer.Program.Program.Name == Broken)
        {
            return new UpdateResult(UpdateOutcome.InUse);
        }

        progress.Report(Step);
        if (Gate is not null)
        {
            try
            {
                using var either = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, leave);
                await Gate.Task.WaitAsync(either.Token);
            }
            catch (OperationCanceledException) when (leave.IsCancellationRequested)
            {
                Gate = null;
                if (Step.Behind is not null)
                {
                    Step = new(UpdateStage.Downloading, 40);
                    return new UpdateResult(UpdateOutcome.WayCleared);
                }

                return new UpdateResult(UpdateOutcome.LeftRunning);
            }
            catch (OperationCanceledException)
            {
                return new UpdateResult(UpdateOutcome.Cancelled);
            }
        }

        return Result;
    }
}

internal sealed class FakeDriverUpdater : IDriverUpdater
{
    public List<DriverRequest> Installed { get; } = [];

    public DriverOutcome Outcome { get; set; } = DriverOutcome.Installed;

    /// <summary>Asked before anything else, when a test wants a question.</summary>
    public DriverQuestion? Question { get; set; }

    /// <summary>Holds the download open, so a test can look at the screen while it runs.</summary>
    public TaskCompletionSource? Gate { get; set; }

    public async Task<DriverRun> InstallAsync(IReadOnlyList<DriverRequest> wanted, IDriverTalk talk, CancellationToken stop = default)
    {
        if (Question is { } question && await talk.AskAsync(question, "The terms.") == false)
        {
            return DriverRun.All(wanted, DriverOutcome.ProtectionOff);
        }

        Installed.AddRange(wanted);
        foreach (var driver in wanted)
        {
            talk.Report(new DriverProgress(driver.Id, DriverStage.Downloading));
        }

        if (Gate is not null)
        {
            await Gate.Task;
        }

        return stop.IsCancellationRequested
            ? DriverRun.All(wanted, DriverOutcome.NotStarted)
            : DriverRun.All(wanted, Outcome) with { Point = new RestorePoint(7, RestorePointMaker.Description, new DateTimeOffset(2026, 12, 27, 14, 5, 0, TimeSpan.Zero)) };
    }
}

internal sealed class FakeDialogs : IDialogService
{
    public bool Answer { get; set; } = true;

    public List<string> Asked { get; } = [];

    public List<string> Messages { get; } = [];

    public DialogLink? Link { get; private set; }

    public int LicenceShown { get; private set; }

    public void ShowLicence() => LicenceShown++;

    public void ShowMessage(string title, string message) => Messages.Add(title);

    public bool Confirm(string heading, string body, string yesText, string noText, DialogLink? link = null)
    {
        Asked.Add($"{heading}\n{body}");
        Link = link;
        return Answer;
    }
}

internal sealed class FakeWeekly : IWeeklyCheckSchedule
{
    public bool IsOn { get; set; }

    /// <summary>False when Windows won't have the change.</summary>
    public bool Works { get; set; } = true;

    public int KeptUpToDate { get; private set; }

    public WeeklyCheckStatus Read() => new(IsOn, IsOn ? new DateTimeOffset(2027, 1, 3, 12, 0, 0, TimeSpan.Zero) : null);

    public bool TurnOn() => Change(true);

    public bool TurnOff() => Change(false);

    public void KeepUpToDate() => KeptUpToDate++;

    private bool Change(bool on)
    {
        IsOn = Works ? on : IsOn;
        return Works;
    }
}

/// <summary>Builds what the screens share, with files in a folder of their own.</summary>
internal static class Tools
{
    public static readonly AppSettings Buyable = new() { CheckoutUrl = "https://example.com/buy" };

    public static ProTools Pro(bool isPro = false) => Pro(new LicenceManager(new ScriptedLicenceService(), new MemoryStore(), new MemoryLog(), isPro));

    public static ProTools Pro(LicenceManager licence)
    {
        var folder = Folder();
        return new ProTools(licence, new SkipList(Path.Combine(folder, "skipped.json"), new MemoryLog()), new History(Path.Combine(folder, "history.json"), new MemoryLog()));
    }

    public static string Folder() => Path.Combine(Path.GetTempPath(), "amupdate-ui-tests", Guid.NewGuid().ToString("N"));

    /// <summary>A Pro tab on its own, for tests that are about something else.</summary>
    public static ProViewModel ProTab(ProTools pro) => new AllScreens(pro).ProTab;
}

/// <summary>Every screen, put together the way the app does it.</summary>
internal sealed class AllScreens
{
    public AllScreens(bool isPro)
        : this(Tools.Pro(isPro))
    {
    }

    public AllScreens(ProTools pro)
    {
        Pro = pro;
        Programs = new ProgramsViewModel(Checker, Updater, Dialogs, Shell, Log, Turn, pro);
        Drivers = new DriversViewModel(DriverChecker, DriverUpdater, pro, Dialogs, Shell, Log, Turn);
        Batch = new BatchViewModel(Programs, Drivers, pro, Turn, Dialogs, Log);
        ProTab = new ProViewModel(pro, Batch, Weekly, Dialogs, Shell, Log, Tools.Buyable, Page);
        Main = new MainViewModel(Log, Shell, AppOptions.Default, Programs, Drivers, ProTab, pro.Licence, Dialogs, Tools.Buyable);
    }

    public ProTools Pro { get; }

    public FakeChecker Checker { get; } = new();

    public FakeDriverChecker DriverChecker { get; } = new();

    public FakeUpdater Updater { get; } = new();

    public FakeDriverUpdater DriverUpdater { get; } = new();

    public FakeDialogs Dialogs { get; } = new();

    public FakeShell Shell { get; } = new();

    public MemoryLog Log { get; } = new();

    public FakeWeekly Weekly { get; } = new();

    public InstallTurn Turn { get; } = new();

    public string Page { get; } = Path.Combine(Tools.Folder(), "history.html");

    public ProgramsViewModel Programs { get; }

    public DriversViewModel Drivers { get; }

    public BatchViewModel Batch { get; }

    public ProViewModel ProTab { get; }

    public MainViewModel Main { get; }

    /// <summary>Call on the UI thread, as the app does.</summary>
    public async Task LoadAsync()
    {
        Programs.Follow();
        Drivers.Follow();
        ProTab.Follow();
        await Programs.LoadAsync();
        await Drivers.LoadAsync();
        await ProTab.LoadAsync();
    }
}

internal static class Samples
{
    public static IReadOnlyList<CheckedProgram> Programs { get; } =
    [
        Item("7-Zip 24.08 (x64)", "Igor Pavlov", "24.08", ProgramStatus.UpdateAvailable, "25.01"),
        Item("VLC media player", "VideoLAN", "3.0.20", ProgramStatus.UpdateAvailable, "3.0.21"),
        Item("PowerShell 7-x64", "Microsoft Corporation", "7.6.11.0", ProgramStatus.UpdateAvailable, "7.7.1.0", "https://github.com/PowerShell/PowerShell"),
        Item("Label Maker", "Small Tools Ltd", null, ProgramStatus.VersionUnknown, "5.1", "https://www.example.com/label-maker"),
        Item("Realtek High Definition Audio Driver", "Realtek Semiconductor Corp.", "6.0.9549.1", ProgramStatus.CouldNotCheck, driver: true),
        Item("Village Accounts 2019", "Village Software", "19.2", ProgramStatus.CouldNotCheck, website: "https://www.example.org/"),
        Item("Stardew Valley", "ConcernedApe", null, ProgramStatus.UpdatesItself, updater: "Steam"),
        Item("Windows Calculator", "Microsoft Corporation", "11.2502.2.0", ProgramStatus.UpdatesItself, updater: "the Microsoft Store"),
        Item("Mozilla Firefox (x64 en-GB)", "Mozilla", "146.0", ProgramStatus.UpToDate, "146.0"),
        Item("Mozilla Maintenance Service", "Mozilla", "146.0", ProgramStatus.Part),
    ];

    public static IReadOnlyList<CheckedDriver> Drivers { get; } =
    [
        Driver("Realtek High Definition Audio", "MEDIA", "Realtek Semiconductor Corp.", "6.0.9549.1", DriverStatus.UpdateAvailable, "Realtek - MEDIA - 6.0.9669.1"),
        Driver("Intel(R) Wi-Fi 6 AX201 160MHz", "Net", "Intel", "22.200.0.6", DriverStatus.UpdateAvailable, "Intel - Net - 23.60.1.2"),
        Driver("NVIDIA GeForce RTX 4070", "Display", "NVIDIA", "32.0.15.6636", DriverStatus.MakerHasNewer) with { FromMaker = new MakerDriver("NVIDIA", "Graphics driver", "581.57", null, []) },
        Driver("Fingerprint reader", "Biometric", "Synaptics", "5.5.12.1", DriverStatus.NeedsAttention, problem: 43),
        Driver("Bluetooth adapter", "Bluetooth", "Intel", "22.250.0.2", DriverStatus.NothingNewer),
        Driver("Samsung SSD 990 PRO 2TB", "DiskDrive", "Microsoft", "10.0.26100.1", DriverStatus.LeftAlone),
        Driver("USB Root Hub (USB 3.0)", "USB", "Microsoft", "10.0.26100.1", DriverStatus.FromWindows) with { Count = 2 },
    ];

    private static CheckedDriver Driver(string name, string kind, string provider, string version, DriverStatus status, string? offer = null, int problem = 0) =>
        new(new Device(name, name, kind) { Provider = provider, DriverVersion = version, DriverDate = new DateOnly(2023, 7, 11), Problem = problem }, status,
            offer is null ? null : new OfferedDriver(offer, 1, offer) { Date = new DateOnly(2024, 5, 7), Class = kind, Provider = provider, Size = 40_000_000 });

    private static CheckedProgram Item(string name, string publisher, string? version, ProgramStatus status, string? latest = null,
        string? website = null, string? updater = null, bool driver = false) =>
        new(new InstalledProgram(name, publisher, version) { Website = website, IsDriver = driver }, status)
        {
            LatestVersion = latest,
            InstallVersion = status == ProgramStatus.UpdateAvailable && website is null ? latest : null,
            Updater = updater,
        };
}
