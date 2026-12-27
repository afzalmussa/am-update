using AMUpdate.Core.Logging;
using AMUpdate.Core.Programs;
using AMUpdate.Tests.Support;

namespace AMUpdate.Tests.Programs;

public class ProgramCheckerTests
{
    private readonly MemoryLog _log = new();

    private static InstalledProgram Program(string name, string? version = "1.0", string? key = null) =>
        new(name, "Maker", version) { Keys = [key ?? name] };

    private static WingetProgram Known(string name, string? installed, string? latest, bool hasUpdate, params string[] codes) =>
        new($"Maker.{name}", name, installed, latest, hasUpdate) { ProductCodes = codes };

    private Task<CheckResult> Check(IReadOnlyList<InstalledProgram> programs, IReadOnlyList<WingetProgram>? winget) =>
        new ProgramChecker([new Programs(programs)], new Winget(winget), OwnUpdaters.BuiltIn(), _log).CheckAsync();

    private async Task<CheckedProgram> CheckOne(InstalledProgram program, params WingetProgram[] winget) =>
        Assert.Single((await Check([program], winget)).Programs);

    [Fact]
    public async Task A_newer_version_is_an_update()
    {
        var item = await CheckOne(Program("VLC", "3.0.20", "VLC media player"), Known("VLC", "3.0.20", "3.0.21", true, "vlc media player"));

        Assert.Equal(ProgramStatus.UpdateAvailable, item.Status);
        Assert.Equal("3.0.21", item.LatestVersion);
        Assert.Equal("Maker.VLC", item.WingetId);
    }

    [Fact]
    public async Task The_latest_version_is_up_to_date() =>
        Assert.Equal(ProgramStatus.UpToDate, (await CheckOne(Program("VLC", "3.0.21"), Known("VLC", "3.0.21", "3.0.21", false, "VLC"))).Status);

    [Fact]
    public async Task An_unknown_installed_version_is_never_called_an_update()
    {
        var item = await CheckOne(Program("Tool", null), Known("Tool", null, "5.1", true, "Tool"));

        Assert.Equal(ProgramStatus.VersionUnknown, item.Status);
        Assert.Equal("5.1", item.LatestVersion);
    }

    [Fact]
    public async Task A_program_nothing_recognises_is_still_listed() =>
        Assert.Equal(ProgramStatus.CouldNotCheck, (await CheckOne(Program("Sage 50"))).Status);

    [Fact]
    public async Task A_match_with_no_latest_version_is_not_called_up_to_date() =>
        Assert.Equal(ProgramStatus.CouldNotCheck, (await CheckOne(Program("Tool"), Known("Tool", "1.0", null, false, "Tool"))).Status);

    [Fact]
    public async Task Without_winget_every_program_is_still_listed()
    {
        var result = await Check([Program("VLC"), Program("7-Zip"), Program("Portal 2", key: "Steam App 620")], null);

        Assert.False(result.WingetAnswered);
        Assert.Equal(2, result.Count(ProgramStatus.CouldNotCheck));
        Assert.Equal(1, result.Count(ProgramStatus.UpdatesItself));
    }

    [Fact]
    public async Task Programs_with_their_own_updater_are_left_to_it()
    {
        var item = await CheckOne(Program("Portal 2", "1.0", "Steam App 620"), Known("Portal 2", "1.0", "2.0", true, "Steam App 620"));

        Assert.Equal(ProgramStatus.UpdatesItself, item.Status);
        Assert.Equal("Steam", item.Updater);
    }

    [Fact]
    public async Task Drivers_are_never_offered_as_a_program_update() =>
        Assert.Equal(ProgramStatus.CouldNotCheck,
            (await CheckOne(Program("NVIDIA PhysX") with { IsDriver = true }, Known("NVIDIA PhysX", "1.0", "2.0", true, "NVIDIA PhysX"))).Status);

    [Fact]
    public async Task A_name_only_matches_when_the_version_agrees_too()
    {
        // Two copies of Blender. winget only answered for the newer one.
        var result = await Check(
            [Program("Blender", "4.2", "old"), Program("Blender", "5.0", "new")],
            [Known("Blender", "5.0", "5.0", false)]);

        Assert.Equal(ProgramStatus.UpToDate, result.Programs.Single(p => p.Program.Version == "5.0").Status);
        Assert.Equal(ProgramStatus.CouldNotCheck, result.Programs.Single(p => p.Program.Version == "4.2").Status);
    }

    [Fact]
    public async Task A_program_in_both_of_Windows_lists_appears_once()
    {
        var item = Assert.Single((await Check(
            [Program("Microsoft Edge", "159.0", "Microsoft Edge"), Program("Microsoft Edge", "159.0", "Microsoft.MicrosoftEdge.Stable_8wekyb3d8bbwe") with { Source = ProgramSource.Package }],
            [Known("Microsoft Edge", "159.0", "160.0", true, "Microsoft Edge")])).Programs);

        Assert.Equal(ProgramStatus.UpdateAvailable, item.Status);
        Assert.Equal(2, item.Program.Keys.Count);
    }

    [Fact]
    public async Task Updates_come_first_and_every_program_is_in_the_log()
    {
        var result = await Check(
            [Program("Aardvark"), Program("VLC"), Program("Zebra")],
            [Known("VLC", "1.0", "1.0", false, "VLC"), Known("Zebra", "1.0", "2.0", true, "Zebra")]);

        Assert.Equal(["Zebra", "Aardvark", "VLC"], result.Programs.Select(p => p.Program.Name));
        Assert.All(result.Programs, p => Assert.True(_log.Has(LogLevel.Info, p.Program.Name)));
    }

    private sealed class Programs(IReadOnlyList<InstalledProgram> programs) : IInstalledPrograms
    {
        public IReadOnlyList<InstalledProgram> Read() => programs;
    }

    private sealed class Winget(IReadOnlyList<WingetProgram>? answer) : IWingetCatalogue
    {
        public Task<IReadOnlyList<WingetProgram>?> ReadAsync(CancellationToken cancellationToken = default) => Task.FromResult(answer);
    }
}
