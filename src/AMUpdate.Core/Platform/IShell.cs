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

    /// <summary>Opens a new, already written email in the person's own email program. Only mailto addresses are opened.</summary>
    /// <returns>False if this PC has nothing to open an email with.</returns>
    bool OpenEmail(string address);
}
