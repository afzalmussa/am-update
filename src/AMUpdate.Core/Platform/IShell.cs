namespace AMUpdate.Core.Platform;

/// <summary>Opens things for the person. Behind an interface so screens can be tested without opening windows.</summary>
public interface IShell
{
    void OpenFolder(string path);

    void OpenFile(string path);

    /// <summary>Only https addresses are opened.</summary>
    void OpenWebsite(string address);

    /// <summary>Opens a page of Windows' Settings. Only ms-settings addresses are opened.</summary>
    void OpenSettings(string address);

    /// <summary>Opens Windows' Device Manager, where a device's old driver can be put back.</summary>
    void OpenDeviceManager();

    /// <summary>Opens Windows' System Restore. Nothing changes until the person picks a point there.</summary>
    void OpenSystemRestore();

    /// <summary>Restarts the PC straight away. Only after the person has said yes.</summary>
    void Restart();

    /// <summary>Opens a new, already written email in the person's own email program. Only mailto addresses are opened.</summary>
    /// <returns>False if this PC has nothing to open an email with.</returns>
    bool OpenEmail(string address);
}
