namespace AMUpdate.Core.Programs;

/// <summary>Tidies the website addresses programs give Windows, which can be anything at all.</summary>
public static class WebAddress
{
    /// <summary>
    /// The address as https, or null if it isn't a normal website. Older programs often give an http
    /// address, and nearly every maker's site now answers on https too.
    /// </summary>
    public static string? Clean(string? address)
    {
        var text = address?.Trim() ?? "";
        if (text.StartsWith("www.", StringComparison.OrdinalIgnoreCase))
        {
            text = "https://" + text;
        }

        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp)
            || uri.HostNameType != UriHostNameType.Dns
            || !uri.Host.Contains('.', StringComparison.Ordinal)
            || uri.UserInfo.Length > 0
            || !uri.IsDefaultPort)
        {
            return null;
        }

        return new UriBuilder(uri) { Scheme = Uri.UriSchemeHttps, Port = -1 }.Uri.AbsoluteUri;
    }

    /// <summary>The part people recognise, such as "mozilla.org".</summary>
    public static string SiteName(string address)
    {
        var host = new Uri(address).Host;
        return host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? host[4..] : host;
    }
}
