using AMUpdate.Core.Logging;

namespace AMUpdate.Windows.Programs;

/// <summary>
/// Microsoft's description of winget's interface. Windows needs it to pass winget's answers to this app, and
/// only looks for it in the folder the app is in. The app is a single file, so this puts the description beside
/// it for as long as a check takes, hidden, and then removes it.
/// </summary>
internal sealed class WingetDescription : IDisposable
{
    internal const string FileName = "Microsoft.Management.Deployment.winmd";

    private readonly string _path;
    private readonly bool _addedHere;

    private WingetDescription(string path, bool addedHere)
    {
        _path = path;
        _addedHere = addedHere;
    }

    public static WingetDescription Place(string folder, IAppLog log)
    {
        var path = Path.Combine(folder, FileName);
        // One that isn't hidden was put there by someone else, so it's used but never changed or removed.
        // A hidden one was left behind when an earlier check was cut short.
        if (File.Exists(path) && !File.GetAttributes(path).HasFlag(FileAttributes.Hidden))
        {
            return new WingetDescription(path, addedHere: false);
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

        return new WingetDescription(path, addedHere: true);
    }

    public void Dispose()
    {
        if (!_addedHere)
        {
            return;
        }

        try
        {
            File.Delete(_path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Still in use, or the folder can't be written to. The next check removes it.
        }
    }
}
