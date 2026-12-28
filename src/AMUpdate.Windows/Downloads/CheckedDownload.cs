using System.Security.Cryptography;
using AMUpdate.Core.Updates;

namespace AMUpdate.Windows.Downloads;

/// <summary>
/// A downloaded installer that's known to be exactly the expected file. It stays open until it's disposed, so nothing
/// can swap it between the check and the moment it runs, and then it's deleted.
/// </summary>
internal sealed class CheckedDownload : IDisposable
{
    private readonly string _folder;
    private FileStream? _file;
    private bool _isLeft;

    private CheckedDownload(string folder, string name)
    {
        _folder = folder;
        FilePath = Path.Combine(folder, name);
    }

    public string FilePath { get; }

    /// <returns>Null if the file that arrived isn't the expected one.</returns>
    public static async Task<CheckedDownload?> GetAsync(HttpClient http, string address, string name, long size, string sha256, IProgress<UpdateProgress> progress, CancellationToken cancellationToken)
    {
        // The person's own temporary folder, which other accounts on the PC can't write to.
        var folder = Path.Combine(Path.GetTempPath(), $"AMUpdate-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        var download = new CheckedDownload(folder, name);
        try
        {
            if (await download.FetchAsync(http, address, size, progress, cancellationToken).ConfigureAwait(false)
                && await download.HoldAsync(sha256, cancellationToken).ConfigureAwait(false))
            {
                return download;
            }
        }
        catch
        {
            download.Dispose();
            throw;
        }

        download.Dispose();
        return null;
    }

    private async Task<bool> FetchAsync(HttpClient http, string address, long size, IProgress<UpdateProgress> progress, CancellationToken cancellationToken)
    {
        progress.Report(new UpdateProgress(UpdateStage.Downloading, 0));
        using var response = await http.GetAsync(address, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        await using var source = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        await using var target = new FileStream(FilePath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        var buffer = new byte[1 << 17];
        long total = 0;
        var shown = 0;
        int read;
        while ((read = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
        {
            total += read;
            if (total > size)
            {
                return false;
            }

            await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
            var percent = (int)(total * 100 / size);
            if (percent != shown)
            {
                progress.Report(new UpdateProgress(UpdateStage.Downloading, shown = percent));
            }
        }

        return total == size;
    }

    private async Task<bool> HoldAsync(string sha256, CancellationToken cancellationToken)
    {
        _file = new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        var hash = await SHA256.HashDataAsync(_file, cancellationToken).ConfigureAwait(false);
        return Convert.ToHexString(hash).Equals(sha256, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Keeps the file when this is disposed, because an installer may still be reading it.</summary>
    public void Leave() => _isLeft = true;

    public void Dispose()
    {
        _file?.Dispose();
        if (_isLeft)
        {
            return;
        }

        try
        {
            Directory.Delete(_folder, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // An installer can hold its own file for a moment after it finishes. Windows clears this folder in time.
        }
    }
}
