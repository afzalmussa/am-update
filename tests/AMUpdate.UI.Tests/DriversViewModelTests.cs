using AMUpdate.Core.DriverInstalls;
using AMUpdate.Core.Drivers;
using AMUpdate.Core.Licensing;
using AMUpdate.ViewModels;

namespace AMUpdate.UI.Tests;

public class DriversViewModelTests
{
    private readonly FakeShell _shell = new();
    private readonly FakeDriverChecker _checker = new();
    private readonly FakeDriverUpdater _updater = new();
    private readonly FakeDialogs _dialogs = new();
    private readonly InstallTurn _turn = new();

    private async Task<DriversViewModel> Load(bool pro = false)
    {
        var licence = new LicenceManager(new ScriptedLicenceService(), new MemoryStore(), new MemoryLog(), pro);
        var screen = new DriversViewModel(_checker, _updater, Tools.Pro(licence), _dialogs, _shell, new MemoryLog(), _turn);
        screen.Follow();
        await screen.LoadAsync();
        return screen;
    }

    [Fact]
    public async Task Groups_every_device_and_opens_the_ones_worth_a_look()
    {
        var screen = await Load();

        // Skipped only appears once the person has skipped something.
        Assert.Equal(Enum.GetValues<DriverStatus>().Where(s => s != DriverStatus.Skipped), screen.Groups.Select(g => g.Status));
        Assert.Equal([true, true, true, false, false, false], screen.Groups.Select(g => g.IsOpen));
        Assert.Equal("Newer driver available (2)", screen.Groups[0].Title);
        Assert.False(screen.HasNote);
    }

    [Fact]
    public async Task Links_to_the_maker_of_the_PC_and_of_the_graphics_card()
    {
        var screen = await Load();

        Assert.Equal(["Open Lenovo's driver page", "Open NVIDIA's driver page"], screen.MakerLinks.Select(l => l.Text));
        Assert.Contains("also checked Lenovo's own list", screen.MakerText);
        screen.MakerLinks[1].OpenCommand.Execute(null);
        Assert.StartsWith("https://www.nvidia.com/", Assert.Single(_shell.Opened));
    }

    [Fact]
    public async Task Points_to_Windows_own_free_updates_when_there_are_any()
    {
        var screen = await Load();
        Assert.True(screen.HasOffers);
        screen.OpenOptionalUpdatesCommand.Execute(null);
        Assert.Equal([DriversViewModel.OptionalUpdatesPage], _shell.Opened);

        _checker.Result = new DriverCheckResult([], true);
        await screen.LoadAsync();
        Assert.False(screen.HasOffers);
    }

    [Fact]
    public async Task Explains_when_Windows_Update_did_not_answer_or_the_check_failed()
    {
        _checker.Result = new DriverCheckResult(Samples.Drivers, false);
        var screen = await Load();
        Assert.Equal(DriversText.NoWindowsUpdate, screen.NoteText);

        _checker.Problem = new InvalidOperationException("Test");
        await screen.LoadAsync();
        Assert.Equal(DriversText.Failed, screen.NoteText);
        Assert.Empty(screen.Groups);
        Assert.False(screen.IsChecking);
    }

    [Fact]
    public async Task The_free_version_offers_Pro_and_has_no_install_buttons()
    {
        var screen = await Load();

        Assert.True(screen.ShowProOffer);
        Assert.Contains("£49.99", screen.ProOffer);
        Assert.All(screen.Groups.SelectMany(g => g.Drivers), d => Assert.False(d.CanInstall));
        await screen.Groups[0].Drivers[0].InstallCommand.ExecuteAsync(null);
        Assert.Empty(_updater.Installed);
        screen.OpenLicenceCommand.Execute(null);
        Assert.Equal(1, _dialogs.LicenceShown);
    }

    [Fact]
    public async Task Pro_installs_a_driver_after_the_person_says_yes()
    {
        var screen = await Load(pro: true);
        Assert.False(screen.ShowProOffer);
        Assert.Equal(2, screen.Groups.SelectMany(g => g.Drivers).Count(d => d.CanInstall));

        var driver = screen.Groups[0].Drivers[0];
        await driver.InstallCommand.ExecuteAsync(null);

        Assert.Contains("restore point", Assert.Single(_dialogs.Asked));
        Assert.Equal(driver.Item.Offer!.Id, Assert.Single(_updater.Installed).Id);
        Assert.StartsWith("Installed ", driver.ProgressText);
        Assert.False(driver.CanInstall);
        Assert.Equal("Newer driver available (1)", screen.Groups[0].Title);
        Assert.True(screen.IsUndoOpen);
        Assert.Contains("AM Update: before driver updates", screen.PointText);
        Assert.False(screen.NeedsRestart);
        Assert.False(screen.IsBusy);
    }

    [Fact]
    public async Task Nothing_happens_if_the_person_says_no()
    {
        _dialogs.Answer = false;
        var screen = await Load(pro: true);
        await screen.Groups[0].Drivers[0].InstallCommand.ExecuteAsync(null);

        Assert.Empty(_updater.Installed);
        Assert.False(screen.IsBusy);
    }

    [Fact]
    public async Task A_restart_is_offered_and_only_happens_after_a_yes()
    {
        _updater.Outcome = DriverOutcome.InstalledNeedsRestart;
        var screen = await Load(pro: true);
        await screen.Groups[0].Drivers[0].InstallCommand.ExecuteAsync(null);
        Assert.True(screen.NeedsRestart);
        Assert.Empty(_shell.Opened);

        _dialogs.Answer = false;
        screen.RestartCommand.Execute(null);
        Assert.Empty(_shell.Opened);
        _dialogs.Answer = true;
        screen.RestartCommand.Execute(null);
        Assert.Equal(["Restart"], _shell.Opened);
    }

    [Fact]
    public async Task A_failed_install_is_explained_and_can_be_tried_again()
    {
        _updater.Outcome = DriverOutcome.DownloadFailed;
        var screen = await Load(pro: true);
        var driver = screen.Groups[0].Drivers[0];
        await driver.InstallCommand.ExecuteAsync(null);

        Assert.StartsWith("Not installed, because the download", driver.ProgressText);
        Assert.True(driver.CanInstall);
        Assert.Equal("Newer driver available (2)", screen.Groups[0].Title);
    }

    [Theory]
    [InlineData(DriverQuestion.SwitchOnProtection, "Switch on System Protection?")]
    [InlineData(DriverQuestion.Terms, "Do you agree to this driver's terms?\nThe terms.")]
    public async Task Questions_are_passed_on_to_the_person(DriverQuestion question, string expected)
    {
        _updater.Question = question;
        var screen = await Load(pro: true);
        await screen.Groups[0].Drivers[0].InstallCommand.ExecuteAsync(null);

        Assert.StartsWith(expected, _dialogs.Asked[1]);
        Assert.Single(_updater.Installed);
    }

    [Fact]
    public Task Only_one_thing_installs_at_a_time_and_there_is_time_to_stop() => WpfHost.RunAsync(async () =>
    {
        _updater.Gate = new TaskCompletionSource();
        var screen = await Load(pro: true);
        var programs = new ProgramsViewModel(new FakeChecker(), new FakeUpdater(), _dialogs, _shell, new MemoryLog(), _turn, Tools.Pro());
        programs.Follow();
        await programs.LoadAsync();
        var driver = screen.Groups[0].Drivers[0];
        var installing = driver.InstallCommand.ExecuteAsync(null);
        await Task.Delay(50);

        Assert.True(programs.IsBusy);
        Assert.False(programs.CheckAgainCommand.CanExecute(null));
        Assert.False(screen.CheckAgainCommand.CanExecute(null));
        await screen.Groups[0].Drivers[1].InstallCommand.ExecuteAsync(null);
        Assert.Single(_updater.Installed);

        Assert.True(driver.CanStop);
        driver.StopCommand.Execute(null);
        _updater.Gate.SetResult();
        await installing;
        Assert.Equal("Not installed.", driver.ProgressText);
        Assert.False(programs.IsBusy);
    });

    [Fact]
    public async Task The_ways_back_open_Windows_own_tools()
    {
        var screen = await Load(pro: true);
        screen.OpenDeviceManagerCommand.Execute(null);
        screen.OpenSystemRestoreCommand.Execute(null);
        Assert.Equal(["Device Manager", "System Restore"], _shell.Opened);
    }
}
