namespace AMUpdate.Core.Configuration;

/// <summary>
/// Where the app keeps its own files: %LocalAppData%\AMSoftware\Update on Windows. It's the signed-in
/// person's own folder, because the app doesn't run as administrator.
/// </summary>
public static class AppPaths
{
    public static string DataRoot { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AMSoftware", "Update");

    public static string Logs => Path.Combine(DataRoot, "logs");

    /// <summary>The Pro licence for this PC, encrypted so a copy is no use on another PC.</summary>
    public static string Licence => Path.Combine(DataRoot, "licence.dat");
}
