namespace AMUpdate.Core.Platform;

/// <summary>Opens things for the person. Behind an interface so screens can be tested without opening windows.</summary>
public interface IShell
{
    void OpenFolder(string path);

    void OpenFile(string path);

    /// <summary>Only https addresses are opened.</summary>
    void OpenWebsite(string address);
}
