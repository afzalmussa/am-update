using AMUpdate.Core.Logging;

namespace AMUpdate.Core.OwnList;

/// <summary>Downloads the list. Nothing about this PC is sent, and the matching happens here.</summary>
public sealed class OnlineAppList(HttpClient http, IAppLog log, string publicKey = SignedAppList.PublicKey) : IAppListSource
{
    public const string Address = "https://raw.githubusercontent.com/afzalmussa/am-update/app-list/app-list.json";

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    public async Task<AppList> ReadAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            limit.CancelAfter(Patience);
            var file = await http.GetByteArrayAsync(Address, limit.Token).ConfigureAwait(false);
            var list = SignedAppList.Read(file, publicKey, DateTimeOffset.UtcNow);
            log.Info($"AM Update's own list has {list.Programs.Count} programs and was made on {list.Made:yyyy-MM-dd}.");
            return list;
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidDataException || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            log.Warning($"AM Update's own list couldn't be used, so only winget was asked. {ex.Message}");
            return AppList.Empty;
        }
    }
}
