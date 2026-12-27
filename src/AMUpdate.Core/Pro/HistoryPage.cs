using System.Xml.Linq;
using AMUpdate.Core.Configuration;

namespace AMUpdate.Core.Pro;

/// <summary>The history as a page to print or save. It opens in the browser, which every PC has and which can save it as a PDF.</summary>
public static class HistoryPage
{
    public const string Title = "Updates installed on this PC";

    private const string Style =
        "body{font-family:'Segoe UI',sans-serif;color:#1A1A2E;margin:32px}h1{font-size:22px;margin:0 0 4px}p{margin:0 0 20px}" +
        "table{border-collapse:collapse;min-width:75%;font-size:13px}th,td{text-align:left;vertical-align:top;padding:7px 10px 7px 0;border-bottom:1px solid #C5C7DC}" +
        "tr{page-break-inside:avoid}thead{display:table-header-group}footer{margin-top:20px;font-size:12px}";

    /// <param name="pc">The PC's name, so a printed page can be told apart from another PC's.</param>
    public static string Build(IReadOnlyList<HistoryEntry> entries, string pc, DateTimeOffset now) =>
        new XDocument(
            new XDocumentType("html", null, null, null),
            new XElement("html", new XAttribute("lang", "en-GB"),
                new XElement("head",
                    new XElement("meta", new XAttribute("charset", "utf-8")),
                    new XElement("title", Title),
                    new XElement("style", Style)),
                new XElement("body", new XAttribute("onload", "print()"),
                    new XElement("h1", Title),
                    new XElement("p", $"{pc}, printed {ProText.When(now)}"),
                    entries.Count == 0
                        ? new XElement("p", ProText.HistoryEmpty)
                        : new XElement("table",
                            new XElement("thead", Row("th", "When", "What", "Version", "How it went")),
                            new XElement("tbody", entries.Select(e => Row("td", ProText.When(e.When), e.Name, ProText.Versions(e), e.Result)))),
                    new XElement("footer", $"{AppInfo.ProductName} {AppInfo.Version}, by AM Software, amsoftware.uk"))))
            .ToString(SaveOptions.DisableFormatting);

    private static XElement Row(string cell, params string[] texts) => new("tr", texts.Select(t => new XElement(cell, t)));
}
