using System.Globalization;
using System.Xml.Linq;
using AMUpdate.Core.Configuration;
using AMUpdate.Core.Drivers;
using AMUpdate.Core.Logging;
using AMUpdate.Core.Programs;

namespace AMUpdate.Core.Pro;

/// <param name="NextRun">Null when it's off, or if Windows doesn't say.</param>
public sealed record WeeklyCheckStatus(bool IsOn, DateTimeOffset? NextRun = null, DateTimeOffset? LastRun = null);

/// <summary>Creates and removes the weekly check in Windows' own Task Scheduler.</summary>
public interface IWeeklyCheckSchedule
{
    WeeklyCheckStatus Read();

    /// <returns>False if Windows wouldn't have it.</returns>
    bool TurnOn();

    bool TurnOff();

    /// <summary>If the weekly check is on, makes sure the copy it uses isn't older than this one.</summary>
    void KeepUpToDate();
}

/// <summary>
/// Once a week Windows starts the app without a window. It checks everything, and only if something has a newer version
/// that it hasn't mentioned before does it show a small message. It never installs anything.
/// </summary>
public static class WeeklyCheck
{
    /// <summary>
    /// The scheduled task: noon on the day of the week it was turned on, as this person with no extra permission, only
    /// while they're signed in, so no password is stored. If the PC was off, it runs at the next chance.
    /// </summary>
    public static string BuildTask(string program, string account, DateTimeOffset turnedOn)
    {
        XNamespace ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";
        var start = turnedOn.Date.AddDays(7).AddHours(12);
        return new XElement(ns + "Task",
            new XAttribute("version", "1.2"),
            new XElement(ns + "RegistrationInfo",
                new XElement(ns + "Author", "AM Software"),
                new XElement(ns + "Description", ProText.WeeklyTaskDescription)),
            new XElement(ns + "Triggers",
                new XElement(ns + "CalendarTrigger",
                    new XElement(ns + "StartBoundary", start.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture)),
                    new XElement(ns + "Enabled", "true"),
                    new XElement(ns + "ScheduleByWeek",
                        new XElement(ns + "DaysOfWeek", new XElement(ns + start.DayOfWeek.ToString())),
                        new XElement(ns + "WeeksInterval", "1")))),
            new XElement(ns + "Principals",
                new XElement(ns + "Principal",
                    new XAttribute("id", "Author"),
                    new XElement(ns + "UserId", account),
                    new XElement(ns + "LogonType", "InteractiveToken"),
                    new XElement(ns + "RunLevel", "LeastPrivilege"))),
            new XElement(ns + "Settings",
                new XElement(ns + "MultipleInstancesPolicy", "IgnoreNew"),
                new XElement(ns + "DisallowStartIfOnBatteries", "false"),
                new XElement(ns + "StopIfGoingOnBatteries", "false"),
                new XElement(ns + "AllowHardTerminate", "true"),
                new XElement(ns + "StartWhenAvailable", "true"),
                new XElement(ns + "RunOnlyIfNetworkAvailable", "true"),
                new XElement(ns + "Enabled", "true"),
                new XElement(ns + "ExecutionTimeLimit", "PT12H"),
                new XElement(ns + "Priority", "7")),
            new XElement(ns + "Actions",
                new XAttribute("Context", "Author"),
                new XElement(ns + "Exec",
                    new XElement(ns + "Command", program),
                    new XElement(ns + "Arguments", AppOptions.WeeklyCheckFlag)))).ToString();
    }

    /// <summary>True if the copy the weekly check uses is older than this version.</summary>
    public static bool IsOlder(string? copy, string current) =>
        Version.TryParse(Numbers(current), out var now) && (Version.TryParse(Numbers(copy), out var then) == false || then < now);

    private static string? Numbers(string? version) => version?.Split('-', '+', ' ')[0];
}

/// <summary>What the weekly check found that it hasn't mentioned before.</summary>
public sealed record WeeklyNews(int Programs, int Drivers, IReadOnlyList<string> New);

public sealed class WeeklyCheckRun(IProgramChecker programs, IDriverChecker drivers, SkipList skips, History history, string seenPath, IAppLog log, TimeProvider? time = null)
{
    private readonly JsonFile<List<string>> _seen = new(seenPath, log);
    private readonly TimeProvider _time = time ?? TimeProvider.System;

    /// <returns>Null when there's nothing worth interrupting anyone for.</returns>
    public async Task<WeeklyNews?> RunAsync(bool isPro)
    {
        if (isPro == false)
        {
            log.Warning("Pro isn't on for this PC, so the weekly check didn't run. Open AM Update to check the licence.");
            return null;
        }

        log.Info("Weekly check started.");
        var checkingDrivers = drivers.CheckAsync();
        var programUpdates = skips.Apply(await programs.CheckAsync().ConfigureAwait(false)).Programs.Where(p => p.Status == ProgramStatus.UpdateAvailable).ToList();
        var driverUpdates = skips.Apply(await checkingDrivers.ConfigureAwait(false)).Drivers.Where(d => d.Status == DriverStatus.UpdateAvailable).ToList();
        var now = programUpdates.Select(p => (Key: $"{SkipList.KeyOf(p)} {p.LatestVersion}", p.Program.Name))
            .Concat(driverUpdates.Select(d => (Key: $"{SkipList.KeyOf(d)} {SkipList.VersionOf(d)}", d.Device.Name)))
            .ToList();
        var before = _seen.Read();
        var fresh = now.Where(n => before.Contains(n.Key) == false).Select(n => n.Name).Distinct().ToList();
        _seen.Write(now.Select(n => n.Key).ToList());

        var news = new WeeklyNews(programUpdates.Count, driverUpdates.Count, fresh);
        history.Add(new HistoryEntry(_time.GetLocalNow(), HistoryKind.WeeklyCheck, ProText.WeeklyHeading, ProText.Found(news)));
        log.Info($"Weekly check finished: {programUpdates.Count} programs and {driverUpdates.Count} drivers have something newer. Not mentioned before: {(fresh.Count == 0 ? "none" : string.Join(", ", fresh))}.");
        return fresh.Count == 0 ? null : news;
    }
}
