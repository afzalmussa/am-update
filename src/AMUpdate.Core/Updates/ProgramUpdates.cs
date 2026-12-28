using AMUpdate.Core.Logging;
using AMUpdate.Core.Programs;

namespace AMUpdate.Core.Updates;

/// <summary>How updating one program went.</summary>
public enum UpdateOutcome
{
    Updated,

    /// <summary>Updated, but Windows needs restarting to finish.</summary>
    UpdatedNeedsRestart,

    AlreadyUpToDate,

    /// <summary>Nothing was installed, because an earlier update is waiting for a restart.</summary>
    RestartFirst,

    /// <summary>The person said no when Windows asked for permission, or closed the installer.</summary>
    Cancelled,

    /// <summary>The program is open, so it couldn't be updated.</summary>
    InUse,

    /// <summary>Windows is already installing something else.</summary>
    Busy,

    NoInternet,

    NotEnoughSpace,

    /// <summary>Settings on this PC, usually from a workplace or school, don't allow it.</summary>
    NotAllowed,

    /// <summary>There's no installer that suits this PC or the copy that's installed.</summary>
    NotAvailable,

    /// <summary>The downloaded file wasn't the one the maker published, so it was never opened.</summary>
    WrongFile,

    /// <summary>The installer is signed by a different company from the copy on this PC, so it was never opened.</summary>
    OtherCompany,

    /// <summary>The person stopped waiting for the installer, so nobody knows whether it finished.</summary>
    LeftRunning,

    /// <summary>An earlier installer was in the way and has been let go of, so this one can start now.</summary>
    WayCleared,

    /// <summary>Nothing was installed, because winget is still busy with an earlier installer.</summary>
    Blocked,

    Failed,
}

/// <param name="Code">The installer's or Windows' own number for what went wrong, for the log.</param>
public sealed record UpdateResult(UpdateOutcome Outcome, int? Code = null)
{
    public bool IsGood => Outcome is UpdateOutcome.Updated or UpdateOutcome.UpdatedNeedsRestart or UpdateOutcome.AlreadyUpToDate;
}

public enum UpdateStage
{
    Waiting,
    Downloading,
    Installing,
}

/// <param name="Percent">How far the stage has got, or null if it doesn't say.</param>
/// <param name="Behind">While it's waiting, the program whose installer has to finish first.</param>
public sealed record UpdateProgress(UpdateStage Stage, int? Percent = null, string? Behind = null);

/// <summary>What will be installed, looked up just before the person is asked.</summary>
/// <param name="TermsAddress">The maker's terms, when the catalogue has a link to them.</param>
public sealed record UpdateOffer(CheckedProgram Program, string Version, string? TermsAddress = null);

/// <summary>Updates one program at a time. Behind an interface so screens can be tested without installing anything.</summary>
public interface IProgramUpdater
{
    /// <summary>Looks up exactly what would be installed. Nothing is downloaded yet.</summary>
    /// <returns>Null if the update isn't there any more.</returns>
    Task<UpdateOffer?> PrepareAsync(CheckedProgram program, CancellationToken cancellationToken = default);

    /// <summary>Downloads and installs it. An installer is never closed, because stopping half way can leave a program broken.</summary>
    /// <param name="cancellationToken">Stops the download. Does nothing once the installer is running.</param>
    /// <param name="leave">
    /// Stops waiting for the installer, for when it's stuck. The installer itself carries on. If this one is still waiting for
    /// an earlier installer, that's the one that's let go of, and the answer is <see cref="UpdateOutcome.WayCleared"/>.
    /// </param>
    Task<UpdateResult> UpdateAsync(UpdateOffer offer, IProgress<UpdateProgress> progress, CancellationToken cancellationToken = default, CancellationToken leave = default);
}

/// <summary>Sends each program to whichever updater knows it: AM Update's own list, or winget.</summary>
public sealed class ProgramUpdater(IProgramUpdater winget, IProgramUpdater ownList) : IProgramUpdater
{
    public Task<UpdateOffer?> PrepareAsync(CheckedProgram program, CancellationToken cancellationToken = default) => For(program).PrepareAsync(program, cancellationToken);

    public Task<UpdateResult> UpdateAsync(UpdateOffer offer, IProgress<UpdateProgress> progress, CancellationToken cancellationToken = default, CancellationToken leave = default) =>
        For(offer.Program).UpdateAsync(offer, progress, cancellationToken, leave);

    private IProgramUpdater For(CheckedProgram program) => program.Entry is null ? winget : ownList;
}

/// <summary>Used in test mode. Looks everything up for real, then only pretends to install it.</summary>
public sealed class DryRunUpdater(IProgramUpdater real, IAppLog log) : IProgramUpdater
{
    public Task<UpdateOffer?> PrepareAsync(CheckedProgram program, CancellationToken cancellationToken = default) => real.PrepareAsync(program, cancellationToken);

    public async Task<UpdateResult> UpdateAsync(UpdateOffer offer, IProgress<UpdateProgress> progress, CancellationToken cancellationToken = default, CancellationToken leave = default)
    {
        log.Info($"Test mode: would have updated {offer.Program.Program.Name} to {offer.Version}.");
        progress.Report(new UpdateProgress(UpdateStage.Installing));
        await Task.Delay(TimeSpan.FromMilliseconds(500), cancellationToken).ConfigureAwait(false);
        return new UpdateResult(UpdateOutcome.Updated);
    }
}
