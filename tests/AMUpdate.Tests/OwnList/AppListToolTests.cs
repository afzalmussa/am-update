using System.Security.Cryptography;
using System.Text;
using AMUpdate.AppListTool;
using AMUpdate.Core.OwnList;
using AMUpdate.Tests.Support;

namespace AMUpdate.Tests.OwnList;

/// <summary>The daily job that makes the list, with pretend websites.</summary>
public class AppListToolTests
{
    private static readonly byte[] Installer = "an installer"u8.ToArray();

    private static readonly Rule App = new()
    {
        Id = "app",
        Name = "App",
        Publisher = "Maker",
        VersionPage = "https://maker.example.com/versions",
        VersionPattern = "app-([\\d.]+)\\.exe",
        Installer = "https://maker.example.com/app-{version}.exe",
        Company = "Maker Ltd",
    };

    private readonly List<string> _said = [];

    private static byte[]? Pages(string address) => address switch
    {
        "https://maker.example.com/versions" => Encoding.UTF8.GetBytes("app-2.9.exe app-2.10.exe app-2.1.exe"),
        "https://api.github.com/repos/maker/app/releases/latest" => Encoding.UTF8.GetBytes("""{"tag_name":"App-v3.4.1","assets":[{"name":"app-3.4.1-arm.exe","browser_download_url":"https://maker.example.com/arm.exe"},{"name":"app-3.4.1-x64.exe","browser_download_url":"https://maker.example.com/app-3.4.1.exe"}]}"""),
        "https://maker.example.com/app-2.10.exe" or "https://maker.example.com/app-3.4.1.exe" => Installer,
        _ => null,
    };

    private Task<(AppList List, int Failed)> MakeAsync(Site site, Rule rule, AppList? previous = null, string? company = "Maker Ltd") =>
        new Maker(new HttpClient(site), _ => company, null, _said.Add).MakeAsync(new RuleFile([rule], []), previous ?? AppList.Empty);

    [Fact]
    public async Task Finds_the_newest_version_and_fingerprints_the_installer()
    {
        var (list, failed) = await MakeAsync(new Site(Pages), App);

        var line = Assert.Single(list.Programs);
        Assert.Equal("2.10", line.Version);
        Assert.Equal("https://maker.example.com/app-2.10.exe", line.Address);
        Assert.Equal(Convert.ToHexString(SHA256.HashData(Installer)), line.Sha256);
        Assert.Equal(Installer.Length, line.Size);
        Assert.Equal(0, failed);
    }

    [Fact]
    public async Task Reads_the_version_and_the_file_from_a_GitHub_release()
    {
        var line = Assert.Single((await MakeAsync(new Site(Pages), App with { GitHub = "maker/app", VersionPattern = null, Installer = "app-*-x64.exe" })).List.Programs);

        Assert.Equal("3.4.1", line.Version);
        Assert.Equal("https://maker.example.com/app-3.4.1.exe", line.Address);
    }

    [Fact]
    public async Task Does_not_guess_when_two_files_fit() =>
        Assert.Empty((await MakeAsync(new Site(Pages), App with { GitHub = "maker/app", VersionPattern = null, Installer = "app-*.exe" })).List.Programs);

    [Fact]
    public async Task Does_not_download_again_when_nothing_changed()
    {
        var first = (await MakeAsync(new Site(Pages), App)).List;
        var site = new Site(Pages);
        var second = (await MakeAsync(site, App, first)).List;

        Assert.Equal(first.Programs, second.Programs);
        Assert.Equal(["https://maker.example.com/versions"], site.Asked);
    }

    [Theory]
    [InlineData("Somebody Else Ltd")]
    [InlineData(null)]
    public async Task Leaves_out_an_installer_signed_by_anyone_else(string? company)
    {
        var (list, failed) = await MakeAsync(new Site(Pages), App, company: company);

        Assert.Empty(list.Programs);
        Assert.Equal(1, failed);
    }

    [Fact]
    public async Task Keeps_yesterdays_line_when_the_website_is_down_or_goes_backwards()
    {
        var before = (await MakeAsync(new Site(Pages), App)).List;

        Assert.Equal(before.Programs, (await MakeAsync(new Site(_ => null), App, before)).List.Programs);
        var older = await MakeAsync(new Site(a => a.EndsWith("versions", StringComparison.Ordinal) ? "app-1.0.exe"u8.ToArray() : null), App, before);
        Assert.Equal("2.10", Assert.Single(older.List.Programs).Version);
        Assert.Contains(_said, s => s.Contains("older than 2.10", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Looks_up_graphics_drivers_and_keeps_yesterdays_answer_when_it_cannot()
    {
        var rule = new GraphicsRule { Id = "nvidia", Maker = "NVIDIA", Names = ["NVIDIA GeForce RTX *"], VersionPage = "https://maker.example.com/driver", VersionPattern = "\"Version\" : \"([\\d.]+)\"" };
        var file = new RuleFile([], [rule]);
        var up = new Maker(new HttpClient(new Site(_ => "{\"Version\" : \"566.36\"}"u8.ToArray())), _ => null, null, _said.Add);
        var down = new Maker(new HttpClient(new Site(_ => null)), _ => null, null, _said.Add);

        var first = (await up.MakeAsync(file, AppList.Empty)).List;
        Assert.Equal("566.36", Assert.Single(first.Graphics).Version);
        Assert.Equal(first.Graphics, (await down.MakeAsync(file, first)).List.Graphics);
    }

    [Fact]
    public void The_real_rules_are_complete_and_use_the_makers_own_sites()
    {
        var file = Rules.Parse(RepoFiles.Read("data", "app-list-rules.json"));
        var rules = file.Programs;

        Assert.Equal(rules.Count, rules.Select(r => r.Id).Distinct().Count());
        Assert.All(rules, r =>
        {
            Assert.True(r.GitHub is not null || (r.VersionPage is not null && r.VersionPattern is not null), r.Id);
            Assert.True(r.GitHub is null ? r.Installer.StartsWith("https://", StringComparison.Ordinal) && r.Installer.Contains("{version}", StringComparison.Ordinal) : r.Installer.Contains('*'), r.Id);
            Assert.Matches("^[a-z0-9-]+$", r.Id);
            Assert.True(r.Company.Length > 0 && r.Publisher.Trim('*').Length > 2 && r.Name.Trim('*').Length > 2, r.Id);
        });
    }
}
