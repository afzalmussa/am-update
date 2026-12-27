using System.Diagnostics;
using AMUpdate.Core.Configuration;
using AMUpdate.Windows.Pro;
using Xunit.Abstractions;

namespace AMUpdate.UI.Tests;

/// <summary>
/// Adds a real scheduled task under a name of its own and takes it away again, then starts the finished app the way
/// that task would. Does nothing unless AMUPDATE_REAL_WEEKLY is the path of the finished app, as it is on the build machine.
/// </summary>
public class RealWeeklyTests(ITestOutputHelper output)
{
    [Fact]
    public void Windows_accepts_the_task_and_the_app_runs_without_a_window()
    {
        if (Environment.GetEnvironmentVariable("AMUPDATE_REAL_WEEKLY") is not { Length: > 0 } program)
        {
            return;
        }

        var log = new MemoryLog();
        var copy = Path.Combine(Tools.Folder(), "app", "AMUpdate.exe");
        var schedule = new WindowsWeeklyCheckSchedule(program, copy, $"AM Update test {Guid.NewGuid():N}", log);
        try
        {
            Assert.False(schedule.Read().IsOn);
            Assert.True(schedule.TurnOn());
            var status = schedule.Read();
            output.WriteLine($"Next run: {status.NextRun}");
            Assert.True(status.IsOn);
            Assert.InRange(status.NextRun!.Value - DateTimeOffset.Now, TimeSpan.FromDays(6), TimeSpan.FromDays(8));
            Assert.Null(status.LastRun);
            Assert.True(File.Exists(copy));

            schedule.KeepUpToDate();
            Assert.DoesNotContain(log.Lines, l => l.StartsWith("Warning", StringComparison.Ordinal));

            using var app = Process.Start(copy, AppOptions.WeeklyCheckFlag)!;
            Assert.True(app.WaitForExit(TimeSpan.FromMinutes(2)), "The weekly check didn't close by itself.");
            var today = Directory.GetFiles(AppPaths.Logs, "*.log").MaxBy(File.GetLastWriteTime)!;
            Assert.Contains("so the weekly check didn't run", File.ReadAllText(today));

            Assert.True(schedule.TurnOff());
            Assert.False(schedule.Read().IsOn);
            Assert.False(File.Exists(copy));
            Assert.True(schedule.TurnOff());
        }
        finally
        {
            schedule.TurnOff();
            log.Lines.ForEach(output.WriteLine);
        }
    }
}
