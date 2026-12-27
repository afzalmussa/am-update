using System.Management;
using AMUpdate.Core.DriverInstalls;
using Microsoft.Win32;

namespace AMUpdate.Windows.Drivers;

/// <summary>System Restore, through the interface Windows has for it. Needs administrator permission.</summary>
public sealed class WindowsRestorePoints : IRestorePoints
{
    private const string Settings = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore";
    private const string Policy = @"SOFTWARE\Policies\Microsoft\Windows NT\SystemRestore";
    private const string Drives = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\SPP\Clients";

    // System Restore's own entry in Windows' list of what uses its snapshots. It names each drive that's switched on.
    private const string SystemRestoreClient = "{09F7EDC5-294E-4180-AF6A-FB0E6A0E9513}";

    // Windows' names for "a driver is about to be installed" and "something is about to change".
    private const uint DriverInstall = 10;
    private const uint BeginChange = 100;

    private static string WindowsDrive => Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\";

    public bool IsBlocked => Number(Policy, "DisableSR") == 1 || Exists() == false;

    public bool IsOn
    {
        get
        {
            if (Number(Settings, "RPSessionInterval") != 1)
            {
                return false;
            }

            using var key = Registry.LocalMachine.OpenSubKey(Drives);
            return key?.GetValue(SystemRestoreClient) is string[] on
                && on.Any(d => d.Contains($"({WindowsDrive[0]}%3A)", StringComparison.OrdinalIgnoreCase));
        }
    }

    public IReadOnlyList<RestorePoint> Read()
    {
        using var points = Class();
        return points.GetInstances().Cast<ManagementObject>()
            .Select(p => new RestorePoint(
                Convert.ToInt64(p["SequenceNumber"], System.Globalization.CultureInfo.InvariantCulture),
                (string?)p["Description"] ?? "",
                new DateTimeOffset(ManagementDateTimeConverter.ToDateTime((string)p["CreationTime"]))))
            .ToList();
    }

    public void Create(string description) => Call("CreateRestorePoint", description, DriverInstall, BeginChange);

    public void SwitchOn() => Call("Enable", WindowsDrive, true);

    private static void Call(string method, params object[] arguments)
    {
        using var restore = Class();
        var answer = Convert.ToUInt32(restore.InvokeMethod(method, arguments), System.Globalization.CultureInfo.InvariantCulture);
        if (answer != 0)
        {
            throw new InvalidOperationException($"System Restore answered {answer} to {method}.");
        }
    }

    // Windows Server doesn't have System Restore at all.
    private static bool Exists()
    {
        try
        {
            using var restore = Class();
            restore.Get();
            return true;
        }
        catch (ManagementException)
        {
            return false;
        }
    }

    private static ManagementClass Class() => new(@"\\.\root\default", "SystemRestore", null);

    private static int? Number(string path, string name)
    {
        using var key = Registry.LocalMachine.OpenSubKey(path);
        return key?.GetValue(name) as int?;
    }
}
