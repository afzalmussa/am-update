using AMUpdate.Core.Logging;

namespace AMUpdate.Core.DriverInstalls;

/// <summary>One of Windows' own restore points.</summary>
public sealed record RestorePoint(long Number, string Description, DateTimeOffset Created);

/// <summary>Windows' System Restore. Making a point and switching it on need administrator permission.</summary>
public interface IRestorePoints
{
    /// <summary>True if whoever looks after this PC has turned it off, or this kind of Windows doesn't have it.</summary>
    bool IsBlocked { get; }

    /// <summary>Whether System Protection is on for the drive Windows is on.</summary>
    bool IsOn { get; }

    IReadOnlyList<RestorePoint> Read();

    /// <summary>Asks Windows for a restore point. Windows can say yes without making one, so look afterwards.</summary>
    void Create(string description);

    void SwitchOn();
}

public enum RestorePointAnswer
{
    Ready,
    Blocked,
    Refused,
    Failed,
}

/// <summary>
/// Makes sure there's a restore point to go back to. Windows makes at most one a day unless told otherwise, and says
/// yes without making another, so the only thing that counts is a point that can be seen afterwards. Asking for one
/// while System Protection is off quietly switches it on, so the person is asked about that first.
/// </summary>
public sealed class RestorePointMaker(IRestorePoints points, IAppLog log, TimeProvider? time = null)
{
    public const string Description = "AM Update: before driver updates";

    public static readonly TimeSpan Recent = TimeSpan.FromHours(24);

    // The point takes a few seconds to appear in the list after Windows says it's done.
    private const int Looks = 30;
    private const int LooksWhenRecent = 5;
    private static readonly TimeSpan BetweenLooks = TimeSpan.FromSeconds(2);

    private readonly TimeProvider _time = time ?? TimeProvider.System;

    public async Task<(RestorePointAnswer Answer, RestorePoint? Point)> MakeAsync(IDriverTalk talk)
    {
        if (points.IsBlocked)
        {
            log.Warning("System Restore is turned off by a setting on this PC, or this Windows doesn't have it.");
            return (RestorePointAnswer.Blocked, null);
        }

        if (points.IsOn == false)
        {
            if (await talk.AskAsync(DriverQuestion.SwitchOnProtection).ConfigureAwait(false) == false)
            {
                log.Info("The person chose not to switch on System Protection.");
                return (RestorePointAnswer.Refused, null);
            }

            points.SwitchOn();
            if (points.IsOn == false)
            {
                log.Error("System Protection didn't switch on.");
                return (RestorePointAnswer.Failed, null);
            }

            log.Info("System Protection is now on for the Windows drive.");
        }

        var before = Newest();
        var hadRecent = before is not null && _time.GetUtcNow() - before.Created < Recent;
        points.Create(Description);
        for (var look = 0; look < Looks; look++)
        {
            if (Newest() is { } now && now.Number > (before?.Number ?? 0))
            {
                log.Info($"Restore point {now.Number} made: {now.Description}.");
                return (RestorePointAnswer.Ready, now);
            }

            if (hadRecent && look == LooksWhenRecent)
            {
                log.Info($"Windows already made restore point {before?.Number} ({before?.Description}) at {before?.Created:u} and won't make another so soon, so that's the one to go back to.");
                return (RestorePointAnswer.Ready, before);
            }

            await Task.Delay(BetweenLooks, _time).ConfigureAwait(false);
        }

        log.Error("Windows said it made a restore point, but there isn't a new one.");
        return (RestorePointAnswer.Failed, null);
    }

    private RestorePoint? Newest() => points.Read().MaxBy(p => p.Number);
}
