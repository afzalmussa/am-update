using AMUpdate.Core.Programs;
using AMUpdate.Core.Updates;
using AMUpdate.ViewModels;

namespace AMUpdate.UI.Tests;

public class ProgramsViewModelTests
{
    private readonly FakeChecker _checker = new();
    private readonly FakeShell _shell = new();
    private readonly MemoryLog _log = new();

    private readonly FakeUpdater _updater = new();
    private readonly FakeDialogs _dialogs = new();

    private ProgramsViewModel Create() => new(_checker, _updater, _dialogs, _shell, _log, new InstallTurn(), Tools.Pro());

    private async Task<(ProgramsViewModel Screen, ProgramViewModel Vlc)> Load()
    {
        var model = Create();
        await model.LoadAsync();
        return (model, model.Groups[0].Programs.Single(p => p.Name == "VLC media player"));
    }

    /// <summary>Progress arrives on the thread that started the update, so this has to be the UI thread, as in the app.</summary>
    private static Task Update(ProgramViewModel program) => WpfHost.RunAsync(() => program.UpdateCommand.ExecuteAsync(null));

    [Fact]
    public async Task Groups_every_program_by_its_status()
    {
        var model = Create();
        await model.LoadAsync();

        Assert.Equal(["Update available (3)", "Version unknown (1)", "Couldn't check (2)", "Updated by something else (2)", "Up to date (1)", "Parts of other programs (1)"],
            model.Groups.Select(g => g.Title));
        Assert.Equal(Samples.Programs.Count, model.Groups.Sum(g => g.Programs.Count));
        Assert.False(model.HasNote);
    }

    [Fact]
    public async Task Only_the_groups_worth_looking_at_start_open()
    {
        var model = Create();
        await model.LoadAsync();

        Assert.Equal([true, true, true, false, false, false], model.Groups.Select(g => g.IsOpen));
    }

    [Fact]
    public async Task Cannot_check_again_while_a_check_is_running()
    {
        _checker.Gate = new TaskCompletionSource();
        var model = Create();
        var loading = model.LoadAsync();

        Assert.True(model.IsChecking);
        Assert.False(model.CheckAgainCommand.CanExecute(null));

        _checker.Gate.SetResult();
        await loading;
        Assert.False(model.IsChecking);
        Assert.True(model.CheckAgainCommand.CanExecute(null));
    }

    [Fact]
    public async Task Explains_when_winget_is_not_working()
    {
        _checker.Result = _checker.Result with { WingetAnswered = false };
        var model = Create();
        await model.LoadAsync();

        Assert.Equal(ProgramsText.NoWinget, model.NoteText);
        Assert.NotEmpty(model.Groups);
    }

    [Fact]
    public async Task A_failed_check_is_explained_and_can_be_tried_again()
    {
        _checker.Problem = new InvalidOperationException("broken");
        var model = Create();
        await model.LoadAsync();
        Assert.Equal(ProgramsText.Failed, model.NoteText);

        _checker.Problem = null;
        await model.CheckAgainCommand.ExecuteAsync(null);
        Assert.False(model.HasNote);
        Assert.Equal(6, model.Groups.Count);
    }

    [Fact]
    public async Task The_website_link_is_only_shown_where_it_helps()
    {
        var model = Create();
        await model.LoadAsync();
        var programs = model.Groups.SelectMany(g => g.Programs).ToList();

        Assert.Equal(["PowerShell 7-x64", "Label Maker", "Village Accounts 2019"], programs.Where(p => p.HasWebsite).Select(p => p.Name));

        var accounts = programs.Single(p => p.Name == "Village Accounts 2019");
        Assert.Equal("Open example.org", accounts.WebsiteText);
        accounts.OpenWebsiteCommand.Execute(null);
        Assert.Equal(["https://www.example.org/"], _shell.Opened);
    }

    [Fact]
    public async Task Updates_a_program_after_the_person_says_yes()
    {
        var (screen, vlc) = await Load();
        await Update(vlc);

        Assert.Contains("version 3.0.21", Assert.Single(_dialogs.Asked));
        Assert.Equal(["VLC media player"], _updater.Updated);
        Assert.Equal("Updated to 3.0.21.", vlc.ProgressText);
        Assert.False(vlc.CanUpdate);
        Assert.Equal("Update available (2)", screen.Groups[0].Title);
        Assert.StartsWith("2 of your", screen.SummaryText);
        Assert.False(screen.IsBusy);
    }

    [Fact]
    public async Task Nothing_is_installed_if_the_person_says_no()
    {
        _dialogs.Answer = false;
        var (_, vlc) = await Load();
        await Update(vlc);

        Assert.Empty(_updater.Updated);
        Assert.False(vlc.HasProgress);
        Assert.True(vlc.CanUpdate);
    }

    [Fact]
    public async Task A_failed_update_is_explained_and_can_be_tried_again()
    {
        _updater.Result = new(UpdateOutcome.InUse);
        var (screen, vlc) = await Load();
        await Update(vlc);

        Assert.Equal("Not updated, because it's open. Close it, then try again.", vlc.ProgressText);
        Assert.True(vlc.CanUpdate);
        Assert.Equal("Update available (3)", screen.Groups[0].Title);
    }

    [Fact]
    public async Task An_update_that_has_gone_is_explained()
    {
        _updater.IsThere = false;
        var (_, vlc) = await Load();
        await Update(vlc);

        Assert.Single(_dialogs.Messages);
        Assert.Empty(_dialogs.Asked);
        Assert.True(vlc.CanUpdate);
    }

    [Fact]
    public async Task Only_one_update_runs_at_a_time_and_a_download_can_be_stopped()
    {
        await WpfHost.RunAsync(async () =>
        {
            _updater.Gate = new TaskCompletionSource();
            var (screen, vlc) = await Load();
            var updating = vlc.UpdateCommand.ExecuteAsync(null);
            await Task.Delay(50);

            Assert.True(screen.IsUpdating);
            Assert.False(screen.CheckAgainCommand.CanExecute(null));
            Assert.Equal("Downloading, 40% done.", vlc.ProgressText);
            await screen.Groups[0].Programs[0].UpdateCommand.ExecuteAsync(null);
            Assert.Single(_updater.Updated);

            Assert.True(vlc.CanStop);
            vlc.StopCommand.Execute(null);
            await updating;
            Assert.False(screen.IsBusy);
            Assert.True(vlc.CanUpdate);
        });
    }

    [Fact]
    public async Task The_makers_terms_can_be_read_before_answering()
    {
        var (_, vlc) = await Load();
        await Update(vlc);
        _dialogs.Link!.Open();

        Assert.Equal(["https://www.example.com/terms"], _shell.Opened);
    }

    [Fact]
    public async Task A_version_that_cannot_be_installed_gets_a_link_and_no_button()
    {
        var (screen, _) = await Load();
        var powerShell = screen.Groups[0].Programs.Single(p => p.Name.StartsWith("PowerShell", StringComparison.Ordinal));

        Assert.False(powerShell.CanUpdate);
        Assert.True(powerShell.HasWebsite);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Offers_to_tell_us_about_programs_nothing_recognised(bool hasEmail)
    {
        var shell = new FakeShell { HasEmail = hasEmail };
        var dialogs = new FakeDialogs();
        var screen = new ProgramsViewModel(new FakeChecker(), new FakeUpdater(), dialogs, shell, new MemoryLog(), new InstallTurn(), Tools.Pro());
        await screen.LoadAsync();

        var group = Assert.Single(screen.Groups, g => g.CanTellUs);
        Assert.Equal(ProgramStatus.CouldNotCheck, group.Status);
        group.TellUsCommand.Execute(null);

        Assert.Contains("Village%20Accounts%202019", Assert.Single(shell.Opened));
        Assert.Equal(hasEmail ? 0 : 1, dialogs.Messages.Count);
    }
}
