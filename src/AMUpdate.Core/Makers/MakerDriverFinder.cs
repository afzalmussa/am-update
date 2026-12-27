using System.Xml;
using AMUpdate.Core.Logging;

namespace AMUpdate.Core.Makers;

/// <summary>Asks the maker of this PC, and carries on without an answer if that doesn't work.</summary>
public sealed class MakerDriverFinder(PcModel pc, IReadOnlyList<IMakerList> lists, IAppLog log) : IMakerDrivers
{
    public PcModel Pc => pc;

    public async Task<MakerCheck> FindAsync(CancellationToken cancellationToken = default)
    {
        if (lists.FirstOrDefault(l => l.Covers(pc)) is not { } list)
        {
            log.Info("The maker of this PC doesn't have a list of drivers AM Update can read.");
            return MakerCheck.None;
        }

        try
        {
            var check = await list.ReadAsync(pc, cancellationToken).ConfigureAwait(false);
            log.Info($"The maker's list for {pc.Name}: {check.Answer}, {check.Drivers.Count} drivers.");
            return check;
        }
        catch (Exception ex) when (ex is HttpRequestException or XmlException or IOException or InvalidDataException or InvalidOperationException
                                   || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            log.Error($"The maker's list for {pc.Name} couldn't be read.", ex);
            return new MakerCheck(MakerAnswer.Failed, []);
        }
    }
}
