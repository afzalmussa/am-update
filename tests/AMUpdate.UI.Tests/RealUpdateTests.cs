using System.ComponentModel;
using System.Diagnostics;
using System.Net.Http;
using System.Runtime.InteropServices;
using AMUpdate.Core.OwnList;
using AMUpdate.Core.Programs;
using AMUpdate.Core.Updates;
using AMUpdate.Windows.Platform;
using AMUpdate.Windows.Programs;
using AMUpdate.Windows.Updates;
using Xunit.Abstractions;

namespace AMUpdate.UI.Tests;

/// <summary>
/// Really installs programs, so these do nothing unless a setting says what they may install. The build runs them on
/// its own throwaway machine. Don't set these on a PC you care about.
/// </summary>
public class RealUpdateTests(ITestOutputHelper output)
{
    private readonly MemoryLog _log = new();

    /// <summary>AMUPDATE_REAL_UPDATE lists the winget ids it may update.</summary>
    [Fact]
    public async Task Updates_a_program_with_winget_for_real()
    {
        if (Setting("AMUPDATE_REAL_UPDATE") is not { } ids)
        {
            return;
        }

        await RunAsync(async () =>
        {
            var checker = Checker();
            var allowed = ids.Split(',');
            var program = (await checker.CheckAsync()).Programs.First(p => p.InstallVersion is not null && allowed.Contains(p.WingetId));

            await UpdateAsync(new WingetUpdater(_log), program);

            var after = (await checker.CheckAsync()).Programs.First(p => p.WingetId == program.WingetId);
            Assert.NotEqual(program.Program.Version, after.Program.Version);
        });
    }

    /// <summary>
    /// AMUPDATE_REAL_LEAVE is two winget ids. It starts updating the first and stops waiting for it, then updates the
    /// second. winget runs one installer at a time, so it has to let go of the first. The first needs an ordinary
    /// installer, because winget can't let go of Windows' own kind (.msi) until it finishes.
    /// </summary>
    [Fact]
    public async Task Stops_waiting_for_an_installer_for_real()
    {
        if (Setting("AMUPDATE_REAL_LEAVE") is not { } ids)
        {
            return;
        }

        await RunAsync(async () =>
        {
            var programs = (await Checker().CheckAsync()).Programs;
            var chosen = ids.Split(',').Select(id => programs.First(p => p.InstallVersion is not null && p.WingetId == id)).ToList();
            var updater = new WingetUpdater(_log);
            var offer = await updater.PrepareAsync(chosen[0]);
            Assert.NotNull(offer);

            using var leave = new CancellationTokenSource();
            var result = await updater.UpdateAsync(offer, new LeaveOnceInstalling(leave), CancellationToken.None, leave.Token);
            Assert.Equal(UpdateOutcome.LeftRunning, result.Outcome);
            Assert.Contains(_log.Lines, l => l.Contains("winget has let go of it", StringComparison.Ordinal));

            await UpdateAsync(updater, chosen[1]);
        });
    }

    /// <summary>
    /// AMUPDATE_REAL_STUCK is a winget id. It starts updating it, freezes its installer and ends without waiting, as if AM
    /// Update had been closed with a stuck installer. The next test has to run after this one, in a new process.
    /// </summary>
    [Fact]
    public async Task Leaves_a_stuck_installer_behind_for_real()
    {
        if (Setting("AMUPDATE_REAL_STUCK") is not { } id)
        {
            return;
        }

        await RunAsync(async () =>
        {
            var program = (await Checker().CheckAsync()).Programs.First(p => p.InstallVersion is not null && p.WingetId == id);
            var updater = new WingetUpdater(_log);
            var offer = await updater.PrepareAsync(program);
            Assert.NotNull(offer);
            var seen = Process.GetProcesses().Select(p => p.Id).ToHashSet();
            _ = updater.UpdateAsync(offer, new Steps([]));

            var maker = id.Split('.')[0];
            for (var end = DateTime.UtcNow.AddMinutes(2); DateTime.UtcNow < end; await Task.Delay(50))
            {
                foreach (var installer in Process.GetProcesses().Where(p => seen.Add(p.Id)))
                {
                    var path = PathOf(installer);
                    _log.Lines.Add($"Started: {installer.ProcessName}, {path}.");
                    if (path?.Contains(maker, StringComparison.OrdinalIgnoreCase) != true)
                    {
                        continue;
                    }

                    Assert.Equal(0, NtSuspendProcess(installer.Handle));
                    _log.Lines.Add($"Froze {installer.ProcessName}.");
                    return;
                }
            }

            Assert.Fail("The installer never started.");
        });
    }

    /// <summary>AMUPDATE_REAL_AFTER is a winget id to update while the frozen installer from the test above is in the way.</summary>
    [Fact]
    public async Task Clears_a_stuck_installer_from_an_earlier_run_for_real()
    {
        if (Setting("AMUPDATE_REAL_AFTER") is not { } id)
        {
            return;
        }

        await RunAsync(async () =>
        {
            var program = (await Checker().CheckAsync()).Programs.First(p => p.InstallVersion is not null && p.WingetId == id);
            var updater = new WingetUpdater(_log);
            var offer = await updater.PrepareAsync(program);
            Assert.NotNull(offer);

            using var leave = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            var steps = new List<UpdateProgress>();
            var result = await updater.UpdateAsync(offer, new Steps(steps), CancellationToken.None, leave.Token);
            Assert.Contains(steps, s => s.Behind is not null);
            Assert.Equal(UpdateOutcome.WayCleared, result.Outcome);

            await UpdateAsync(updater, program);
        });
    }

    private static string? PathOf(Process process)
    {
        try
        {
            return process.MainModule?.FileName;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            return null;
        }
    }

    [DllImport("ntdll.dll")]
    private static extern int NtSuspendProcess(IntPtr process);

    /// <summary>
    /// AMUPDATE_REAL_LIST is a signed list, AMUPDATE_REAL_LIST_KEY its public key, and AMUPDATE_REAL_LIST_IDS the
    /// programs from it that may be installed.
    /// </summary>
    [Fact]
    public async Task Installs_from_our_own_list_for_real()
    {
        if (Setting("AMUPDATE_REAL_LIST") is not { } file || Setting("AMUPDATE_REAL_LIST_KEY") is not { } key || Setting("AMUPDATE_REAL_LIST_IDS") is not { } ids)
        {
            return;
        }

        await RunAsync(async () =>
        {
            var list = SignedAppList.Read(File.ReadAllBytes(file), key, DateTimeOffset.UtcNow);
            using var http = new HttpClient();
            var updater = new OwnListUpdater(http, _log);
            foreach (var id in ids.Split(','))
            {
                var entry = Assert.Single(list.Programs, p => p.Id == id);
                var before = new CheckedProgram(new InstalledProgram(entry.Name.Trim('*', ' '), entry.Publisher, "0.1"), ProgramStatus.UpdateAvailable)
                {
                    LatestVersion = entry.Version,
                    InstallVersion = entry.Version,
                    Entry = entry,
                };

                var changed = await updater.UpdateAsync(new UpdateOffer(before with { Entry = entry with { Sha256 = new string('0', 64) } }, entry.Version), new Steps([]));
                Assert.Equal(UpdateOutcome.WrongFile, changed.Outcome);
                var other = await updater.UpdateAsync(new UpdateOffer(before with { Entry = entry with { Company = "Somebody Else Ltd" } }, entry.Version), new Steps([]));
                Assert.Equal(UpdateOutcome.WrongFile, other.Outcome);

                await UpdateAsync(updater, before);

                var installed = Installed().Read().FirstOrDefault(entry.Matches);
                Assert.NotNull(installed);
                _log.Lines.Add($"Windows now lists {installed.Name} {installed.Version}, by {installed.Publisher}, file {installed.MainFile}.");
                Assert.True(VersionOrder.Compare(installed.Version, entry.Version) >= 0);

                // With the program really there, its own signature is compared as well.
                await UpdateAsync(updater, before with { Program = installed });
            }
        });
    }

    private async Task UpdateAsync(IProgramUpdater updater, CheckedProgram program)
    {
        var offer = await updater.PrepareAsync(program);
        Assert.NotNull(offer);
        _log.Lines.Add($"Offer: {offer.Version}, terms {offer.TermsAddress}.");
        var steps = new List<UpdateProgress>();
        var result = await updater.UpdateAsync(offer, new Steps(steps));
        _log.Lines.Add($"Steps: {string.Join(" ", steps.Select(s => $"{s.Stage} {s.Percent}").Distinct().Take(12))}");
        Assert.True(result.IsGood, result.ToString());
        Assert.Contains(steps, s => s.Stage == UpdateStage.Downloading);
    }

    private async Task RunAsync(Func<Task> test)
    {
        try
        {
            await test();
        }
        finally
        {
            _log.Lines.Where(l => !l.Contains("CouldNotCheck", StringComparison.Ordinal)).ToList().ForEach(output.WriteLine);
        }
    }

    private InstalledProgramReader Installed() => new(new WindowsRegistryReader(), _log);

    private ProgramChecker Checker() => new([Installed()], new WingetCatalogue(_log), new NoList(), OwnUpdaters.BuiltIn(), _log);

    private static string? Setting(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value ? value : null;

    private sealed class NoList : IAppListSource
    {
        public Task<AppList> ReadAsync(CancellationToken cancellationToken = default) => Task.FromResult(AppList.Empty);
    }

    private sealed class LeaveOnceInstalling(CancellationTokenSource leave) : IProgress<UpdateProgress>
    {
        public void Report(UpdateProgress value)
        {
            if (value.Stage == UpdateStage.Installing)
            {
                leave.CancelAfter(TimeSpan.FromSeconds(1));
            }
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
