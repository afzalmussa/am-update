using System.Xml.Linq;
using AMUpdate.Core.Configuration;
using AMUpdate.Core.DriverInstalls;
using AMUpdate.Core.Drivers;
using AMUpdate.Core.Logging;
using AMUpdate.Core.Pro;
using AMUpdate.Core.Programs;
using AMUpdate.Core.Wording;
using AMUpdate.Tests.Support;
using Microsoft.Extensions.Time.Testing;

namespace AMUpdate.Tests.Pro;

public sealed class ProTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 27, 14, 5, 0, TimeSpan.Zero);

    private readonly TempDirectory _folder = new();
    private readonly MemoryLog _log = new();

    public void Dispose() => _folder.Dispose();

    private string File(string name) => _folder.Combine("new", name);

    private SkipList Skips() => new(File("skipped.json"), _log);

    private History History() => new(File("history.json"), _log);

    private static CheckedProgram Program(string name, string? latest, string? id = null) =>
        new(new InstalledProgram(name, "Maker", "1.0"), latest is null ? ProgramStatus.UpToDate : ProgramStatus.UpdateAvailable) { LatestVersion = latest, InstallVersion = latest, WingetId = id };

    private static CheckedDriver Driver(string name, string? offer) =>
        new(new Device(name, name, "Net"), offer is null ? DriverStatus.NothingNewer : DriverStatus.UpdateAvailable, offer is null ? null : new OfferedDriver(offer, 1, $"Maker - Net - {offer}"));

    [Fact]
    public void History_is_kept_newest_first_and_survives_a_restart()
    {
        Assert.Empty(History().Read());
        var changed = 0;
        var history = History();
        history.Changed += () => changed++;
        var point = new RestorePoint(7, RestorePointMaker.Description, Now);
        history.Add(new HistoryEntry(Now, HistoryKind.Driver, "Wi-Fi", "Installed.") { From = "1", To = "2", Point = point });
        history.Add(new HistoryEntry(Now.AddDays(1), HistoryKind.Program, "VLC", "Updated."));

        Assert.Equal(["VLC", "Wi-Fi"], History().Read().Select(h => h.Name));
        Assert.Equal(point, History().LastPoint());
        Assert.Equal(2, changed);
    }

    [Fact]
    public void History_does_not_grow_for_ever()
    {
        var history = History();
        for (var i = 0; i < 3; i++)
        {
            history.Add(new HistoryEntry(Now, HistoryKind.Program, $"{i}", ""));
        }

        System.IO.File.WriteAllText(File("history.json"), System.Text.Json.JsonSerializer.Serialize(
            Enumerable.Range(0, Core.Pro.History.Most).Select(i => new { When = Now, Kind = 0, Name = $"Old {i}", Result = "" })));
        history.Add(new HistoryEntry(Now, HistoryKind.Program, "New", ""));
        var all = history.Read();
        Assert.Equal(Core.Pro.History.Most, all.Count);
        Assert.Equal("New", all[0].Name);
    }

    [Fact]
    public void A_damaged_file_is_put_to_one_side()
    {
        Directory.CreateDirectory(_folder.Combine("new"));
        System.IO.File.WriteAllText(File("history.json"), "{ not a list");
        Assert.Empty(History().Read());
        Assert.True(_log.Has(LogLevel.Warning, "put to one side"));
        Assert.True(System.IO.File.Exists(File("history.json.old")));
        History().Add(new HistoryEntry(Now, HistoryKind.Program, "VLC", "Updated."));
        Assert.Single(History().Read());
    }

    [Fact]
    public void A_skipped_version_comes_back_when_a_newer_one_is_out()
    {
        var skips = Skips();
        skips.Skip(Program("VLC 3.0.20", "3.0.21", "VideoLAN.VLC"));

        Assert.Equal(ProgramStatus.Skipped, Status(Program("VLC 3.0.20", "3.0.21", "VideoLAN.VLC")));
        Assert.Equal(ProgramStatus.UpdateAvailable, Status(Program("VLC 3.0.20", "3.0.22", "VideoLAN.VLC")));
        Assert.Equal(ProgramStatus.UpToDate, Status(Program("VLC 3.0.20", null, "VideoLAN.VLC")));
        Assert.Equal(ProgramStatus.UpdateAvailable, Status(Program("Other", "3.0.21")));

        skips.SetEveryVersion(Assert.Single(skips.Items).Key, true);
        Assert.Equal(ProgramStatus.Skipped, Status(Program("VLC 3.0.21", "3.0.22", "VideoLAN.VLC")));
        skips.Remove(skips.Items[0].Key);
        Assert.Equal(ProgramStatus.UpdateAvailable, Status(Program("VLC 3.0.20", "3.0.21", "VideoLAN.VLC")));

        ProgramStatus Status(CheckedProgram program) => Skips().Apply(new CheckResult([program], true)).Programs[0].Status;
    }

    [Fact]
    public void Skipping_the_same_thing_twice_lists_it_once()
    {
        var skips = Skips();
        skips.Skip(Program("VLC", "1"));
        skips.Skip(Program("VLC", "2"));
        Assert.Equal("2", Assert.Single(skips.Items).Version);
    }

    [Fact]
    public void A_driver_is_skipped_without_touching_other_devices()
    {
        var skips = Skips();
        skips.Skip(Driver("Wi-Fi", "a"));
        var result = skips.Apply(new DriverCheckResult([Driver("Wi-Fi", "a"), Driver("Sound", "a"), Driver("Mouse", null)], true));
        Assert.Equal(["Sound", "Mouse", "Wi-Fi"], result.Drivers.Select(d => d.Device.Name));
        Assert.Equal(DriverStatus.Skipped, result.Drivers[2].Status);
        Assert.Equal(DriverStatus.UpdateAvailable, Skips().Apply(new DriverCheckResult([Driver("Wi-Fi", "b")], true)).Drivers[0].Status);
    }

    [Fact]
    public void The_weekly_task_runs_as_the_person_with_no_extra_permission()
    {
        var task = XElement.Parse(WeeklyCheck.BuildTask(@"C:\Users\A & B\AMUpdate.exe", "S-1-5-21-1", Now));
        string Value(string name) => task.Descendants().Single(e => e.Name.LocalName == name).Value;

        Assert.Equal("LeastPrivilege", Value("RunLevel"));
        Assert.Equal("InteractiveToken", Value("LogonType"));
        Assert.Equal("S-1-5-21-1", Value("UserId"));
        Assert.Equal(@"C:\Users\A & B\AMUpdate.exe", Value("Command"));
        Assert.Equal(AppOptions.WeeklyCheckFlag, Value("Arguments"));
        Assert.Equal("2027-01-03T12:00:00", Value("StartBoundary"));
        Assert.Contains(task.Descendants(), e => e.Name.LocalName == "Sunday");
    }

    [Theory]
    [InlineData("0.7.0", "0.8.0", true)]
    [InlineData("0.8.0+abc", "0.8.0", false)]
    [InlineData("1.0.0", "0.8.0", false)]
    [InlineData(null, "0.8.0", true)]
    public void Only_an_older_copy_is_replaced(string? copy, string current, bool expected) => Assert.Equal(expected, WeeklyCheck.IsOlder(copy, current));

    [Fact]
    public async Task The_weekly_check_only_speaks_up_about_something_new()
    {
        var programs = new Programs { Result = [Program("VLC", "2"), Program("Zip", "5"), Program("Paint", null)] };
        var drivers = new Drivers { Result = [Driver("Wi-Fi", "a")] };
        Skips().Skip(Program("Zip", "5"));

        Assert.Null(await Check().RunAsync(isPro: false));
        Assert.Equal(0, programs.Checks);

        var news = await Check().RunAsync(isPro: true);
        Assert.Equal((1, 1), (news!.Programs, news.Drivers));
        Assert.Equal(["VLC", "Wi-Fi"], news.New);
        Assert.Null(await Check().RunAsync(isPro: true));

        programs.Result = [Program("VLC", "3")];
        Assert.Equal(["VLC"], (await Check().RunAsync(isPro: true))!.New);

        Assert.Equal(3, History().Read().Count);
        Assert.Equal("Newer versions found for 1 program and 1 driver.", History().Read()[0].Result);

        WeeklyCheckRun Check() => new(programs, drivers, Skips(), History(), File("weekly.json"), _log, new FakeTimeProvider(Now));
    }

    [Fact]
    public void The_printed_page_has_everything_and_cannot_be_changed_by_a_name()
    {
        var page = HistoryPage.Build([new HistoryEntry(Now, HistoryKind.Program, "<script>x</script> & Co", "Updated to 2.") { From = "1", To = "2" }], "DESK-1", Now);
        Assert.StartsWith("<!DOCTYPE html", page);
        Assert.Contains("&lt;script&gt;", page);
        Assert.DoesNotContain("<script>", page);
        Assert.Contains("1 to 2", page);
        Assert.Contains("DESK-1", page);
        Assert.Contains(ProText.HistoryEmpty, HistoryPage.Build([], "DESK-1", Now));
    }

    [Fact]
    public void Everything_it_can_say_follows_the_wording_rules()
    {
        var names = Enumerable.Range(1, 14).Select(i => $"Program {i} (2.0)").ToList();
        var body = ProText.ConfirmBody(names, ["Wi-Fi (2.0)"]);
        Assert.Contains("Program 12 (2.0) and 2 more.", body);
        string[] texts =
        [
            body, ProText.ConfirmHeading(14, 1), ProText.ConfirmHeading(0, 2), ProText.EverythingButton(1, 1), ProText.TickedDrivers(1), ProText.TickedPrograms(3), ProText.Working(1, 3, "VLC"),
            ProText.Finished(3, 0), ProText.Finished(0, 1), ProText.Finished(0, 2), ProText.Finished(2, 1), ProText.Finished(1, 0, 2), ProText.Finished(0, 0, 2),
            ProText.HistoryMore(1), ProText.WeeklyStatus(new WeeklyCheckStatus(true, Now)), ProText.WeeklyStatus(new WeeklyCheckStatus(true)), ProText.WeeklyStatus(new WeeklyCheckStatus(false)),
            ProText.NoticeHeading(new WeeklyNews(2, 1, [])), ProText.NoticeBody(new WeeklyNews(2, 1, ["VLC", "Wi-Fi"])), ProText.Found(new WeeklyNews(0, 0, [])),
            ProText.Skipping(new SkippedItem("k", "VLC", "2.0")), ProText.Skipping(new SkippedItem("k", "VLC", "", true)),
        ];
        Assert.All(texts, t => Assert.Empty(WordingRules.Check(t)));
    }

    private sealed class Programs : IProgramChecker
    {
        public IReadOnlyList<CheckedProgram> Result { get; set; } = [];

        public int Checks { get; private set; }

        public Task<CheckResult> CheckAsync(CancellationToken cancellationToken = default)
        {
            Checks++;
            return Task.FromResult(new CheckResult(Result, true));
        }
    }

    private sealed class Drivers : IDriverChecker
    {
        public IReadOnlyList<CheckedDriver> Result { get; set; } = [];

        public Task<DriverCheckResult> CheckAsync(CancellationToken cancellationToken = default) => Task.FromResult(new DriverCheckResult(Result, true));
    }
}
