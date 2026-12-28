using AMUpdate.Core.DriverInstalls;
using AMUpdate.Core.Drivers;
using AMUpdate.Core.Licensing;
using AMUpdate.Core.Pro;
using AMUpdate.Core.Programs;
using AMUpdate.Core.Updates;

namespace AMUpdate.UI.Tests;

public class ProTests
{
    private static Task Run(bool isPro, Func<AllScreens, Task> test) => WpfHost.RunAsync(async () =>
    {
        var screens = new AllScreens(isPro);
        await screens.LoadAsync();
        await test(screens);
    });

    [Fact]
    public Task The_free_version_has_no_ticks_skips_or_batch() => Run(false, async s =>
    {
        Assert.All(s.Programs.Groups.SelectMany(g => g.Programs), p => Assert.False(p.CanTick));
        Assert.Contains(s.Programs.Groups[0].Programs, p => p.CanUpdate);
        Assert.False(s.Batch.ShowPrograms);
        Assert.False(s.Batch.ShowDrivers);
        Assert.False(s.Batch.UpdateEverythingCommand.CanExecute(null));
        Assert.True(s.ProTab.IsFree);
        Assert.Contains("£49.99", s.ProTab.FreeIntro);
        s.ProTab.GetProCommand.Execute(null);
        Assert.Equal(["https://example.com/buy"], s.Shell.Opened);
        await Task.CompletedTask;
    });

    [Fact]
    public Task Updates_the_ticked_programs_after_asking_once() => Run(true, async s =>
    {
        s.Updater.Broken = "7-Zip 24.08 (x64)";
        Assert.Equal("Update the 2 ticked programs", s.Batch.ProgramsText);
        await s.Batch.UpdateProgramsCommand.ExecuteAsync(null);

        var asked = Assert.Single(s.Dialogs.Asked);
        Assert.StartsWith("Update 2 programs?", asked);
        Assert.Contains("VLC media player (3.0.21)", asked);
        Assert.Equal(["7-Zip 24.08 (x64)", "VLC media player"], s.Updater.Updated);
        Assert.StartsWith("Finished. 1 update installed, and 1 didn't go in.", s.Batch.StatusText);
        Assert.False(s.Batch.IsRunning);
        Assert.False(s.Programs.IsBusy);

        var history = s.Pro.History.Read();
        Assert.Equal(["VLC media player", "7-Zip 24.08 (x64)"], history.Select(h => h.Name));
        Assert.Equal(("3.0.20", "3.0.21", "Updated to 3.0.21."), (history[0].From, history[0].To, history[0].Result));
        Assert.Equal(2, s.ProTab.History.Count);
        Assert.Equal("3.0.20 to 3.0.21", s.ProTab.History[0].Versions);
    });

    [Fact]
    public Task An_installer_that_seems_stuck_can_be_left_so_the_rest_carry_on() => Run(true, async s =>
    {
        s.Programs.LongWait = TimeSpan.FromMilliseconds(100);
        s.Updater.Step = new(UpdateStage.Installing);
        s.Updater.Gate = new TaskCompletionSource();
        var stuck = s.Programs.Groups[0].Programs[0];
        var updating = s.Batch.UpdateProgramsCommand.ExecuteAsync(null);
        await Task.Delay(30);
        Assert.False(s.Batch.CanLeave);
        Assert.Equal("Updating 1 of 2: 7-Zip 24.08 (x64).", s.Batch.StatusText);

        await Task.Delay(400);
        Assert.True(s.Batch.CanLeave);
        Assert.True(stuck.CanLeave);
        Assert.Equal(UpdateText.Slow, stuck.ProgressText);
        Assert.Equal("Updating 1 of 2: 7-Zip 24.08 (x64). " + UpdateText.Slow, s.Batch.StatusText);

        s.Batch.LeaveCommand.Execute(null);
        await updating;
        Assert.False(s.Batch.CanLeave);
        Assert.False(stuck.CanLeave);
        Assert.StartsWith("AM Update stopped waiting for its installer", stuck.ProgressText);
        Assert.Equal(["7-Zip 24.08 (x64)", "VLC media player"], s.Updater.Updated);
        Assert.StartsWith("Finished. 1 update installed, and 1 didn't go in.", s.Batch.StatusText);
    });

    [Fact]
    public Task One_that_starts_moving_again_is_no_longer_called_slow() => Run(true, async s =>
    {
        s.Programs.LongWait = TimeSpan.FromMilliseconds(100);
        s.Updater.Step = new(UpdateStage.Waiting);
        s.Updater.Gate = new TaskCompletionSource();
        var program = s.Programs.Groups[0].Programs[0];
        var updating = s.Batch.UpdateProgramsCommand.ExecuteAsync(null);
        await Task.Delay(400);
        Assert.True(program.CanLeave);

        program.Show(new(UpdateStage.Downloading, 10));
        Assert.False(program.CanLeave);
        Assert.False(s.Batch.CanLeave);
        Assert.Equal("Downloading, 10% done.", program.ProgressText);
        Assert.Equal("Updating 1 of 2: 7-Zip 24.08 (x64).", s.Batch.StatusText);

        s.Updater.Gate.SetResult();
        await updating;
    });

    [Fact]
    public Task An_earlier_installer_in_the_way_is_named_and_can_be_let_go() => Run(true, async s =>
    {
        s.Programs.ShortWait = TimeSpan.FromMilliseconds(100);
        s.Updater.Step = new(UpdateStage.Waiting, Behind: "qBittorrent");
        s.Updater.Gate = new TaskCompletionSource();
        var program = s.Programs.Groups[0].Programs[0];
        var updating = s.Batch.UpdateProgramsCommand.ExecuteAsync(null);
        await Task.Delay(400);
        Assert.Equal(UpdateText.Behind("qBittorrent"), program.ProgressText);
        Assert.Equal("Updating 1 of 2: 7-Zip 24.08 (x64). " + UpdateText.Behind("qBittorrent"), s.Batch.StatusText);
        Assert.True(s.Batch.CanLeave);

        // The one that was waiting goes ahead, instead of being passed over.
        s.Batch.LeaveCommand.Execute(null);
        await updating;
        Assert.Equal("Updated to 25.01.", program.ProgressText);
        Assert.Equal(["7-Zip 24.08 (x64)", "7-Zip 24.08 (x64)", "VLC media player"], s.Updater.Updated);
        Assert.Equal("Finished. 2 updates installed.", s.Batch.StatusText);
    });

    [Theory]
    [InlineData(UpdateStage.Downloading, UpdateOutcome.Cancelled)]
    [InlineData(UpdateStage.Installing, UpdateOutcome.LeftRunning)]
    public Task Closing_lets_go_of_what_is_running(UpdateStage stage, UpdateOutcome expected) => Run(false, async s =>
    {
        s.Updater.Step = new(stage);
        s.Updater.Gate = new TaskCompletionSource();
        var program = s.Programs.Groups[0].Programs[0];
        var updating = program.UpdateCommand.ExecuteAsync(null);
        await Task.Delay(100);
        s.Programs.LetGo();
        await updating;
        Assert.Equal(UpdateText.Result(new UpdateOffer(program.Item, "25.01"), new UpdateResult(expected)), program.ProgressText);
        s.Programs.LetGo();
    });

    [Fact]
    public Task Nothing_happens_if_the_answer_is_no() => Run(true, async s =>
    {
        s.Dialogs.Answer = false;
        await s.Batch.UpdateEverythingCommand.ExecuteAsync(null);
        Assert.Empty(s.Updater.Updated);
        Assert.False(s.Batch.HasStatus);
    });

    [Fact]
    public Task Only_what_is_ticked_is_updated_and_drivers_start_unticked() => Run(true, async s =>
    {
        Assert.Equal("Nothing is ticked", s.Batch.DriversText);
        Assert.False(s.Batch.InstallDriversCommand.CanExecute(null));
        s.Programs.Groups[0].Programs[0].IsTicked = false;
        s.Drivers.Groups[0].Drivers[0].IsTicked = true;
        s.Drivers.Groups[0].Drivers[1].IsTicked = true;
        Assert.Equal("Update 1 program and 2 drivers", s.Batch.EverythingText);

        await s.Batch.UpdateEverythingCommand.ExecuteAsync(null);
        Assert.Contains("restore point", Assert.Single(s.Dialogs.Asked));
        Assert.Equal(["VLC media player"], s.Updater.Updated);
        Assert.Equal(2, s.DriverUpdater.Installed.Count);
        Assert.All(s.Drivers.Groups[0].Drivers, d => Assert.StartsWith("Installed ", d.ProgressText));
        Assert.Equal("Finished. 3 updates installed.", s.Batch.StatusText);
        Assert.Equal(7, s.Pro.History.LastPoint()!.Number);
        Assert.False(s.Batch.ShowDrivers);
    });

    [Fact]
    public Task Devices_that_share_a_driver_get_it_installed_once() => WpfHost.RunAsync(async () =>
    {
        var s = new AllScreens(true);
        var first = Samples.Drivers[0];
        s.DriverChecker.Result = new DriverCheckResult([first, first with { Device = first.Device with { Name = "Realtek Digital Output" } }], true);
        await s.LoadAsync();
        foreach (var driver in s.Drivers.Groups[0].Drivers)
        {
            driver.IsTicked = true;
        }

        await s.Batch.InstallDriversCommand.ExecuteAsync(null);
        Assert.Single(s.DriverUpdater.Installed);
        Assert.All(s.Drivers.Groups[0].Drivers, d => Assert.True(d.IsDone));
    });

    [Fact]
    public Task A_driver_that_did_not_go_in_is_not_counted_as_installed() => Run(true, async s =>
    {
        s.DriverUpdater.Outcome = DriverOutcome.Failed;
        var driver = s.Drivers.Groups[0].Drivers[0];
        driver.IsTicked = true;
        await s.Batch.InstallDriversCommand.ExecuteAsync(null);
        Assert.StartsWith("Finished. The update didn't go in.", s.Batch.StatusText);
        Assert.True(driver.CanInstall);
    });

    [Fact]
    public Task Stops_after_the_one_that_is_running() => Run(true, async s =>
    {
        s.Updater.Gate = new TaskCompletionSource();
        s.Drivers.Groups[0].Drivers[0].IsTicked = true;
        var updating = s.Batch.UpdateEverythingCommand.ExecuteAsync(null);
        await Task.Delay(50);
        Assert.Equal("Updating 1 of 3: 7-Zip 24.08 (x64).", s.Batch.StatusText);
        Assert.Equal("Waiting its turn.", s.Programs.Groups[0].Programs[1].ProgressText);
        Assert.False(s.Batch.UpdateEverythingCommand.CanExecute(null));

        s.Batch.StopCommand.Execute(null);
        Assert.False(s.Batch.StopCommand.CanExecute(null));
        s.Updater.Gate.SetResult();
        await updating;
        Assert.Equal(["7-Zip 24.08 (x64)"], s.Updater.Updated);
        Assert.Empty(s.DriverUpdater.Installed);
        Assert.False(s.Programs.Groups[0].Programs[1].HasProgress);
        Assert.Equal("Finished. 1 update installed. You stopped it before the other 2.", s.Batch.StatusText);
    });

    [Fact]
    public Task Skipping_moves_a_program_and_keeps_the_other_ticks() => Run(true, async s =>
    {
        s.Drivers.Groups[0].Drivers[1].IsTicked = true;
        var (zip, vlc) = (s.Programs.Groups[0].Programs[0], s.Programs.Groups[0].Programs[1]);
        zip.IsTicked = false;
        vlc.SkipCommand.Execute(null);

        var skipped = Assert.Single(s.Programs.Groups, g => g.Status == ProgramStatus.Skipped);
        Assert.Equal("VLC media player", Assert.Single(skipped.Programs).Name);
        Assert.False(skipped.Programs[0].CanUpdate);
        Assert.False(s.Programs.Groups[0].Programs[0].IsTicked);
        Assert.True(s.Drivers.Groups[0].Drivers[1].IsTicked);
        Assert.StartsWith("2 of your", s.Programs.SummaryText);

        var row = Assert.Single(s.ProTab.Skipped);
        row.EveryVersion = true;
        Assert.Same(row, Assert.Single(s.ProTab.Skipped));
        Assert.Equal("Skipping every version.", row.Detail);
        row.RemoveCommand.Execute(null);
        Assert.False(s.ProTab.HasSkipped);
        Assert.Equal(3, s.Programs.Groups[0].Programs.Count);

        s.Drivers.Groups[0].Drivers[1].SkipCommand.Execute(null);
        Assert.Contains(s.Drivers.Groups, g => g.Status == DriverStatus.Skipped);
        await Task.CompletedTask;
    });

    [Fact]
    public Task The_weekly_check_switches_on_and_off() => Run(true, async s =>
    {
        Assert.Equal(1, s.Weekly.KeptUpToDate);
        await s.ProTab.ToggleWeeklyCommand.ExecuteAsync(null);
        Assert.True(s.ProTab.IsWeeklyOn);
        Assert.StartsWith("It's on. The next check is on Sunday 3 January", s.ProTab.WeeklyStatus);

        s.Weekly.Works = false;
        await s.ProTab.ToggleWeeklyCommand.ExecuteAsync(null);
        Assert.True(s.ProTab.IsWeeklyOn);
        Assert.Equal([ProText.WeeklyFailedHeading], s.Dialogs.Messages);
    });

    [Fact]
    public Task Taking_Pro_off_this_PC_puts_everything_back_and_stops_the_weekly_check() => WpfHost.RunAsync(async () =>
    {
        var licence = new LicenceManager(new ScriptedLicenceService(), new MemoryStore(), new MemoryLog(), developerMode: false);
        await licence.ActivateAsync("AMUPDATE-1234-5678");
        Assert.True(licence.Current.IsPro);
        var s = new AllScreens(Tools.Pro(licence));
        await s.LoadAsync();
        s.Programs.Groups[0].Programs[1].SkipCommand.Execute(null);
        await s.ProTab.ToggleWeeklyCommand.ExecuteAsync(null);

        await licence.DeactivateAsync();
        await Task.Delay(100);
        Assert.False(s.Weekly.IsOn);
        Assert.DoesNotContain(s.Programs.Groups, g => g.Status == ProgramStatus.Skipped);
        Assert.False(s.Batch.ShowPrograms);
        Assert.True(s.ProTab.IsFree);
    });

    [Fact]
    public Task The_history_can_be_printed() => Run(true, async s =>
    {
        Assert.False(s.ProTab.PrintCommand.CanExecute(null));
        await s.Batch.UpdateProgramsCommand.ExecuteAsync(null);
        s.ProTab.PrintCommand.Execute(null);
        Assert.Equal([s.Page], s.Shell.Opened);
        Assert.Contains("VLC media player", File.ReadAllText(s.Page));
    });
}
