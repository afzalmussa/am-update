using System.Net;
using System.Security.Cryptography;
using System.Text;
using AMUpdate.Core.Logging;
using AMUpdate.Core.OwnList;
using AMUpdate.Core.Programs;
using AMUpdate.Core.Wording;
using AMUpdate.Tests.Support;

namespace AMUpdate.Tests.OwnList;

public sealed class OwnListTests : IDisposable
{
    private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);

    private static readonly DateTimeOffset Now = new(2026, 12, 27, 12, 0, 0, TimeSpan.Zero);

    internal static readonly AppListEntry Firefox = new()
    {
        Id = "firefox-en-gb",
        Name = "Mozilla Firefox (x64 en-GB)",
        Publisher = "Mozilla",
        Version = "146.0.1",
        Address = "https://download.example.com/Firefox%20Setup%20146.0.1.exe",
        Sha256 = new string('A', 64),
        Size = 100,
        Company = "Mozilla Corporation",
        Arguments = "/S",
    };

    private string PrivateKey => Convert.ToBase64String(_key.ExportPkcs8PrivateKey());

    private string PublicKey => Convert.ToBase64String(_key.ExportSubjectPublicKeyInfo());

    public void Dispose() => _key.Dispose();

    [Fact]
    public void A_signed_list_reads_back_the_same()
    {
        var list = SignedAppList.Read(SignedAppList.Write(new AppList(Now, [Firefox]), PrivateKey), PublicKey, Now.AddDays(1));

        Assert.Equal(Firefox, Assert.Single(list.Programs));
    }

    [Fact]
    public void A_list_signed_with_another_key_is_refused() =>
        Assert.Throws<InvalidDataException>(() => SignedAppList.Read(SignedAppList.Write(new AppList(Now, [Firefox]), PrivateKey), SignedAppList.PublicKey, Now));

    [Fact]
    public void A_list_changed_after_signing_is_refused()
    {
        var file = Encoding.UTF8.GetString(SignedAppList.Write(new AppList(Now, [Firefox]), PrivateKey));
        var other = Encoding.UTF8.GetString(SignedAppList.Write(new AppList(Now, [Firefox with { Version = "999.0" }]), PrivateKey));
        var mixed = file[..file.IndexOf("\"signature\"", StringComparison.Ordinal)] + other[other.IndexOf("\"signature\"", StringComparison.Ordinal)..];

        Assert.Throws<InvalidDataException>(() => SignedAppList.Read(Encoding.UTF8.GetBytes(mixed), PublicKey, Now));
    }

    [Theory]
    [InlineData("")]
    [InlineData("{}")]
    [InlineData("null")]
    [InlineData("404: Not Found")]
    [InlineData("""{"list":"AAAA","signature":"AAAA"}""")]
    public void Anything_else_is_refused(string file) =>
        Assert.Throws<InvalidDataException>(() => SignedAppList.Read(Encoding.UTF8.GetBytes(file), PublicKey, Now));

    [Fact]
    public void A_list_that_stopped_being_updated_is_not_used() =>
        Assert.Throws<InvalidDataException>(() => SignedAppList.Read(SignedAppList.Write(new AppList(Now, [Firefox]), PrivateKey), PublicKey, Now.AddDays(31)));

    [Fact]
    public void Lines_that_make_no_sense_are_left_out()
    {
        AppListEntry[] bad = [Firefox with { Address = "http://download.example.com/a.exe" }, Firefox with { Sha256 = "" }, Firefox with { Version = "latest" }, Firefox with { Company = "" }, Firefox with { Size = 0 }];

        Assert.Empty(SignedAppList.Read(SignedAppList.Write(new AppList(Now, bad), PrivateKey), PublicKey, Now).Programs);
    }

    [Fact]
    public async Task Being_offline_leaves_an_empty_list_and_a_line_in_the_log()
    {
        var log = new MemoryLog();
        using var http = new HttpClient(new Site(_ => null));

        Assert.Empty((await new OnlineAppList(http, log).ReadAsync()).Programs);
        Assert.True(log.Has(LogLevel.Warning, "own list couldn't be used"));
    }

    [Theory]
    [InlineData("Mozilla Firefox (x64 en-GB)", "Mozilla", false, true)]
    [InlineData("Mozilla Firefox ESR (x64 en-GB)", "Mozilla", false, false)]
    [InlineData("Mozilla Firefox (x64 en-GB)", "Somebody else", false, false)]
    [InlineData("Mozilla Firefox (x64 en-GB)", null, false, false)]
    [InlineData("Mozilla Firefox (x64 en-GB)", "Mozilla", true, false)]
    public void Matches_the_whole_name_and_the_maker(string name, string? publisher, bool is32Bit, bool expected) =>
        Assert.Equal(expected, Firefox.Matches(new InstalledProgram(name, publisher, "1.0") { Is32Bit = is32Bit }));

    [Theory]
    [InlineData("{B27BF9C5-3F5A-4AAA-9C0D-0A5B1E6B7C11}", true)]
    [InlineData("KeePassXC_is1", false)]
    public void A_Windows_Installer_file_only_matches_a_copy_that_came_from_one(string key, bool expected)
    {
        var msi = Firefox with { Address = "https://download.example.com/KeePassXC-2.8.0-x64.msi", Name = "KeePassXC" };

        Assert.Equal(expected, msi.Matches(new InstalledProgram("KeePassXC", "Mozilla", "2.7") { Keys = [key] }));
    }

    [Fact]
    public void A_star_stands_for_a_version_in_the_name()
    {
        var audacity = Firefox with { Name = "Audacity *", Publisher = "Audacity Team" };

        Assert.True(audacity.Matches(new InstalledProgram("Audacity 3.7.1", "Audacity Team", "3.7.1")));
        Assert.False(audacity.Matches(new InstalledProgram("Plugins for Audacity 1", "Audacity Team", "3.7.1")));
    }

    [Fact]
    public void The_email_lists_the_programs_but_not_drivers_and_goes_to_us()
    {
        CheckedProgram[] programs =
        [
            new(new InstalledProgram("Village Accounts & Co", "Village", "19.2"), ProgramStatus.CouldNotCheck),
            new(new InstalledProgram("Realtek Audio Driver", "Realtek", "6.0") { IsDriver = true }, ProgramStatus.CouldNotCheck),
            new(new InstalledProgram("VLC media player", "VideoLAN", "3.0"), ProgramStatus.UpToDate),
        ];
        var address = TellUsEmail.Address(programs);

        Assert.StartsWith("mailto:contact@amsoftware.uk?subject=", address);
        Assert.Contains("Village%20Accounts%20%26%20Co", address);
        Assert.DoesNotContain("Realtek", address);
        Assert.DoesNotContain("VLC", address);
    }

    [Fact]
    public void A_long_email_is_cut_at_a_whole_line()
    {
        var programs = Enumerable.Range(1, 200).Select(i => new CheckedProgram(new InstalledProgram($"Program number {i}", "Maker", "1.0"), ProgramStatus.CouldNotCheck));
        var address = TellUsEmail.Address(programs);

        Assert.True(address.Length <= 1900);
        Assert.EndsWith("and more\r\n", Uri.UnescapeDataString(address));
    }

    [Fact]
    public void The_words_pass_the_wording_rules() =>
        Assert.All(new[] { TellUsEmail.Explanation, TellUsEmail.NoEmail, TellUsEmail.Subject }, t => Assert.True(WordingRules.Passes(t), t));
}

/// <summary>Pretend websites. A page that isn't there answers "not found".</summary>
internal sealed class Site(Func<string, byte[]?> page) : HttpMessageHandler
{
    public List<string> Asked { get; } = [];

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var address = request.RequestUri!.AbsoluteUri;
        Asked.Add(address);
        return Task.FromResult(page(address) is { } bytes
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) }
            : new HttpResponseMessage(HttpStatusCode.NotFound));
    }
}
