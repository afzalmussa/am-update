using System.Diagnostics;
using AMUpdate.Core.Logging;
using AMUpdate.Core.Platform;

namespace AMUpdate.Windows.Platform;

/// <summary>Opens folders in File Explorer, files in their usual program and websites in the browser.</summary>
public sealed class WindowsShell(IAppLog log) : IShell
{
    public void OpenFolder(string path) => Start("explorer.exe", path);

    public void OpenFile(string path) => Start(path, null);

    public void OpenWebsite(string address)
    {
        if (address.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            Start(address, null);
        }
    }

    public void OpenSettings(string address)
    {
        if (address.StartsWith("ms-settings:", StringComparison.OrdinalIgnoreCase))
        {
            Start(address, null);
        }
    }

    public bool OpenEmail(string address) => address.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase) && Start(address, null);

    private bool Start(string target, string? argument)
    {
        try
        {
            var start = new ProcessStartInfo(target) { UseShellExecute = true };
            if (argument is not null)
            {
                start.ArgumentList.Add(argument);
            }

            using var _ = Process.Start(start);
            return true;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or FileNotFoundException)
        {
            log.Warning($"Couldn't open {argument ?? target}.", ex);
            return false;
        }
    }
}
