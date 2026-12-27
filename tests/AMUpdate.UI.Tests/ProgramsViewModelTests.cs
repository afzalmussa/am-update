using AMUpdate.Core.Programs;
using AMUpdate.ViewModels;

namespace AMUpdate.UI.Tests;

public class ProgramsViewModelTests
{
    private readonly FakeChecker _checker = new();
    private readonly FakeShell _shell = new();
    private readonly MemoryLog _log = new();

    private ProgramsViewModel Create() => new(_checker, _shell, _log);

    [Fact]
    public async Task Groups_every_program_by_its_status()
    {
        var model = Create();
        await model.LoadAsync();

        Assert.Equal(["Update available (2)", "Version unknown (1)", "Couldn't check (2)", "Updated by something else (2)", "Up to date (1)", "Parts of other programs (1)"],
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

        Assert.Equal(["Label Maker", "Village Accounts 2019"], programs.Where(p => p.HasWebsite).Select(p => p.Name));

        var accounts = programs.Single(p => p.Name == "Village Accounts 2019");
        Assert.Equal("Open example.org", accounts.WebsiteText);
        accounts.OpenWebsiteCommand.Execute(null);
        Assert.Equal(["https://www.example.org/"], _shell.Opened);
    }
}
