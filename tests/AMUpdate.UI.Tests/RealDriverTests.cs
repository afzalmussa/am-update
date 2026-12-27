using AMUpdate.Core.DriverInstalls;
using AMUpdate.Windows.Drivers;
using Xunit.Abstractions;

namespace AMUpdate.UI.Tests;

/// <summary>
/// Switches on System Protection, makes a restore point and installs an update, all for real, so these do nothing
/// unless AMUPDATE_REAL_DRIVERS is set. The build runs them on its own throwaway Windows 11 machine. Don't set it on a
/// PC you care about.
/// </summary>
public class RealDriverTests(ITestOutputHelper output)
{
    private static bool IsWanted => Environment.GetEnvironmentVariable("AMUPDATE_REAL_DRIVERS") is { Length: > 0 };

    private readonly MemoryLog _log = new();

    [Fact]
    public Task Makes_a_restore_point_and_reuses_it() => RunAsync(async () =>
    {
        var points = new WindowsRestorePoints();
        Assert.False(points.IsBlocked);
        output.WriteLine($"System Protection on: {points.IsOn}. Restore points: {points.Read().Count}.");

        var talk = new Talk { Answer = false };
        if (points.IsOn == false)
        {
            Assert.Equal(RestorePointAnswer.Refused, (await new RestorePointMaker(points, _log).MakeAsync(talk)).Answer);
            Assert.False(points.IsOn);
            Assert.Empty(points.Read());
        }

        talk.Answer = true;
        var (answer, point) = await new RestorePointMaker(points, _log).MakeAsync(talk);
        Assert.Equal(RestorePointAnswer.Ready, answer);
        Assert.Equal(RestorePointMaker.Description, point!.Description);
        Assert.True((DateTimeOffset.UtcNow - point.Created).Duration() < TimeSpan.FromMinutes(5), $"{point.Created:u}");
        Assert.True(points.IsOn);

        var again = await new RestorePointMaker(points, _log).MakeAsync(talk);
        Assert.Equal(point, again.Point);
    });

    /// <summary>A build machine has no newer drivers, so this tries the same steps with one of Windows' ordinary updates.</summary>
    [Fact]
    public Task Downloads_and_installs_with_Windows_Update() => RunAsync(() => Task.Run(() =>
    {
        const string question = "IsInstalled=0 and IsHidden=0 and Type='Software'";
        var answer = WindowsUpdateDrivers.OpenSession().CreateUpdateSearcher().Search(question);
        output.WriteLine($"Windows Update offers {(int)answer.Updates.Count} updates.");
        for (var i = 0; i < (int)answer.Updates.Count; i++)
        {
            var update = answer.Updates.Item(i);
            string title = update.Title;
            output.WriteLine(title);
            if (title.Contains("Security Intelligence", StringComparison.Ordinal) == false)
            {
                continue;
            }

            var source = new WindowsDriverSource(_log, question);
            Assert.False(source.NeedsRestartFirst);
            Assert.Null(source.Find(new DriverRequest(Guid.NewGuid().ToString(), 1)));
            Assert.Null(source.Find(new DriverRequest("' or 1=1", 1)));
            var request = new DriverRequest((string)update.Identity.UpdateID, (int)update.Identity.RevisionNumber);
            var package = source.Find(request);
            Assert.NotNull(package);
            Assert.Null(package.Terms);
            Assert.True(package.Download());
            var installed = package.Install();
            output.WriteLine($"Install answer: {installed}");
            Assert.True(installed.Worked);
            Assert.Null(source.Find(request));

            // The driver question never finds an ordinary update.
            Assert.Null(new WindowsDriverSource(_log).Find(request));
        }
    }));

    /// <summary>The whole round trip with the finished app: permission, the second copy, its answer and its log.</summary>
    [Fact]
    public Task The_finished_app_answers_with_administrator_permission() => RunAsync(async () =>
    {
        var program = Environment.GetEnvironmentVariable("AMUPDATE_REAL_DRIVERS")!;
        var talk = new Talk { Answer = true };
        var id = Guid.NewGuid().ToString();
        var run = await new DriverHelper(program, _log).InstallAsync([new DriverRequest(id, 1)], talk);

        Assert.Equal(new DriverResult(id, DriverOutcome.Gone), Assert.Single(run.Results));
        Assert.Contains(talk.Steps, s => s.Stage == DriverStage.Checking);
        Assert.Contains(_log.Lines, l => l.Contains("Installing: Windows lists", StringComparison.Ordinal));
    });

    private async Task RunAsync(Func<Task> test)
    {
        if (IsWanted == false)
        {
            return;
        }

        try
        {
            await test();
        }
        finally
        {
            _log.Lines.ForEach(output.WriteLine);
        }
    }

    private sealed class Talk : IDriverTalk
    {
        public bool Answer { get; set; }

        public List<DriverProgress> Steps { get; } = [];

        public void Report(DriverProgress progress) => Steps.Add(progress);

        public Task<bool> AskAsync(DriverQuestion question, string? detail = null) => Task.FromResult(Answer);
    }
}
