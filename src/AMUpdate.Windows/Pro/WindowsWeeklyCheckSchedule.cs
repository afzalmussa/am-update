using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;
using AMUpdate.Core.Configuration;
using AMUpdate.Core.Logging;
using AMUpdate.Core.Pro;
using Microsoft.CSharp.RuntimeBinder;

namespace AMUpdate.Windows.Pro;

/// <summary>
/// The weekly check in Windows' Task Scheduler. It uses a copy of the app in the person's own AM Update folder, so it
/// still works if the download is moved or deleted. The task has no extra permission, so neither does the copy.
/// </summary>
public sealed class WindowsWeeklyCheckSchedule(string program, string copy, string name, IAppLog log, TimeProvider? time = null) : IWeeklyCheckSchedule
{
    // Windows' numbers for "create it or replace it" and "only while the person is signed in".
    private const int CreateOrUpdate = 6;
    private const int WhileSignedIn = 3;

    private readonly TimeProvider _time = time ?? TimeProvider.System;

    /// <summary>Tasks are shared by everyone who uses the PC, so each person's has their name on it.</summary>
    public static string TaskName => $"AM Update weekly check for {Environment.UserName}";

    public WeeklyCheckStatus Read()
    {
        try
        {
            var task = Folder().GetTask(name);
            return new WeeklyCheckStatus((bool)task.Enabled, Date(task.NextRunTime), Date(task.LastRunTime));
        }
        catch (FileNotFoundException)
        {
            return new WeeklyCheckStatus(false);
        }
        catch (Exception ex) when (IsProblem(ex))
        {
            log.Warning("Windows' Task Scheduler didn't answer.", ex);
            return new WeeklyCheckStatus(false);
        }
    }

    public bool TurnOn()
    {
        try
        {
            CopyApp();
            using var account = WindowsIdentity.GetCurrent();
            var task = WeeklyCheck.BuildTask(copy, account.User?.Value ?? account.Name, _time.GetLocalNow());
            Folder().RegisterTask(name, task, CreateOrUpdate, null, null, WhileSignedIn, null);
            var status = Read();
            log.Info($"Weekly check on: {status.IsOn}, next {status.NextRun:u}.");
            return status.IsOn;
        }
        catch (Exception ex) when (IsProblem(ex))
        {
            log.Error("The weekly check couldn't be switched on.", ex);
            return false;
        }
    }

    public bool TurnOff()
    {
        try
        {
            Folder().DeleteTask(name, 0);
        }
        catch (FileNotFoundException)
        {
            // Already gone.
        }
        catch (Exception ex) when (IsProblem(ex))
        {
            log.Error("The weekly check couldn't be switched off.", ex);
            return false;
        }

        try
        {
            if (IsTheCopy == false)
            {
                File.Delete(copy);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log.Warning($"{copy} couldn't be removed. It may be open.", ex);
        }

        log.Info("Weekly check off.");
        return true;
    }

    public void KeepUpToDate()
    {
        try
        {
            if (IsTheCopy || File.Exists(copy) == false || Read().IsOn == false)
            {
                return;
            }

            var version = FileVersionInfo.GetVersionInfo(copy).ProductVersion;
            if (WeeklyCheck.IsOlder(version, AppInfo.Version))
            {
                log.Info($"The weekly check used version {version}. It will use {AppInfo.Version} from now on.");
                CopyApp();
            }
        }
        catch (Exception ex) when (IsProblem(ex))
        {
            log.Warning("The weekly check's copy of AM Update couldn't be brought up to date.", ex);
        }
    }

    private bool IsTheCopy => string.Equals(program, copy, StringComparison.OrdinalIgnoreCase);

    private void CopyApp()
    {
        if (IsTheCopy == false)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.Copy(program, copy, overwrite: true);
        }
    }

    private static dynamic Folder()
    {
        var type = Type.GetTypeFromProgID("Schedule.Service") ?? throw new InvalidOperationException("Task Scheduler isn't on this PC.");
        dynamic service = Activator.CreateInstance(type) ?? throw new InvalidOperationException("Task Scheduler didn't start.");
        service.Connect();
        return service.GetFolder(@"\");
    }

    // Windows gives a day in 1899 for "never".
    private static DateTimeOffset? Date(DateTime value) => value.Year < 2000 ? null : new DateTimeOffset(DateTime.SpecifyKind(value, DateTimeKind.Local));

    private static bool IsProblem(Exception ex) =>
        ex is COMException or RuntimeBinderException or InvalidOperationException or UnauthorizedAccessException or IOException or InvalidCastException or ArgumentException;
}
