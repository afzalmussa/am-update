using System.Diagnostics;
using AMUpdate.Core.Makers;

namespace AMUpdate.Windows.Makers;

/// <summary>Opens a .cab file with the tool that comes with Windows for it.</summary>
public sealed class WindowsCabinet : ICabinet
{
    public async Task<byte[]> OpenAsync(byte[] cabinet, CancellationToken cancellationToken = default)
    {
        var folder = Directory.CreateTempSubdirectory("AMUpdate-");
        try
        {
            var packed = Path.Combine(folder.FullName, "list.cab");
            var opened = folder.CreateSubdirectory("opened");
            await File.WriteAllBytesAsync(packed, cabinet, cancellationToken).ConfigureAwait(false);
            var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "expand.exe"))
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                ArgumentList = { "-F:*", packed, opened.FullName },
            };
            using var expand = Process.Start(start) ?? throw new InvalidOperationException("Windows didn't open the list.");
            await expand.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            var file = opened.EnumerateFiles().FirstOrDefault() ?? throw new InvalidDataException($"The list was empty. Windows' tool finished with {expand.ExitCode}.");
            return await File.ReadAllBytesAsync(file.FullName, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            try
            {
                folder.Delete(recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Windows clears this folder in time.
            }
        }
    }
}
