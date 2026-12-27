using AMUpdate.Core.Drivers;
using AMUpdate.ViewModels;

namespace AMUpdate.UI.Tests;

public class DriversViewModelTests
{
    private readonly FakeShell _shell = new();
    private readonly FakeDriverChecker _checker = new();

    private async Task<DriversViewModel> Load()
    {
        var screen = new DriversViewModel(_checker, _shell, new MemoryLog());
        await screen.LoadAsync();
        return screen;
    }

    [Fact]
    public async Task Groups_every_device_and_opens_the_ones_worth_a_look()
    {
        var screen = await Load();

        Assert.Equal(Enum.GetValues<DriverStatus>(), screen.Groups.Select(g => g.Status));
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
}
