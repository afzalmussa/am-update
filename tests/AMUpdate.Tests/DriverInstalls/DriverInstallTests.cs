using System.IO.Pipes;
using AMUpdate.Core.Configuration;
using AMUpdate.Core.DriverInstalls;
using AMUpdate.Core.Drivers;
using AMUpdate.Tests.Support;
using Microsoft.Extensions.Time.Testing;

namespace AMUpdate.Tests.DriverInstalls;

public class DriverInstallTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 27, 12, 0, 0, TimeSpan.Zero);

    private static readonly Device Sound = Part("sound", "Realtek High Definition Audio", "MEDIA");
    private static readonly Device Network = Part("net", "Realtek PCIe GbE Family Controller", "Net");
    private static readonly Device Drive = Part("drive", "Standard NVM Express Controller", "SCSIAdapter");

    private readonly MemoryLog _log = new();
    private readonly FakeSource _source = new();
    private readonly FakePoints _points = new();
    private readonly FakeDevices _devices = new();
    private readonly FakeTalk _talk = new();
    private readonly FakeTimeProvider _time = new(Now);

    private static Device Part(string id, string name, string kind) => new(id, name, kind)
    {
        DriverVersion = "1.0.0.0",
        DriverDate = new DateOnly(2023, 1, 1),
        Provider = "Realtek",
        HardwareIds = [id],
    };

    private DriverRequest Offer(Device device, string version = "2.0.0.0")
    {
        var id = Guid.NewGuid().ToString();
        _source.Packages[id] = new FakePackage(_source, new OfferedDriver(id, 1, $"Realtek - {device.Class} - {version}")
        {
            HardwareIds = device.HardwareIds,
            Class = device.Class,
            Provider = "Realtek",
            Date = new DateOnly(2025, 1, 1),
        });
        return new DriverRequest(id, 1);
    }

    private DriverInstallRunner Runner() =>
        new(_source, _devices, new RestorePointMaker(_points, _log, _time), _log) { SettleTime = TimeSpan.Zero };

    /// <summary>Runs it with time moving on by itself, because it waits for the restore point to appear.</summary>
    private async Task<DriverRun> RunAsync(IReadOnlyList<DriverRequest> wanted, CancellationToken stop = default)
    {
        var running = Runner().RunAsync(wanted, _talk, stop);
        while (running.IsCompleted == false)
        {
            _time.Advance(TimeSpan.FromSeconds(2));
            await Task.Delay(1);
        }

        return await running;
    }

    [Fact]
    public async Task Makes_a_restore_point_before_installing_anything()
    {
        var sound = Offer(Sound);
        var network = Offer(Network);
        var run = await RunAsync([sound, network]);

        Assert.Equal([DriverOutcome.Installed, DriverOutcome.Installed], run.Results.Select(r => r.Outcome));
        Assert.Equal(["AM Update: before driver updates"], _points.Made);
        Assert.Equal(1, run.Point!.Number);
        Assert.Equal(
            [DriverStage.Checking, DriverStage.RestorePoint, DriverStage.Downloading, DriverStage.Installing, DriverStage.Downloading, DriverStage.Installing],
            _talk.Steps.Select(s => s.Stage));
        Assert.Empty(_talk.Asked);
    }

    [Fact]
    public async Task Installs_nothing_when_the_person_leaves_System_Protection_off()
    {
        _points.IsOn = false;
        _talk.Answer = false;
        var run = await RunAsync([Offer(Sound)]);

        Assert.Equal(DriverOutcome.ProtectionOff, Assert.Single(run.Results).Outcome);
        Assert.Equal([DriverQuestion.SwitchOnProtection], _talk.Asked);
        Assert.False(_points.IsOn);
        Assert.Empty(_points.Made);
        Assert.Empty(_source.Done);
    }

    [Fact]
    public async Task Switches_System_Protection_on_after_a_yes()
    {
        _points.IsOn = false;
        var run = await RunAsync([Offer(Sound)]);

        Assert.True(_points.IsOn);
        Assert.Equal(DriverOutcome.Installed, Assert.Single(run.Results).Outcome);
    }

    [Fact]
    public async Task Installs_nothing_where_System_Restore_is_not_allowed()
    {
        _points.IsBlocked = true;
        var run = await RunAsync([Offer(Sound)]);

        Assert.Equal(DriverOutcome.ProtectionBlocked, Assert.Single(run.Results).Outcome);
        Assert.Empty(_source.Done);
    }

    [Fact]
    public async Task Does_not_believe_Windows_when_no_restore_point_appears()
    {
        _points.Quietly = true;
        _points.Points.Add(new RestorePoint(4, "Windows Update", Now.AddHours(-30)));
        var run = await RunAsync([Offer(Sound)]);

        Assert.Equal(DriverOutcome.RestorePointFailed, Assert.Single(run.Results).Outcome);
        Assert.Empty(_source.Done);
    }

    [Fact]
    public async Task Uses_a_restore_point_from_the_last_day_when_Windows_will_not_make_another()
    {
        _points.Quietly = true;
        var recent = new RestorePoint(4, "Windows Update", Now.AddHours(-3));
        _points.Points.Add(recent);
        var run = await RunAsync([Offer(Sound)]);

        Assert.Equal(DriverOutcome.Installed, Assert.Single(run.Results).Outcome);
        Assert.Equal(recent, run.Point);
    }

    [Fact]
    public async Task Stops_at_the_first_one_that_goes_wrong()
    {
        var sound = Offer(Sound);
        _source.Packages[sound.Id].Answer = new InstallAnswer(false, false, "result 4");
        var run = await RunAsync([sound, Offer(Network)]);

        Assert.Equal([DriverOutcome.Failed, DriverOutcome.NotStarted], run.Results.Select(r => r.Outcome));
        Assert.Single(_source.Done);
    }

    [Fact]
    public async Task Stops_when_a_download_does_not_work()
    {
        var sound = Offer(Sound);
        _source.Packages[sound.Id].Downloads = false;
        var run = await RunAsync([sound, Offer(Network)]);

        Assert.Equal([DriverOutcome.DownloadFailed, DriverOutcome.NotStarted], run.Results.Select(r => r.Outcome));
        Assert.Empty(_source.Done);
    }

    [Fact]
    public async Task Notices_when_the_device_stops_working_and_stops_there()
    {
        _source.AfterInstall = () => _devices.List = [Sound with { Problem = 43 }, Network];
        var run = await RunAsync([Offer(Sound), Offer(Network)]);

        Assert.Equal([DriverOutcome.InstalledWithProblem, DriverOutcome.NotStarted], run.Results.Select(r => r.Outcome));
    }

    [Fact]
    public async Task Waits_for_a_restart_before_carrying_on()
    {
        var sound = Offer(Sound);
        _source.Packages[sound.Id].Answer = new InstallAnswer(true, true, "result 2");
        _source.AfterInstall = () => _source.NeedsRestartFirst = true;
        var run = await RunAsync([sound, Offer(Network)]);

        Assert.Equal([DriverOutcome.InstalledNeedsRestart, DriverOutcome.RestartFirst], run.Results.Select(r => r.Outcome));

        Assert.Equal(DriverOutcome.RestartFirst, Assert.Single((await RunAsync([Offer(Network)])).Results).Outcome);
        Assert.Single(_source.Done);
    }

    [Fact]
    public async Task Applies_the_same_rules_again_whatever_it_is_asked_for()
    {
        var run = await RunAsync([Offer(Drive), Offer(Sound, "0.9.0.0"), new DriverRequest(Guid.NewGuid().ToString(), 1)]);

        Assert.Equal([DriverOutcome.LeftAlone, DriverOutcome.Gone, DriverOutcome.Gone], run.Results.Select(r => r.Outcome));
        Assert.Empty(_points.Made);
        Assert.Empty(_source.Done);
    }

    [Fact]
    public async Task Asks_about_a_drivers_own_terms_first()
    {
        var sound = Offer(Sound);
        _source.Packages[sound.Id].Terms = "The terms.";
        _talk.Answer = false;
        Assert.Equal(DriverOutcome.TermsRefused, Assert.Single((await RunAsync([sound])).Results).Outcome);
        Assert.Empty(_points.Made);

        _talk.Answer = true;
        Assert.Equal(DriverOutcome.Installed, Assert.Single((await RunAsync([sound])).Results).Outcome);
    }

    [Fact]
    public async Task A_stop_during_a_download_installs_nothing()
    {
        using var stop = new CancellationTokenSource();
        _source.AfterDownload = stop.Cancel;
        var run = await RunAsync([Offer(Sound), Offer(Network)], stop.Token);

        Assert.All(run.Results, r => Assert.Equal(DriverOutcome.NotStarted, r.Outcome));
        Assert.Empty(_source.Done);
    }

    [Fact]
    public async Task The_two_copies_talk_to_each_other()
    {
        await using var window = Pipe(out var name);
        var helper = HelpAsync(name, async (end, wanted, _) =>
        {
            end.Report(new DriverProgress(wanted[0].Id, DriverStage.Downloading));
            var yes = await end.AskAsync(DriverQuestion.Terms, "Line one.\nLine two.");
            end.Write(Core.Logging.LogLevel.Warning, $"The answer was {yes}.");
            return new DriverRun([new DriverResult(wanted[0].Id, DriverOutcome.Installed)], new RestorePoint(3, "Point", Now));
        });
        await window.WaitForConnectionAsync();
        var run = await WindowEnd.RunAsync(window, [new DriverRequest("a", 5)], _talk, _log);
        await window.DisposeAsync();
        await helper;

        Assert.Equal(new DriverResult("a", DriverOutcome.Installed), Assert.Single(run.Results));
        Assert.Equal(new RestorePoint(3, "Point", Now), run.Point);
        Assert.Equal([new DriverProgress("a", DriverStage.Downloading)], _talk.Steps);
        Assert.Equal("Line one.\nLine two.", _talk.Detail);
        Assert.True(_log.Has(Core.Logging.LogLevel.Warning, "Installing: The answer was True."));
    }

    [Fact]
    public async Task A_stop_reaches_the_other_copy()
    {
        using var stop = new CancellationTokenSource();
        await using var window = Pipe(out var name);
        var helper = HelpAsync(name, async (end, wanted, stopped) =>
        {
            end.Report(new DriverProgress(null, DriverStage.Downloading));
            await Task.Delay(Timeout.Infinite, stopped).ContinueWith(_ => { }, TaskScheduler.Default);
            return DriverRun.All(wanted, DriverOutcome.NotStarted);
        });
        await window.WaitForConnectionAsync();
        _talk.OnReport = stop.Cancel;
        var run = await WindowEnd.RunAsync(window, [new DriverRequest("a", 5)], _talk, _log, stop.Token);
        await window.DisposeAsync();
        await helper;

        Assert.Equal(DriverOutcome.NotStarted, Assert.Single(run.Results).Outcome);
    }

    [Fact]
    public async Task A_window_that_closes_counts_as_a_no()
    {
        await using var window = Pipe(out var name);
        var asked = new TaskCompletionSource<bool>();
        var helper = HelpAsync(name, async (end, wanted, _) =>
        {
            asked.SetResult(await end.AskAsync(DriverQuestion.SwitchOnProtection));
            return DriverRun.All(wanted, DriverOutcome.ProtectionOff);
        });
        await window.WaitForConnectionAsync();
        _talk.OnAsk = window.Dispose;
        await WindowEnd.RunAsync(window, [new DriverRequest("a", 5)], _talk, _log);

        Assert.False(await asked.Task.WaitAsync(TimeSpan.FromSeconds(10)));
        await helper;
    }

    [Fact]
    public async Task Losing_the_other_copy_is_never_called_a_success()
    {
        await using var window = Pipe(out var name);
        await using (var other = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous))
        {
            await other.ConnectAsync();
            await window.WaitForConnectionAsync();
        }

        var run = await WindowEnd.RunAsync(window, [new DriverRequest("a", 5)], _talk, _log);

        Assert.Equal(DriverOutcome.LostTouch, Assert.Single(run.Results).Outcome);
    }

    [Fact]
    public void Only_a_well_formed_name_starts_the_installing_copy()
    {
        Assert.Equal("0123456789abcdef0123456789abcdef", AppOptions.Parse(["--install-drivers", "0123456789abcdef0123456789abcdef"]).InstallDriversFor);
        Assert.Null(AppOptions.Parse(["--install-drivers", @"..\other"]).InstallDriversFor);
        Assert.Null(AppOptions.Parse(["--install-drivers"]).InstallDriversFor);
        Assert.Null(AppOptions.Parse([]).InstallDriversFor);
    }

    [Fact]
    public void Every_answer_has_words()
    {
        Assert.All(Enum.GetValues<DriverOutcome>(), o => Assert.EndsWith(".", DriverInstallText.Result(o, "2.0")));
        Assert.All(Enum.GetValues<DriverStage>(), s => Assert.EndsWith(".", DriverInstallText.Progress(s)));
        Assert.Equal("Installed 2.0. Restart your PC to finish.", DriverInstallText.Result(DriverOutcome.InstalledNeedsRestart, "2.0"));
    }

    [Fact]
    public void Says_what_will_happen_before_anything_does()
    {
        var offer = new OfferedDriver("a", 1, "Realtek - MEDIA - 2.0.0.0") { Size = 640_000_000 };
        var text = DriverInstallText.ConfirmBody(new CheckedDriver(Sound, DriverStatus.UpdateAvailable, offer));

        Assert.StartsWith("AM Update will install version 2.0.0.0 from Windows Update. You have 1.0.0.0. The download is up to 640 MB.", text);
        Assert.Contains("If Windows can't make one, nothing is installed.", text);
        Assert.Contains("won't restart until you say so", text);
    }

    private static NamedPipeServerStream Pipe(out string name)
    {
        name = "amupdate-test-" + Guid.NewGuid().ToString("N");
        return new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
    }

    private static async Task HelpAsync(string name, Func<HelperEnd, IReadOnlyList<DriverRequest>, CancellationToken, Task<DriverRun>> install)
    {
        await using var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        await pipe.ConnectAsync();
        await HelperEnd.RunAsync(pipe, install);
    }

    private sealed class FakeTalk : IDriverTalk
    {
        public bool Answer { get; set; } = true;

        public string? Detail { get; private set; }

        public Action? OnReport { get; set; }

        public Action? OnAsk { get; set; }

        public List<DriverProgress> Steps { get; } = [];

        public List<DriverQuestion> Asked { get; } = [];

        public void Report(DriverProgress progress)
        {
            Steps.Add(progress);
            OnReport?.Invoke();
        }

        public Task<bool> AskAsync(DriverQuestion question, string? detail = null)
        {
            Asked.Add(question);
            Detail = detail;
            OnAsk?.Invoke();
            return Task.FromResult(Answer);
        }
    }

    private sealed class FakeDevices : IDeviceList
    {
        public IReadOnlyList<Device> List { get; set; } = [Sound, Network, Drive];

        public Task<IReadOnlyList<Device>> ReadAsync(CancellationToken cancellationToken = default) => Task.FromResult(List);
    }

    private sealed class FakePoints : IRestorePoints
    {
        public bool IsBlocked { get; set; }

        public bool IsOn { get; set; } = true;

        /// <summary>Says yes without making one, the way Windows does within a day of the last.</summary>
        public bool Quietly { get; set; }

        public List<RestorePoint> Points { get; } = [];

        public List<string> Made { get; } = [];

        public IReadOnlyList<RestorePoint> Read() => Points;

        public void Create(string description)
        {
            // Windows switches protection on by itself here, which must never happen without asking.
            Assert.True(IsOn);
            Made.Add(description);
            if (Quietly == false)
            {
                Points.Add(new RestorePoint(Points.Count + 1, description, Now));
            }
        }

        public void SwitchOn() => IsOn = true;
    }

    private sealed class FakeSource : IDriverSource
    {
        public Dictionary<string, FakePackage> Packages { get; } = [];

        public List<string> Done { get; } = [];

        public Action? AfterInstall { get; set; }

        public Action? AfterDownload { get; set; }

        public bool NeedsRestartFirst { get; set; }

        public IDriverPackage? Find(DriverRequest wanted) => Packages.GetValueOrDefault(wanted.Id);
    }

    private sealed class FakePackage(FakeSource source, OfferedDriver offer) : IDriverPackage
    {
        public OfferedDriver Offer { get; } = offer;

        public string? Terms { get; set; }

        public bool Downloads { get; set; } = true;

        public InstallAnswer Answer { get; set; } = new(true, false, "result 2");

        public void AcceptTerms()
        {
        }

        public bool Download()
        {
            source.AfterDownload?.Invoke();
            return Downloads;
        }

        public InstallAnswer Install()
        {
            source.Done.Add(Offer.Id);
            source.AfterInstall?.Invoke();
            return Answer;
        }
    }
}
