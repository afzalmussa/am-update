using AMUpdate.Core.Platform;
using AMUpdate.Core.Programs;
using AMUpdate.Tests.Support;

namespace AMUpdate.Tests.Programs;

public class InstalledProgramReaderTests
{
    private readonly FakeRegistry _registry = new();

    private IReadOnlyList<InstalledProgram> Read() => new InstalledProgramReader(_registry, new MemoryLog()).Read();

    [Fact]
    public void Lists_64_bit_32_bit_and_this_accounts_programs()
    {
        _registry.Add(RegistryRoot.LocalMachine, false, "Firefox", ("DisplayName", "Mozilla Firefox"), ("Publisher", "Mozilla"), ("DisplayVersion", "146.0"));
        _registry.Add(RegistryRoot.LocalMachine, true, "{7-Zip}", ("DisplayName", "7-Zip 24.09"), ("Publisher", "Igor Pavlov"));
        _registry.Add(RegistryRoot.CurrentUser, false, "Spotify", ("DisplayName", "Spotify"), ("Publisher", "Spotify AB"));

        var programs = Read();

        Assert.Equal(["7-Zip 24.09", "Mozilla Firefox", "Spotify"], programs.Select(p => p.Name).Order());
        var firefox = programs.Single(p => p.Name == "Mozilla Firefox");
        Assert.Equal("146.0", firefox.Version);
        Assert.Equal(["Firefox"], firefox.Keys);
    }

    [Fact]
    public void Leaves_out_hidden_parts_and_Windows_updates_like_Settings_does()
    {
        _registry.Add(RegistryRoot.LocalMachine, false, "a", ("DisplayName", "Hidden part"), ("SystemComponent", 1));
        _registry.Add(RegistryRoot.LocalMachine, false, "b", ("DisplayName", "Office update"), ("ParentKeyName", "Office16"));
        _registry.Add(RegistryRoot.LocalMachine, false, "c", ("DisplayName", "Some hotfix"), ("ReleaseType", "Hotfix"));
        _registry.Add(RegistryRoot.LocalMachine, false, "d", ("DisplayName", "Security Update for Windows (KB5034441)"));
        _registry.Add(RegistryRoot.LocalMachine, false, "e", ("Publisher", "No name at all"));
        _registry.Add(RegistryRoot.LocalMachine, false, "f", ("DisplayName", "VLC media player"));

        Assert.Equal(["VLC media player"], Read().Select(p => p.Name));
    }

    [Fact]
    public void A_program_with_two_entries_appears_once_and_keeps_both_keys()
    {
        _registry.Add(RegistryRoot.LocalMachine, false, "x64", ("DisplayName", "Zoom Workplace"));
        _registry.Add(RegistryRoot.LocalMachine, true, "x86", ("DisplayName", "Zoom Workplace"), ("DisplayVersion", "6.3"));

        var zoom = Assert.Single(Read());
        Assert.Equal("6.3", zoom.Version);
        Assert.Equal(["x64", "x86"], zoom.Keys);
    }

    [Fact]
    public void Two_different_versions_of_a_program_are_both_listed()
    {
        _registry.Add(RegistryRoot.LocalMachine, false, "a", ("DisplayName", "Blender"), ("DisplayVersion", "4.2"));
        _registry.Add(RegistryRoot.LocalMachine, false, "b", ("DisplayName", "Blender"), ("DisplayVersion", "5.0"));

        Assert.Equal(["4.2", "5.0"], Read().Select(p => p.Version));
    }

    [Theory]
    [InlineData("Realtek High Definition Audio Driver", true)]
    [InlineData("NVIDIA Graphics Driver 566.36", true)]
    [InlineData("Intel(R) Chipset Device Software", true)]
    [InlineData("Google Chrome", false)]
    [InlineData("Microsoft ODBC Driver 17 for SQL Server", false)]
    [InlineData("Microsoft OLE DB Driver 19 for SQL Server", false)]
    [InlineData("Windows Application Driver", false)]
    [InlineData("HP Smart", false)]
    public void Knows_a_driver_from_a_program(string name, bool isDriver)
    {
        _registry.Add(RegistryRoot.LocalMachine, false, "a", ("DisplayName", name));

        Assert.Equal(isDriver, Assert.Single(Read()).IsDriver);
    }

    [Theory]
    [InlineData(@"C:\Program Files\App\app.exe,0", @"C:\Program Files\App\app.exe")]
    [InlineData(@"""C:\Program Files\App\app.exe"",-101", @"C:\Program Files\App\app.exe")]
    [InlineData(@"C:\Program Files\App, Inc\app.exe", @"C:\Program Files\App, Inc\app.exe")]
    [InlineData(@"C:\Windows\Installer\{A}\icon.ico", null)]
    [InlineData(null, null)]
    public void Finds_the_programs_own_file(string? icon, string? expected) => Assert.Equal(expected, InstalledProgramReader.MainFile(icon));

    [Fact]
    public void Takes_the_first_usable_website()
    {
        _registry.Add(RegistryRoot.LocalMachine, false, "a", ("DisplayName", "Paint.NET"), ("URLUpdateInfo", @"C:\help.txt"), ("URLInfoAbout", "http://www.getpaint.net"));

        Assert.Equal("https://www.getpaint.net/", Assert.Single(Read()).Website);
    }
}
