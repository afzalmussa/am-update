namespace AMUpdate.Core.Configuration;

/// <summary>
/// Where the app keeps its own files: %LocalAppData%\AMSoftware\Update on Windows. It's the signed-in
/// person's own folder, because the app doesn't run as administrator.
/// </summary>
public static class AppPaths
{
    public static string DataRoot { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AMSoftware", "Update");

    /// <summary>What AM Update has installed on this PC.</summary>
    public static string History => Path.Combine(DataRoot, "history.json");

    /// <summary>What the person asked not to be offered.</summary>
    public static string Skipped => Path.Combine(DataRoot, "skipped.json");

    /// <summary>What the weekly check has already told the person about.</summary>
    public static string WeeklySeen => Path.Combine(DataRoot, "weekly.json");

    /// <summary>The history as a page to print.</summary>
    public static string HistoryPage => Path.Combine(DataRoot, "history.html");

    /// <summary>The copy of the app the weekly check uses, so it still works if the download is deleted.</summary>
    public static string WeeklyCopy => Path.Combine(DataRoot, "app", "AMUpdate.exe");

    public static string Logs => Path.Combine(DataRoot, "logs");

    /// <summary>The Pro licence for this PC, encrypted so a copy is no use on another PC.</summary>
    public static string Licence => Path.Combine(DataRoot, "licence.dat");
}
