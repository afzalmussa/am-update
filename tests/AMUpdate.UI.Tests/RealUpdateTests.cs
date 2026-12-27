using AMUpdate.Core.Programs;
using AMUpdate.Core.Updates;
using AMUpdate.Windows.Platform;
using AMUpdate.Windows.Programs;
using AMUpdate.Windows.Updates;
using Xunit.Abstractions;

namespace AMUpdate.UI.Tests;

/// <summary>
/// Really updates a program, so it does nothing unless AMUPDATE_REAL_UPDATE lists winget ids it may update.
/// The build runs it on its own throwaway machine. Don't set it on a PC you care about.
/// </summary>
public class RealUpdateTests(ITestOutputHelper output)
{
    [Fact]
    public async Task Updates_a_program_for_real()
    {
        if (Environment.GetEnvironmentVariable("AMUPDATE_REAL_UPDATE") is not { Length: > 0 } ids)
        {
            return;
        }

        var log = new MemoryLog();
        try
        {
            var checker = new ProgramChecker([new InstalledProgramReader(new WindowsRegistryReader(), log)], new WingetCatalogue(log), OwnUpdaters.BuiltIn(), log);
            var allowed = ids.Split(',');
            var program = (await checker.CheckAsync()).Programs.First(p => p.InstallVersion is not null && allowed.Contains(p.WingetId));

            var updater = new WingetUpdater(log);
            var offer = await updater.PrepareAsync(program);
            Assert.NotNull(offer);
            log.Lines.Add($"Offer: {offer.Version}, terms {offer.TermsAddress}.");

            var steps = new List<UpdateProgress>();
            var result = await updater.UpdateAsync(offer, new Steps(steps));
            log.Lines.Add($"Steps: {string.Join(" ", steps.Distinct())}");

            Assert.True(result.IsGood, result.ToString());
            Assert.Contains(steps, s => s.Stage == UpdateStage.Downloading);
            var after = (await checker.CheckAsync()).Programs.First(p => p.WingetId == program.WingetId);
            Assert.NotEqual(program.Program.Version, after.Program.Version);
        }
        finally
        {
            log.Lines.Where(l => !l.Contains("CouldNotCheck", StringComparison.Ordinal) && !l.Contains("no match", StringComparison.Ordinal)).ToList().ForEach(output.WriteLine);
        }
    }

    private sealed class Steps(List<UpdateProgress> steps) : IProgress<UpdateProgress>
    {
        public void Report(UpdateProgress value)
        {
            lock (steps)
            {
                steps.Add(value);
            }
        }
    }
}
