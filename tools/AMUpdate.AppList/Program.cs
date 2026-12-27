using System.Diagnostics;
using AMUpdate.AppListTool;
using AMUpdate.Core.OwnList;

// AMUpdate.AppList <rules file> <where to save the signed list>
// APP_LIST_KEY signs the list. Without it, everything is still looked up and checked, but nothing is saved.
// APP_LIST_PUBLIC_KEY is only for trying it with another key. Normally the one built into the app is used.
if (args.Length != 2)
{
    Console.Error.WriteLine("Usage: AMUpdate.AppList <rules file> <where to save the signed list>");
    return 2;
}

using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
http.DefaultRequestHeaders.UserAgent.ParseAdd("AMUpdate-list/1.0");

var previous = AppList.Empty;
try
{
    previous = SignedAppList.Read(await http.GetByteArrayAsync(OnlineAppList.Address), SignedAppList.PublicKey, DateTimeOffset.UtcNow);
}
catch (Exception ex) when (ex is HttpRequestException or InvalidDataException)
{
    Console.WriteLine($"No list from an earlier day to start from. {ex.Message}");
}

var rules = Rules.Parse(File.ReadAllText(args[0]));
var maker = new Maker(http, CompanyThatSigned, Setting("GITHUB_TOKEN"), Console.WriteLine);
var (list, failed) = await maker.MakeAsync(rules, previous);
var count = rules.Programs.Count + rules.Graphics.Count;
Console.WriteLine($"{list.Programs.Count + list.Graphics.Count} of {count} programs and graphics drivers are on the list. {failed} couldn't be looked up today.");

if (Setting("APP_LIST_KEY") is not { } key)
{
    Console.WriteLine("::notice::APP_LIST_KEY isn't set, so the list wasn't signed or saved. See docs/releasing.md.");
}
else
{
    // Reading it back proves the key matches the one built into the app before anything is published.
    var file = SignedAppList.Write(list, key);
    SignedAppList.Read(file, Setting("APP_LIST_PUBLIC_KEY") ?? SignedAppList.PublicKey, DateTimeOffset.UtcNow);
    File.WriteAllBytes(args[1], file);
}

// One website being down for a day doesn't matter. Most of them failing does.
return failed * 2 > count ? 1 : 0;

static string? Setting(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value ? value.Trim() : null;

static string? CompanyThatSigned(string path)
{
    const string Script = """
        $s = Get-AuthenticodeSignature -LiteralPath $env:FILE_TO_CHECK
        if ($s.Status -eq 'Valid') {
          foreach ($id in '2.5.4.10', '2.5.4.3') {
            foreach ($n in $s.SignerCertificate.SubjectName.EnumerateRelativeDistinguishedNames()) {
              if ($n.GetSingleElementType().Value -eq $id) { $n.GetSingleElementValue(); exit }
            }
          }
        }
        """;
    var start = new ProcessStartInfo("pwsh") { RedirectStandardOutput = true, ArgumentList = { "-NoProfile", "-Command", Script } };
    start.Environment["FILE_TO_CHECK"] = path;
    using var check = Process.Start(start)!;
    var company = check.StandardOutput.ReadToEnd().Trim();
    check.WaitForExit();
    return company.Length > 0 ? company : null;
}
