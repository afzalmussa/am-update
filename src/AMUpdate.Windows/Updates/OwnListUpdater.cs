using System.ComponentModel;
using System.Diagnostics;
using AMUpdate.Core.Logging;
using AMUpdate.Core.OwnList;
using AMUpdate.Core.Programs;
using AMUpdate.Core.Updates;
using AMUpdate.Windows.Downloads;

namespace AMUpdate.Windows.Updates;

/// <summary>
/// Updates a program from AM Update's own list. The installer comes from the maker's website. It's only opened if it's
/// exactly the file on the signed list, Windows accepts its signature, and the company that signed it is the one on the
/// list and the one that signed the copy already on this PC.
/// </summary>
public sealed class OwnListUpdater(HttpClient http, IAppLog log) : IProgramUpdater
{
    private const int DiskFull = unchecked((int)0x80070070);

    private const int PermissionRefused = 1223;

    public Task<UpdateOffer?> PrepareAsync(CheckedProgram program, CancellationToken cancellationToken = default) =>
        Task.FromResult(program.Entry is { } entry ? new UpdateOffer(program, entry.Version, entry.Terms) : null);

    public async Task<UpdateResult> UpdateAsync(UpdateOffer offer, IProgress<UpdateProgress> progress, CancellationToken cancellationToken = default, CancellationToken leave = default)
    {
        var program = offer.Program.Program;
        var entry = offer.Program.Entry ?? throw new ArgumentException("This program isn't on the list.", nameof(offer));
        log.Info($"Updating {program.Name} from {program.Version ?? "an unknown version"} to {entry.Version} with {entry.Address}.");
        try
        {
            var name = entry.Id + (entry.IsMsi ? ".msi" : ".exe");
            using var download = await CheckedDownload.GetAsync(http, entry.Address, name, entry.Size, entry.Sha256, progress, cancellationToken).ConfigureAwait(false);
            if (download is null)
            {
                log.Warning("The download isn't the file on the list, so it wasn't opened.");
                return new UpdateResult(UpdateOutcome.WrongFile);
            }

            if (CheckCompany(download.FilePath, entry, program) is { } problem)
            {
                return new UpdateResult(problem);
            }

            cancellationToken.ThrowIfCancellationRequested();
            progress.Report(new UpdateProgress(UpdateStage.Installing));
            log.Info($"{program.Name}: the installer is starting.");
            int code;
            try
            {
                code = await Task.Run(() => RunAsync(download.FilePath, entry), CancellationToken.None).WaitAsync(leave).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (leave.IsCancellationRequested)
            {
                download.Leave();
                log.Info($"{program.Name}: the person stopped waiting for the installer.");
                return new UpdateResult(UpdateOutcome.LeftRunning);
            }

            log.Info($"The installer for {program.Name} finished with {code}.");
            return new UpdateResult(InstallCodes.FromInstaller(unchecked((uint)code)), code);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            log.Info($"{program.Name}: stopped by the person before it was installed.");
            return new UpdateResult(UpdateOutcome.Cancelled);
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == PermissionRefused)
        {
            log.Info($"{program.Name}: permission wasn't given.");
            return new UpdateResult(UpdateOutcome.Cancelled, PermissionRefused);
        }
        catch (IOException ex) when (ex.HResult == DiskFull)
        {
            log.Error($"There isn't enough space to download {program.Name}.", ex);
            return new UpdateResult(UpdateOutcome.NotEnoughSpace, ex.HResult);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException)
        {
            log.Error($"{program.Name} couldn't be downloaded.", ex);
            return new UpdateResult(UpdateOutcome.NoInternet, ex.HResult);
        }
        catch (Exception ex) when (ex is Win32Exception or UnauthorizedAccessException or InvalidOperationException)
        {
            log.Error($"The installer for {program.Name} couldn't be opened.", ex);
            return new UpdateResult(UpdateOutcome.Failed, ex.HResult);
        }
    }

    private UpdateOutcome? CheckCompany(string path, AppListEntry entry, InstalledProgram program)
    {
        var company = FileSignature.Company(path);
        if (company != entry.Company)
        {
            log.Warning($"The download is signed by {company ?? "nobody Windows trusts"} and should be signed by {entry.Company}, so it wasn't opened.");
            return UpdateOutcome.WrongFile;
        }

        var current = program.MainFile is null ? null : FileSignature.Company(program.MainFile);
        log.Info($"Signed by {company}. The copy on this PC ({program.MainFile ?? "file not known"}) is signed by {current ?? "nobody"}.");
        return current is null || current == company ? null : UpdateOutcome.OtherCompany;
    }

    /// <summary>Windows asks for permission itself when the installer needs it.</summary>
    private static async Task<int> RunAsync(string path, AppListEntry entry)
    {
        var start = entry.IsMsi
            ? new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "msiexec.exe"), $"/i \"{path}\" /qn /norestart {entry.Arguments}") { Verb = "runas" }
            : new ProcessStartInfo(path, entry.Arguments);
        start.UseShellExecute = true;
        using var installer = Process.Start(start) ?? throw new InvalidOperationException("Windows didn't start the installer.");
        await installer.WaitForExitAsync().ConfigureAwait(false);
        return installer.ExitCode;
    }
}
