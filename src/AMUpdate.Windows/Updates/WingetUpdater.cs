using System.Runtime.InteropServices;
using AMUpdate.Core.Logging;
using AMUpdate.Core.Programs;
using AMUpdate.Core.Updates;
using AMUpdate.Windows.Programs;
using Microsoft.Management.Deployment;
using Windows.Foundation;

namespace AMUpdate.Windows.Updates;

/// <summary>
/// Updates a program with winget. winget downloads the installer from its maker, checks it's exactly the file
/// its catalogue describes, and only then opens it. This app runs without administrator permission, so an
/// installer that needs it makes Windows ask the person.
/// </summary>
public sealed class WingetUpdater(IAppLog log) : IProgramUpdater
{
    /// <summary>How long winget gets to let go of an installer the person has stopped waiting for.</summary>
    private static readonly TimeSpan LetGo = TimeSpan.FromSeconds(10);

    public Task<UpdateOffer?> PrepareAsync(CheckedProgram program, CancellationToken cancellationToken = default) =>
        Task.Run(() => Prepare(program), cancellationToken);

    public async Task<UpdateResult> UpdateAsync(UpdateOffer offer, IProgress<UpdateProgress> progress, CancellationToken cancellationToken = default, CancellationToken leave = default)
    {
        var name = offer.Program.Program.Name;
        log.Info($"Updating {name} from {offer.Program.Program.Version ?? "an unknown version"} to {offer.Version} with winget ({offer.Program.WingetId}).");
        try
        {
            var result = await Task.Run(() => RunAsync(offer, progress, cancellationToken, leave), cancellationToken).ConfigureAwait(false);
            log.Info($"{name}: {result.Outcome}{(result.Code is { } code ? $", code 0x{unchecked((uint)code):X8} ({unchecked((uint)code)})" : "")}.");
            return result;
        }
        catch (OperationCanceledException)
        {
            log.Info($"{name}: stopped by the person before it was installed.");
            return new UpdateResult(UpdateOutcome.Cancelled);
        }
        catch (Exception ex) when (WingetSession.IsProblem(ex))
        {
            log.Error($"winget couldn't update {name}.", ex);
            return new UpdateResult(UpdateOutcome.Failed, ex.HResult);
        }
    }

    private UpdateOffer? Prepare(CheckedProgram program)
    {
        try
        {
            using var session = WingetSession.Open(log);
            if (session is null || Find(session, program) is not { IsUpdateAvailable: true } package || package.DefaultInstallVersion is not { } version)
            {
                log.Warning($"winget no longer has an update for {program.Program.Name}.");
                return null;
            }

            var details = version.GetCatalogPackageMetadata();
            var terms = WingetSession.InOrder(details.Agreements).Select(a => a.Url).Append(details.LicenseUrl).Select(WebAddress.Clean).FirstOrDefault(a => a is not null);
            return new UpdateOffer(program, version.Version, terms);
        }
        catch (Exception ex) when (WingetSession.IsProblem(ex))
        {
            log.Error($"winget couldn't look up the update for {program.Program.Name}.", ex);
            return null;
        }
    }

    private async Task<UpdateResult> RunAsync(UpdateOffer offer, IProgress<UpdateProgress> progress, CancellationToken cancellationToken, CancellationToken leave)
    {
        using var session = WingetSession.Open(log);
        if (session is null || Find(session, offer.Program) is not { } package)
        {
            return new UpdateResult(UpdateOutcome.NotAvailable);
        }

        // Exactly the version the person was shown, even if a newer one appeared since.
        var version = WingetSession.InOrder(package.AvailableVersions).FirstOrDefault(v => v.Version == offer.Version);
        if (version is null)
        {
            return new UpdateResult(UpdateOutcome.NotAvailable);
        }

        var options = WingetFactory.CreateInstallOptions();
        options.PackageVersionId = version;
        options.PackageInstallMode = PackageInstallMode.Silent;
        // The person was told that installing means agreeing to the maker's terms, with a link to them.
        options.AcceptPackageAgreements = true;

        var name = offer.Program.Program.Name;
        if (await WaitForEarlierAsync(session, name, progress, cancellationToken, leave).ConfigureAwait(false) is { } instead)
        {
            return new UpdateResult(instead);
        }

        var operation = session.Manager.UpgradePackageAsync(package, options);
        var stage = UpdateStage.Waiting;
        operation.Progress = (_, step) =>
        {
            var now = Describe(step);
            if (now.Stage > stage)
            {
                stage = now.Stage;
                log.Info($"{name}: {(stage == UpdateStage.Installing ? "the installer is starting" : "downloading")}.");
            }

            progress.Report(now);
        };
        await using var stop = cancellationToken.Register(() =>
        {
            // Stopping an installer half way through can leave a program broken, so only a download is stopped.
            if (stage != UpdateStage.Installing)
            {
                operation.Cancel();
            }
        });

        // Once its installer is running, cancelling only makes winget stop waiting. The installer isn't closed.
        var left = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var leaving = leave.Register(() =>
        {
            operation.Cancel();
            left.TrySetResult();
        });

        var running = operation.AsTask();
        if (await Task.WhenAny(running, left.Task).ConfigureAwait(false) == left.Task)
        {
            var letGo = await Task.WhenAny(running, Task.Delay(LetGo, CancellationToken.None)).ConfigureAwait(false) == running;
            if (!running.IsCompletedSuccessfully)
            {
                if (stage == UpdateStage.Waiting)
                {
                    log.Info($"{name}: never started, because winget was busy.");
                    return new UpdateResult(UpdateOutcome.Blocked);
                }

                log.Info($"{name}: the person stopped waiting for the installer. winget {(letGo ? "has let go of it" : "is still waiting for it")}.");
                return new UpdateResult(UpdateOutcome.LeftRunning);
            }
        }

        InstallResult answer;
        try
        {
            answer = await running.ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (leave.IsCancellationRequested)
        {
            log.Info($"{name}: the person stopped waiting for the installer. winget has let go of it.");
            return new UpdateResult(UpdateOutcome.LeftRunning);
        }

        log.Info($"winget said {answer.Status}, 0x{unchecked((uint)(answer.ExtendedErrorCode?.HResult ?? 0)):X8}, installer code {answer.InstallerErrorCode}, restart {(answer.RebootRequired ? "needed" : "not needed")}.");
        return Meaning(answer);
    }

    /// <summary>
    /// winget runs one installer at a time, in a program of its own that carries on after AM Update closes. So one that got
    /// stuck earlier holds up everything after it until it's finished or let go of.
    /// </summary>
    /// <returns>Null when nothing is in the way, or why this one can't start.</returns>
    private async Task<UpdateOutcome?> WaitForEarlierAsync(
        WingetSession session, string name, IProgress<UpdateProgress> progress, CancellationToken cancellationToken, CancellationToken leave)
    {
        // winget can take a moment to forget an install that has just finished, and that isn't worth mentioning.
        if (session.Unfinished().Count > 0)
        {
            await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken).ConfigureAwait(false);
        }

        string? before = null;
        while (session.Unfinished() is { Count: > 0 } earlier)
        {
            var first = earlier[0].Name;
            if (first != before)
            {
                log.Info($"{name}: waiting, because winget is still busy with {string.Join(", ", earlier.Select(p => p.Name))}.");
                progress.Report(new UpdateProgress(UpdateStage.Waiting, Behind: first));
                before = first;
            }

            if (leave.IsCancellationRequested)
            {
                return await LetGoAsync(session, earlier).ConfigureAwait(false) ? UpdateOutcome.WayCleared : UpdateOutcome.Blocked;
            }

            using var either = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, leave);
            await Task.Delay(TimeSpan.FromSeconds(1), either.Token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            cancellationToken.ThrowIfCancellationRequested();
        }

        return null;
    }

    private async Task<bool> LetGoAsync(WingetSession session, IReadOnlyList<CatalogPackage> earlier)
    {
        var installs = earlier.Select(session.Follow).OfType<IAsyncOperationWithProgress<InstallResult, InstallProgress>>().ToList();

        // winget only notices a cancel once it has started following the install.
        await Task.Delay(TimeSpan.FromSeconds(1)).ConfigureAwait(false);
        foreach (var install in installs.Where(i => i.Status == AsyncStatus.Started))
        {
            install.Cancel();
        }

        var names = string.Join(", ", earlier.Select(p => p.Name));
        for (var end = DateTime.UtcNow + LetGo; DateTime.UtcNow < end; await Task.Delay(TimeSpan.FromMilliseconds(500)).ConfigureAwait(false))
        {
            if (session.Unfinished().Count == 0)
            {
                log.Info($"The person stopped waiting for {names}. winget has let go.");
                return true;
            }
        }

        log.Warning($"The person stopped waiting for {names}, but winget is still busy with it.");
        return false;
    }

    private static UpdateResult Meaning(InstallResult answer)
    {
        if (answer.Status == InstallResultStatus.Ok)
        {
            return new UpdateResult(answer.RebootRequired ? UpdateOutcome.UpdatedNeedsRestart : UpdateOutcome.Updated);
        }

        var code = answer.ExtendedErrorCode?.HResult ?? 0;
        var outcome = answer.Status switch
        {
            InstallResultStatus.BlockedByPolicy => UpdateOutcome.NotAllowed,
            InstallResultStatus.NoApplicableInstallers => UpdateOutcome.NotAvailable,
            InstallResultStatus.NoApplicableUpgrade => UpdateOutcome.AlreadyUpToDate,
            _ => code == 0 ? UpdateOutcome.Failed : InstallCodes.FromWinget(code),
        };

        if (outcome != UpdateOutcome.Failed)
        {
            return new UpdateResult(outcome, code);
        }

        return answer.InstallerErrorCode == 0
            ? new UpdateResult(UpdateOutcome.Failed, code)
            : new UpdateResult(InstallCodes.FromInstaller(answer.InstallerErrorCode), unchecked((int)answer.InstallerErrorCode));
    }

    private static UpdateProgress Describe(InstallProgress step) => step.State switch
    {
        PackageInstallProgressState.Downloading => new UpdateProgress(
            UpdateStage.Downloading,
            step.BytesRequired > 0 ? (int)Math.Clamp(step.BytesDownloaded * 100.0 / step.BytesRequired, 0, 100) : null),
        PackageInstallProgressState.Installing or PackageInstallProgressState.PostInstall or PackageInstallProgressState.Finished => new UpdateProgress(UpdateStage.Installing),
        _ => new UpdateProgress(UpdateStage.Waiting),
    };

    /// <summary>
    /// The same copy the person clicked. Someone can have two versions of a program installed, and winget lists
    /// each one separately under the same id.
    /// </summary>
    private CatalogPackage? Find(WingetSession session, CheckedProgram program)
    {
        if (program.WingetId is null)
        {
            return null;
        }

        var packages = session.Find(program.WingetId, PackageFieldMatchOption.EqualsCaseInsensitive, log).Select(m => m.CatalogPackage).Where(p => p.InstalledVersion is not null).ToList();
        return packages.FirstOrDefault(p => p.InstalledVersion.ProductCodes.Concat(p.InstalledVersion.PackageFamilyNames).Any(c => program.Program.Keys.Contains(c, StringComparer.OrdinalIgnoreCase)))
            ?? (packages.Count == 1 ? packages[0] : null);
    }
}
