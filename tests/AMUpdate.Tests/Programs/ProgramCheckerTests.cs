using AMUpdate.Core.Logging;
using AMUpdate.Core.OwnList;
using AMUpdate.Core.Programs;
using AMUpdate.Tests.OwnList;
using AMUpdate.Tests.Support;

namespace AMUpdate.Tests.Programs;

public class ProgramCheckerTests
{
    private readonly MemoryLog _log = new();

    private AppList _list = AppList.Empty;

    private static InstalledProgram Program(string name, string? version = "1.0", string? key = null) =>
        new(name, "Maker", version) { Keys = [key ?? name] };

    private static WingetProgram Known(string name, string? installed, string? latest, bool hasUpdate, params string[] codes) =>
        new($"Maker.{name}", name, installed, latest, hasUpdate) { ProductCodes = codes };

    private Task<CheckResult> Check(IReadOnlyList<InstalledProgram> programs, IReadOnlyList<WingetProgram>? winget) =>
        new ProgramChecker([new Programs(programs)], new Winget(winget), new List(_list), OwnUpdaters.BuiltIn(), _log).CheckAsync();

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

    [Theory]
    [InlineData("WinRAR", "WinRAR 7.13 (64-bit)")]
    [InlineData("Notepad++", "Notepad++ (64-bit x64)")]
    [InlineData("OneDrive", "Microsoft OneDrive")]
    [InlineData("Microsoft Edge", "Microsoft Edge")]
    public async Task A_helper_package_is_not_a_second_program(string package, string program)
    {
        var result = await Check(
            [Program(program, "7.13"), Program(package, "1.0.0.0", "Helper_abc123") with { Source = ProgramSource.Package }],
            [Known(program, "7.13", "7.20", true, program)]);

        var item = Assert.Single(result.Programs);
        Assert.Equal((program, ProgramStatus.UpdateAvailable), (item.Program.Name, item.Status));
    }

    [Fact]
    public async Task A_package_is_kept_when_the_program_it_would_belong_to_is_a_different_one()
    {
        var result = await Check(
            [Program("Microsoft Edge WebView2 Runtime"), Program("Microsoft Edge", "2.0", "Edge_abc123") with { Source = ProgramSource.Package }], []);

        Assert.Equal(2, result.Programs.Count);
    }

    [Fact]
    public async Task A_package_winget_knows_is_a_program_in_its_own_right()
    {
        var result = await Check(
            [Program("PowerShell 7"), Program("PowerShell", "7.5", "PowerShell_abc123") with { Source = ProgramSource.Package }],
            [Known("PowerShell", "7.5", "7.6", true) with { PackageFamilyNames = ["PowerShell_abc123"] }]);

        Assert.Equal(2, result.Programs.Count);
    }

    [Theory]
    [InlineData("Microsoft Visual C++ 2013 Redistributable (x64) - 12.0.30501", ProgramSource.Installer, "12.0.30501.0")]
    [InlineData("Mozilla Maintenance Service", ProgramSource.Installer, "159.0")]
    [InlineData("WinAppRuntime.Main.1.2-p1", ProgramSource.Package, "2000.609.1413.0")]
    [InlineData("Dev Home", ProgramSource.Package, "0.0.0.0")]
    public async Task Parts_of_other_programs_are_kept_apart(string name, ProgramSource source, string version) =>
        Assert.Equal(ProgramStatus.Part, (await CheckOne(Program(name, version) with { Source = source })).Status);

    [Fact]
    public async Task A_part_with_a_known_update_is_still_an_update()
    {
        const string Name = "Microsoft Visual C++ 2013 Redistributable (x64)";
        Assert.Equal(ProgramStatus.UpdateAvailable, (await CheckOne(Program(Name), Known(Name, "1.0", "2.0", true, Name))).Status);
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

    [Theory]
    [InlineData("146.0", ProgramStatus.UpdateAvailable)]
    [InlineData("146.0.1", ProgramStatus.UpToDate)]
    [InlineData("147.0", ProgramStatus.UpToDate)]
    [InlineData(null, ProgramStatus.VersionUnknown)]
    [InlineData("146.0-mine", ProgramStatus.CouldNotCheck)]
    public async Task Our_own_list_answers_when_winget_does_not(string? installed, ProgramStatus expected)
    {
        _list = new AppList(DateTimeOffset.UtcNow, [OwnListTests.Firefox]);
        var program = Assert.Single((await Check([new InstalledProgram("Mozilla Firefox (x64 en-GB)", "Mozilla", installed)], [])).Programs);

        Assert.Equal(expected, program.Status);
        Assert.Equal(expected == ProgramStatus.CouldNotCheck, program.Entry is null);
        Assert.Equal(expected == ProgramStatus.UpdateAvailable ? "146.0.1" : null, program.InstallVersion);
    }

    [Fact]
    public async Task Wingets_answer_comes_before_our_own_list()
    {
        _list = new AppList(DateTimeOffset.UtcNow, [OwnListTests.Firefox]);
        var winget = new WingetProgram("Mozilla.Firefox.en-GB", "Mozilla Firefox (x64 en-GB)", "146.0", "146.0.2", true) { InstallVersion = "146.0.2", ProductCodes = ["firefox"] };
        var program = Assert.Single((await Check([new InstalledProgram("Mozilla Firefox (x64 en-GB)", "Mozilla", "146.0") { Keys = ["firefox"] }], [winget])).Programs);

        Assert.Equal("146.0.2", program.LatestVersion);
        Assert.Null(program.Entry);
    }

    private sealed class List(AppList list) : IAppListSource
    {
        public Task<AppList> ReadAsync(CancellationToken cancellationToken = default) => Task.FromResult(list);
    }
}
