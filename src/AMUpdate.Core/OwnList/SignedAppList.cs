using System.Security.Cryptography;
using System.Text.Json;
using AMUpdate.Core.Programs;

namespace AMUpdate.Core.OwnList;

/// <summary>
/// The list as it's published: the list itself and AM Software's signature over it, in one file. The app only knows
/// the public half of the key, so nobody else can make a list it will accept, even if they could change the file.
/// </summary>
public static class SignedAppList
{
    /// <summary>The private half is a secret of the repository's daily job. See docs/releasing.md.</summary>
    public const string PublicKey = "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEL4IUZwqn87kWMAY0HrKqKRzOOHIUEIrugoI4mBYDEwqHH4nVWQ+xdDp3JqiYWub3FYtve6KCaLGkhBLAWCi65Q==";

    /// <summary>Past this, the daily job has stopped, and an old list could call an old program up to date.</summary>
    public static readonly TimeSpan OldestAllowed = TimeSpan.FromDays(30);

    private sealed record Envelope(byte[] List, byte[] Signature);

    public static byte[] Write(AppList list, string privateKey)
    {
        using var key = ECDsa.Create();
        key.ImportPkcs8PrivateKey(Convert.FromBase64String(privateKey), out _);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(list, AppList.Json);
        return JsonSerializer.SerializeToUtf8Bytes(new Envelope(bytes, key.SignData(bytes, HashAlgorithmName.SHA256)), AppList.Json);
    }

    /// <summary>The list, if the signature is right, it isn't too old and every line makes sense.</summary>
    /// <exception cref="InvalidDataException">If it can't be used. The message says why.</exception>
    public static AppList Read(ReadOnlySpan<byte> file, string publicKey, DateTimeOffset now)
    {
        try
        {
            var envelope = JsonSerializer.Deserialize<Envelope>(file, AppList.Json);
            using var key = ECDsa.Create();
            key.ImportSubjectPublicKeyInfo(Convert.FromBase64String(publicKey), out _);
            if (envelope is not { List: { } bytes, Signature: { } signature } || !key.VerifyData(bytes, signature, HashAlgorithmName.SHA256))
            {
                throw new InvalidDataException("The list isn't signed by AM Software.");
            }

            var list = JsonSerializer.Deserialize<AppList>(bytes, AppList.Json);
            if (list?.Programs is null || now - list.Made > OldestAllowed)
            {
                throw new InvalidDataException($"The list is too old to use. It was made on {list?.Made:yyyy-MM-dd}.");
            }

            return list with
            {
                Programs = list.Programs.Where(IsUsable).ToList(),
                Graphics = (list.Graphics ?? []).Where(g => VersionOrder.Compare(g.Version, g.Version) == 0).ToList(),
            };
        }
        catch (Exception ex) when (ex is JsonException or CryptographicException or FormatException)
        {
            throw new InvalidDataException("The list couldn't be read.", ex);
        }
    }

    private static bool IsUsable(AppListEntry entry) =>
        Uri.TryCreate(entry.Address, UriKind.Absolute, out var address) && address.Scheme == Uri.UriSchemeHttps
        && entry.Sha256.Length == 64 && entry.Size > 0 && entry.Company.Length > 0
        && VersionOrder.Compare(entry.Version, entry.Version) == 0;
}
