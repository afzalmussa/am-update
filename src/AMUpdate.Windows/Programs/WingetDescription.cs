using AMUpdate.Core.Logging;

namespace AMUpdate.Windows.Programs;

/// <summary>
/// Microsoft's description of winget's interface. Windows needs it to pass winget's answers to this app, and
/// only looks for it in the folder the app is in. The app is a single file, so this puts the description beside
/// it for as long as a check takes, hidden, and then moves it to the temporary folder.
/// </summary>
internal sealed class WingetDescription : IDisposable
{
    internal const string FileName = "Microsoft.Management.Deployment.winmd";

    private const string MovedName = "AMUpdate-winget-";

    private readonly string _path;
    private readonly bool _addedHere;
    private readonly IAppLog _log;

    private WingetDescription(string path, bool addedHere, IAppLog log)
    {
        _log = log;
        _path = path;
        _addedHere = addedHere;
    }

    public static WingetDescription Place(string folder, IAppLog log)
    {
        ClearOldCopies();
        var path = Path.Combine(folder, FileName);
        // One that isn't hidden was put there by someone else, so it's used but never changed or removed.
        // A hidden one was left behind when an earlier check was cut short.
        if (File.Exists(path) && !File.GetAttributes(path).HasFlag(FileAttributes.Hidden))
        {
            return new WingetDescription(path, addedHere: false, log);
        }

        try
        {
            if (!File.Exists(path))
            {
                using var contents = typeof(WingetDescription).Assembly.GetManifestResourceStream(FileName)
                    ?? throw new InvalidOperationException($"{FileName} is missing from the app.");
                using var file = File.Create(path);
                contents.CopyTo(file);
            }

            File.SetAttributes(path, FileAttributes.Hidden);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log.Warning("Couldn't save the file winget needs in the folder AM Update is in.", ex);
        }

        return new WingetDescription(path, addedHere: true, log);
    }

    /// <summary>Removes the copies earlier checks moved to the temporary folder, once nothing is using them.</summary>
    private static void ClearOldCopies()
    {
        try
        {
            foreach (var old in Directory.EnumerateFiles(Path.GetTempPath(), $"{MovedName}*.winmd"))
            {
                File.Delete(old);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Still in use by this run. The next one removes it.
        }
    }

    public void Dispose()
    {
        if (!_addedHere)
        {
            return;
        }

        // Windows keeps the file open until the app closes, so it can't be deleted yet. It can be moved out of the
        // way though, if the temporary folder is on the same drive. Otherwise it stays hidden, ready for next time.
        try
        {
            File.Move(_path, Path.Combine(Path.GetTempPath(), $"{MovedName}{Guid.NewGuid():N}.winmd"));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.Info($"The file winget needs is still in AM Update's folder: {ex.Message}");
        }
    }
}
