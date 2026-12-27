using AMUpdate.Core.Drivers;
using AMUpdate.Core.Logging;

namespace AMUpdate.Core.DriverInstalls;

/// <summary>
/// Does the installing, with administrator permission. It trusts nothing it's told: it asks Windows Update for each
/// driver again and applies the same rules as the scan, so it can only ever install a newer driver that Windows Update
/// has for this PC. Nothing is installed without a restore point, and it stops at the first one that goes wrong.
/// </summary>
public sealed class DriverInstallRunner(IDriverSource source, IDeviceList devices, RestorePointMaker restorePoints, IAppLog log)
{
    public async Task<DriverRun> RunAsync(IReadOnlyList<DriverRequest> wanted, IDriverTalk talk, CancellationToken stop = default)
    {
        var outcomes = wanted.ToDictionary(w => w.Id, _ => DriverOutcome.NotStarted);
        talk.Report(new DriverProgress(null, DriverStage.Checking));
        if (source.NeedsRestartFirst)
        {
            log.Info("Windows needs a restart before it can install anything else.");
            return DriverRun.All(wanted, DriverOutcome.RestartFirst);
        }

        var ready = new List<(DriverRequest Request, IDriverPackage Package)>();
        var before = await devices.ReadAsync(CancellationToken.None).ConfigureAwait(false);
        foreach (var request in wanted)
        {
            var (package, refused) = Look(request, before);
            if (package is null)
            {
                outcomes[request.Id] = refused;
            }
            else if (package.Terms is { } terms && await talk.AskAsync(DriverQuestion.Terms, terms).ConfigureAwait(false) == false)
            {
                outcomes[request.Id] = DriverOutcome.TermsRefused;
            }
            else
            {
                package.AcceptTerms();
                ready.Add((request, package));
            }
        }

        if (ready.Count == 0 || stop.IsCancellationRequested)
        {
            return Finish(null);
        }

        talk.Report(new DriverProgress(null, DriverStage.RestorePoint));
        var (answer, point) = await restorePoints.MakeAsync(talk).ConfigureAwait(false);
        if (point is null)
        {
            foreach (var (request, _) in ready)
            {
                outcomes[request.Id] = answer switch
                {
                    RestorePointAnswer.Blocked => DriverOutcome.ProtectionBlocked,
                    RestorePointAnswer.Refused => DriverOutcome.ProtectionOff,
                    _ => DriverOutcome.RestorePointFailed,
                };
            }

            return Finish(null);
        }

        foreach (var (request, package) in ready)
        {
            if (stop.IsCancellationRequested)
            {
                log.Info("The person stopped before the next driver.");
                break;
            }

            var outcome = await InstallAsync(request, package, talk, before, stop).ConfigureAwait(false);
            outcomes[request.Id] = outcome;
            log.Info($"{package.Offer.Title}: {outcome}.");
            if (outcome is not (DriverOutcome.Installed or DriverOutcome.InstalledNeedsRestart))
            {
                break;
            }
        }

        return Finish(point);

        DriverRun Finish(RestorePoint? made) => new([.. wanted.Select(w => new DriverResult(w.Id, outcomes[w.Id]))], made);
    }

    private (IDriverPackage? Package, DriverOutcome Refused) Look(DriverRequest request, IReadOnlyList<Device> list)
    {
        if (source.Find(request) is not { } package)
        {
            log.Info($"Windows Update no longer offers {request.Id}.");
            return (null, DriverOutcome.Gone);
        }

        var offer = package.Offer;
        var fits = list.Where(d => DriverRules.Fits(d, offer)).ToList();
        if (DriverRules.IsLeftAlone(offer) || fits.Any(DriverRules.IsLeftAlone))
        {
            log.Warning($"{offer.Title} is one AM Update never changes.");
            return (null, DriverOutcome.LeftAlone);
        }

        if (fits.Any(d => DriverRules.IsNewer(d, offer)) == false)
        {
            log.Info($"{offer.Title} isn't newer than what's here.");
            return (null, DriverOutcome.Gone);
        }

        return (package, default);
    }

    private async Task<DriverOutcome> InstallAsync(DriverRequest request, IDriverPackage package, IDriverTalk talk, IReadOnlyList<Device> before, CancellationToken stop)
    {
        if (source.NeedsRestartFirst)
        {
            return DriverOutcome.RestartFirst;
        }

        talk.Report(new DriverProgress(request.Id, DriverStage.Downloading));
        if (package.Download() == false)
        {
            return DriverOutcome.DownloadFailed;
        }

        if (stop.IsCancellationRequested)
        {
            log.Info("The person stopped before this one was installed.");
            return DriverOutcome.NotStarted;
        }

        talk.Report(new DriverProgress(request.Id, DriverStage.Installing));
        var answer = package.Install();
        log.Info($"Windows' answer for {package.Offer.Title}: {answer.Detail}.");
        if (answer.Worked == false)
        {
            return DriverOutcome.Failed;
        }

        return answer.NeedsRestart ? DriverOutcome.InstalledNeedsRestart
            : await HasNewProblemAsync(package.Offer, before).ConfigureAwait(false) ? DriverOutcome.InstalledWithProblem
            : DriverOutcome.Installed;
    }

    /// <summary>Whether a device this driver is for stopped working. A device can take a few seconds to come back.</summary>
    private async Task<bool> HasNewProblemAsync(OfferedDriver offer, IReadOnlyList<Device> before)
    {
        var worked = before.Where(d => d.Problem == 0 && DriverRules.Fits(d, offer)).Select(d => d.Id).ToHashSet();
        for (var look = 0; ; look++)
        {
            var broken = (await devices.ReadAsync(CancellationToken.None).ConfigureAwait(false)).Where(d => d.Problem != 0 && worked.Contains(d.Id)).ToList();
            if (broken.Count == 0)
            {
                return false;
            }

            if (look == 5)
            {
                log.Warning($"Now has a problem: {string.Join(", ", broken.Select(d => $"{d.Name} (code {d.Problem})"))}.");
                return true;
            }

            await Task.Delay(SettleTime).ConfigureAwait(false);
        }
    }

    internal TimeSpan SettleTime { get; init; } = TimeSpan.FromSeconds(3);
}
