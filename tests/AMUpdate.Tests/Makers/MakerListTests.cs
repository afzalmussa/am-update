using System.Text;
using AMUpdate.Core.Drivers;
using AMUpdate.Core.Makers;
using AMUpdate.Core.OwnList;
using AMUpdate.Core.Platform;
using AMUpdate.Tests.OwnList;
using AMUpdate.Tests.Support;

namespace AMUpdate.Tests.Makers;

/// <summary>Short versions of the real files Dell and Lenovo publish.</summary>
public class MakerListTests
{
    private const string DellIndex = """
        <ManifestIndex xmlns="openmanage/cm/dm">
          <GroupManifest>
            <SupportedSystems><Brand><Model systemID="0905" /></Brand></SupportedSystems>
            <ManifestInformation path="FOLDER1/XPS_0905.cab" />
          </GroupManifest>
        </ManifestIndex>
        """;

    private const string DellModel = """
        <Manifest xmlns="openmanage/cm/dm">
          <SoftwareComponent releaseDate="January 15, 2025" vendorVersion="32.0.15.6641" path="x.EXE">
            <Name><Display lang="en"><![CDATA[NVIDIA Graphics Driver]]></Display></Name>
            <ComponentType value="DRVR" />
            <Category value="VI"><Display lang="en">Video</Display></Category>
            <SupportedDevices><Device><PCIInfo deviceID="1F91" vendorID="10DE" subDeviceID="0905" subVendorID="1028" /></Device></SupportedDevices>
            <SupportedOperatingSystems><OperatingSystem><Display lang="en">Windows 11</Display></OperatingSystem></SupportedOperatingSystems>
          </SoftwareComponent>
          <SoftwareComponent releaseDate="January 15, 2025" vendorVersion="20.0.0.1038">
            <Name><Display lang="en">Intel Rapid Storage Technology Driver</Display></Name>
            <ComponentType value="DRVR" />
            <Category value="SA"><Display lang="en">Serial ATA</Display></Category>
            <SupportedDevices><Device><PCIInfo deviceID="A353" vendorID="8086" subDeviceID="" subVendorID="" /></Device></SupportedDevices>
            <SupportedOperatingSystems><OperatingSystem><Display lang="en">Windows 11</Display></OperatingSystem></SupportedOperatingSystems>
          </SoftwareComponent>
          <SoftwareComponent releaseDate="January 15, 2025" vendorVersion="1.30.0">
            <Name><Display lang="en">XPS 15 7590 System BIOS</Display></Name>
            <ComponentType value="BIOS" />
          </SoftwareComponent>
          <SoftwareComponent releaseDate="January 15, 2025" vendorVersion="99.0.0.1">
            <Name><Display lang="en">Old Windows driver</Display></Name>
            <ComponentType value="DRVR" />
            <SupportedDevices><Device><PCIInfo deviceID="1F91" vendorID="10DE" subDeviceID="" subVendorID="" /></Device></SupportedDevices>
            <SupportedOperatingSystems><OperatingSystem><Display lang="en">Windows 7 64-bit</Display></OperatingSystem></SupportedOperatingSystems>
          </SoftwareComponent>
        </Manifest>
        """;

    private const string LenovoCatalogue = """
        <packages count="2">
          <package><location>https://download.lenovo.com/a/graphics.xml</location><category>Display and Video Graphics</category></package>
          <package><location>https://download.lenovo.com/a/bios.xml</location><category>BIOS UEFI</category></package>
          <package><location>https://somewhere.example.com/other.xml</location><category>Audio</category></package>
        </packages>
        """;

    private const string LenovoPackage = """
        <Package version="32.0.101.6733">
          <Title><Desc id="EN">Intel Graphics Driver - 11</Desc></Title>
          <PackageType type="2" />
          <ReleaseDate>2025-05-28</ReleaseDate>
          <DetectInstall><And>
            <_Driver><HardwareID><![CDATA[PCI\VEN_8086&DEV_A7A0]]></HardwareID><Version>0.1^</Version></_Driver>
            <_Driver><HardwareID><![CDATA[PCI\VEN_8086&DEV_A7A0]]></HardwareID><Version>32.0.101.6733^</Version></_Driver>
          </And></DetectInstall>
        </Package>
        """;

    private static readonly PcModel Xps = new("Dell Inc.", "XPS 15 7590", "0905", "Dell Inc.", "0T8KGX");

    private static readonly PcModel Legion = new("LENOVO", "Legion Pro 5 16IRX8", "82WKCTO1WW", null, null);

    private static readonly Device Graphics = new("a", "NVIDIA GeForce GTX 1650", "Display")
    {
        DriverVersion = "31.0.15.1700",
        DriverDate = new DateOnly(2022, 8, 1),
        Provider = "NVIDIA",
        HardwareIds = [@"PCI\VEN_10DE&DEV_1F91&SUBSYS_09051028&REV_A1", @"PCI\VEN_10DE&DEV_1F91&SUBSYS_09051028"],
    };

    private static byte[]? Site(string address) => address switch
    {
        "https://downloads.dell.com/catalog/CatalogIndexPC.cab" => Encoding.UTF8.GetBytes(DellIndex),
        "https://downloads.dell.com/FOLDER1/XPS_0905.cab" => Encoding.UTF8.GetBytes(DellModel),
        "https://download.lenovo.com/catalog/82WK_Win11.xml" => Encoding.UTF8.GetBytes(LenovoCatalogue),
        "https://download.lenovo.com/a/graphics.xml" => Encoding.UTF8.GetBytes(LenovoPackage),
        _ => null,
    };

    private static Task<MakerCheck> Find(PcModel pc, Func<string, byte[]?>? site = null)
    {
        var http = new HttpClient(new Site(site ?? Site));
        return new MakerDriverFinder(pc, [new DellList(http, new AlreadyOpen(), "Windows 11"), new LenovoList(http, "Windows 11")], new MemoryLog()).FindAsync();
    }

    private static CheckedDriver Check(Device device, MakerCheck maker, params GraphicsEntry[] graphics) =>
        Assert.Single(DriverChecker.Combine([device], [], maker.Drivers, graphics));

    [Fact]
    public async Task Reads_Dells_list_without_the_BIOS_the_drives_or_older_versions_of_Windows()
    {
        var check = await Find(Xps);

        Assert.Equal(MakerAnswer.Checked, check.Answer);
        var driver = Assert.Single(check.Drivers);
        Assert.Equal(("NVIDIA Graphics Driver", "32.0.15.6641", new DateOnly(2025, 1, 15)), (driver.Title, driver.Version, driver.Date));
        Assert.True(driver.Fits(Graphics));
        Assert.False(driver.Fits(Graphics with { HardwareIds = [@"PCI\VEN_10DE&DEV_1F91&SUBSYS_12341028"] }));
    }

    [Fact]
    public async Task Reads_Lenovos_list_by_the_first_four_letters_of_the_model_number()
    {
        var check = await Find(Legion);

        var driver = Assert.Single(check.Drivers);
        Assert.Equal(("Intel Graphics Driver - 11", "32.0.101.6733", new DateOnly(2025, 5, 28)), (driver.Title, driver.Version, driver.Date));
        Assert.True(driver.Fits(Graphics with { HardwareIds = [@"PCI\VEN_8086&DEV_A7A0&SUBSYS_3B9017AA&REV_04"] }));
        Assert.False(driver.Fits(Graphics with { HardwareIds = [@"PCI\VEN_8086&DEV_A7A0F"] }));
    }

    [Fact]
    public async Task Carries_on_when_there_is_no_list_or_it_cannot_be_read()
    {
        Assert.Equal(MakerAnswer.NoList, (await Find(new PcModel("HP", "Pavilion 15", "8A2F", null, null))).Answer);
        Assert.Equal(MakerAnswer.NoList, (await Find(Xps with { Sku = "FFFF" })).Answer);
        Assert.Equal(MakerAnswer.NoList, (await Find(Legion with { Sku = "ZZZZ" })).Answer);
        Assert.Equal(MakerAnswer.Failed, (await Find(Xps, _ => null)).Answer);
        Assert.Equal(MakerAnswer.Failed, (await Find(Xps, _ => "not xml"u8.ToArray())).Answer);
    }

    [Fact]
    public async Task Says_when_the_maker_has_a_newer_one()
    {
        var result = Check(Graphics, await Find(Xps));

        Assert.Equal(DriverStatus.MakerHasNewer, result.Status);
        Assert.Equal("You have 31.0.15.1700 (517.00), dated 1 August 2022. Dell has 32.0.15.6641, dated 15 January 2025.", DriversText.Detail(result));
    }

    [Theory]
    [InlineData("32.0.15.6641", "2025-01-15", "NVIDIA", false)]
    [InlineData("32.0.15.8000", "2025-06-01", "NVIDIA", false)]
    [InlineData("31.0.15.1700", "2025-06-01", "NVIDIA", false)]
    [InlineData("31.0.1700", "2022-08-01", "NVIDIA", false)]
    [InlineData("6.0.9593.1", "2022-08-01", "Realtek", false)]
    [InlineData("10.0.26100.1", "2006-06-21", "Microsoft", false)]
    [InlineData("31.0.15.1700", "2022-08-01", "NVIDIA", true)]
    public void Only_calls_the_makers_driver_newer_when_there_is_no_doubt(string version, string date, string provider, bool expected)
    {
        var device = Graphics with { DriverVersion = version, Provider = provider, DriverDate = DateOnly.Parse(date, System.Globalization.CultureInfo.InvariantCulture) };

        Assert.Equal(expected, DriverRules.IsNewer(device, new MakerDriver("Dell", "Driver", "32.0.15.6641", new DateOnly(2025, 1, 15), [])));
    }

    [Theory]
    [InlineData("NVIDIA GeForce RTX 4070", "32.0.15.6636", "581.57", true)]
    [InlineData("NVIDIA GeForce RTX 4070", "32.0.15.8157", "581.57", false)]
    [InlineData("NVIDIA GeForce GTX 1060 6GB", "32.0.15.6636", "581.57", false)]
    public void Knows_NVIDIAs_own_numbers_and_which_cards_the_newest_driver_is_for(string name, string installed, string newest, bool expected)
    {
        var entry = new GraphicsEntry { Id = "nvidia", Maker = "NVIDIA", Names = ["NVIDIA GeForce RTX *", "NVIDIA GeForce GTX 16*"], Version = newest };
        var result = Check(Graphics with { Name = name, DriverVersion = installed }, MakerCheck.None, entry);

        Assert.Equal(expected ? DriverStatus.MakerHasNewer : DriverStatus.NothingNewer, result.Status);
    }

    [Theory]
    [InlineData("Dell Inc.", "XPS 15 7590", "0905", "Dell XPS 15 7590", "Dell")]
    [InlineData("HP", "HP Pavilion Laptop 15", "8A2F", "HP Pavilion Laptop 15", "HP")]
    [InlineData("System manufacturer", "System Product Name", "SKU", "ASUS TUF GAMING B650M-PLUS", "ASUS")]
    public void Names_the_PC_or_the_motherboard_of_one_somebody_built(string maker, string model, string sku, string expected, string support)
    {
        var pc = Read(("SystemManufacturer", maker), ("SystemProductName", model), ("SystemSKU", sku), ("BaseBoardManufacturer", "ASUSTeK COMPUTER INC."), ("BaseBoardProduct", "TUF GAMING B650M-PLUS"));

        Assert.Equal(expected, pc.Name);
        Assert.Equal(support, MakerSupport.ForPc(pc)!.Name);
    }

    [Fact]
    public void Reads_the_name_people_know_for_a_Lenovo()
    {
        var pc = Read(("SystemManufacturer", "LENOVO"), ("SystemProductName", "82WK"), ("SystemVersion", "Legion Pro 5 16IRX8"), ("SystemSKU", "LENOVO_MT_82WK"));

        Assert.Equal(("Lenovo Legion Pro 5 16IRX8", "82WK"), (pc.Name, pc.Sku));
    }

    [Fact]
    public void Says_what_was_asked()
    {
        var checkedList = DriversText.Maker(new DriverCheckResult([], true) { Pc = Xps, Maker = MakerAnswer.Checked });
        Assert.Equal("This PC is a Dell XPS 15 7590. AM Update also checked Dell's own list of drivers for it.", checkedList);
        Assert.EndsWith("so look on its website. HP Support Assistant is its own app for this.", DriversText.Maker(new DriverCheckResult([], true) { Pc = new PcModel("HP", "Pavilion", null, null, null) }));
        Assert.Equal("", DriversText.Maker(new DriverCheckResult([], true)));
    }

    private static PcModel Read(params (string Name, string Value)[] bios) => PcModel.Read(new Bios(bios.ToDictionary(b => b.Name, b => b.Value)), new MemoryLog());

    private sealed class Bios(Dictionary<string, string> values) : IRegistryReader
    {
        public object? GetValue(RegistryRoot root, string key, string name, bool use32BitView = false) => key == PcModel.BiosKey ? values.GetValueOrDefault(name) : null;

        public IReadOnlyList<string> GetSubKeyNames(RegistryRoot root, string key, bool use32BitView = false) => [];

        public IReadOnlyList<string> GetValueNames(RegistryRoot root, string key, bool use32BitView = false) => [];
    }

    private sealed class AlreadyOpen : ICabinet
    {
        public Task<byte[]> OpenAsync(byte[] cabinet, CancellationToken cancellationToken = default) => Task.FromResult(cabinet);
    }
}
