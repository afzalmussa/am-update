using AMUpdate.Core.Drivers;
using AMUpdate.Core.Logging;

namespace AMUpdate.Core.DriverInstalls;

/// <summary>A driver the person said yes to, by Windows Update's own name for it.</summary>
public sealed record DriverRequest(string Id, int Revision);

public enum DriverStage
{
    /// <summary>Windows is asking whether AM Update may make changes.</summary>
    Permission,
    Checking,
    RestorePoint,
    Downloading,
    Installing,
}

/// <param name="Id">The driver this is about, or null while getting ready for all of them.</param>
public sealed record DriverProgress(string? Id, DriverStage Stage);

public enum DriverOutcome
{
    Installed,
    InstalledNeedsRestart,

    /// <summary>It went in, but Windows now says the device has a problem it didn't have before.</summary>
    InstalledWithProblem,

    /// <summary>Windows Update doesn't offer it any more, or it's no longer newer than what's there.</summary>
    Gone,

    /// <summary>One of the drivers AM Update never changes.</summary>
    LeftAlone,

    /// <summary>The person didn't want System Protection switched on, so there's no way back.</summary>
    ProtectionOff,

    /// <summary>Whoever looks after this PC has turned System Restore off.</summary>
    ProtectionBlocked,

    RestorePointFailed,
    RestartFirst,
    TermsRefused,
    DownloadFailed,
    Failed,

    /// <summary>Not started, because the person stopped or an earlier one didn't work.</summary>
    NotStarted,

    /// <summary>The person said no when Windows asked for permission.</summary>
    PermissionRefused,

    /// <summary>The part that installs closed before it said how things went.</summary>
    LostTouch,
}

public sealed record DriverResult(string Id, DriverOutcome Outcome)
{
    public bool IsInstalled => Outcome is DriverOutcome.Installed or DriverOutcome.InstalledNeedsRestart or DriverOutcome.InstalledWithProblem;
}

/// <param name="Point">The restore point to go back to, or null if nothing got that far.</param>
public sealed record DriverRun(IReadOnlyList<DriverResult> Results, RestorePoint? Point = null)
{
    public static DriverRun All(IEnumerable<DriverRequest> wanted, DriverOutcome outcome) => new([.. wanted.Select(w => new DriverResult(w.Id, outcome))]);
}

public enum DriverQuestion
{
    /// <summary>Whether to switch on System Protection for the Windows drive.</summary>
    SwitchOnProtection,

    /// <summary>Whether the person agrees to a driver's own terms.</summary>
    Terms,
}

/// <summary>How the part that installs keeps the window up to date and asks the person things.</summary>
public interface IDriverTalk
{
    void Report(DriverProgress progress);

    /// <param name="detail">For terms, the terms themselves.</param>
    Task<bool> AskAsync(DriverQuestion question, string? detail = null);
}

/// <summary>Installs the drivers the person said yes to, one at a time, after making a restore point.</summary>
public interface IDriverUpdater
{
    /// <param name="stop">Stops before the next driver. One that's being installed always finishes.</param>
    Task<DriverRun> InstallAsync(IReadOnlyList<DriverRequest> wanted, IDriverTalk talk, CancellationToken stop = default);
}

/// <summary>For test mode: goes through the same steps and writes down what it would have done.</summary>
public sealed class DryRunDriverUpdater(IAppLog log) : IDriverUpdater
{
    public async Task<DriverRun> InstallAsync(IReadOnlyList<DriverRequest> wanted, IDriverTalk talk, CancellationToken stop = default)
    {
        foreach (var driver in wanted)
        {
            log.Info($"Test mode: would have made a restore point and installed driver {driver.Id}, revision {driver.Revision}.");
            talk.Report(new DriverProgress(driver.Id, DriverStage.Installing));
            await Task.Delay(TimeSpan.FromMilliseconds(500), CancellationToken.None).ConfigureAwait(false);
        }

        return DriverRun.All(wanted, DriverOutcome.Installed);
    }
}

/// <summary>The Windows Update that's part of Windows, for one driver at a time. Needs administrator permission.</summary>
public interface IDriverSource
{
    /// <summary>True when Windows has to restart before anything else can be installed.</summary>
    bool NeedsRestartFirst { get; }

    /// <returns>Null if Windows Update doesn't offer it now.</returns>
    IDriverPackage? Find(DriverRequest wanted);
}

public interface IDriverPackage
{
    OfferedDriver Offer { get; }

    /// <summary>The driver's own terms, if the person has to agree to them first.</summary>
    string? Terms { get; }

    void AcceptTerms();

    bool Download();

    InstallAnswer Install();
}

/// <param name="Detail">Windows' own code, for the log.</param>
public sealed record InstallAnswer(bool Worked, bool NeedsRestart, string Detail);
