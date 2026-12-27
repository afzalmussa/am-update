using AMUpdate.Core.Drivers;
using AMUpdate.Core.Makers;
using AMUpdate.Core.OwnList;
using AMUpdate.Core.Wording;
using AMUpdate.Tests.Support;

namespace AMUpdate.Tests.Drivers;

public class DriverCheckerTests
{
    private static readonly Device Sound = new("a", "Realtek High Definition Audio", "MEDIA")
    {
        DriverVersion = "6.0.9549.1",
        DriverDate = new DateOnly(2023, 7, 11),
        Provider = "Realtek Semiconductor Corp.",
        HardwareIds = [@"HDAUDIO\FUNC_01&VEN_10EC&DEV_0256", @"HDAUDIO\FUNC_01&VEN_10EC"],
    };

    private static readonly OfferedDriver NewSound = new("1", 200, "Realtek Semiconductor Corp. - MEDIA - 6.0.9669.1")
    {
        HardwareIds = [@"hdaudio\func_01&ven_10ec&dev_0256"],
        Class = "Sound",
        Provider = "Realtek Semiconductor Corp.",
        Date = new DateOnly(2024, 5, 7),
    };

    private static CheckedDriver Check(Device device, params OfferedDriver[] offers) => Assert.Single(DriverChecker.Combine([device], offers, [], []));

    [Fact]
    public void Offers_a_newer_driver_for_the_right_device()
    {
        var result = Check(Sound, NewSound);

        Assert.Equal(DriverStatus.UpdateAvailable, result.Status);
        Assert.Equal("You have 6.0.9549.1, dated 11 July 2023. Windows Update has 6.0.9669.1, dated 7 May 2024.", DriversText.Detail(result));
    }

    [Fact]
    public void Ignores_a_driver_for_another_device() =>
        Assert.Equal(DriverStatus.NothingNewer, Check(Sound, NewSound with { HardwareIds = [@"PCI\VEN_8086"] }).Status);

    [Theory]
    // Same maker: the version and the date both count.
    [InlineData("6.0.9669.1", "2024-05-07", "Realtek", true)]
    [InlineData("6.0.9549.1", "2024-05-07", "Realtek", false)]
    [InlineData("6.0.8000.1", "2024-05-07", "Realtek", false)]
    [InlineData("6.0.9669.1", "2020-01-01", "Realtek", false)]
    [InlineData("6.0.9669.1", "2023-07-11", "Realtek", true)]
    // Another maker: the version numbers mean nothing next to each other, so only a later date will do.
    [InlineData("1.0.0.1", "2024-05-07", "Dolby", true)]
    [InlineData("99.0.0.1", "2023-07-11", "Dolby", false)]
    [InlineData("99.0.0.1", "2020-01-01", "Dolby", false)]
    public void Only_calls_a_driver_newer_when_there_is_no_doubt(string version, string date, string provider, bool expected)
    {
        var offer = NewSound with { Title = $"{provider} - MEDIA - {version}", Provider = provider, Date = DateOnly.Parse(date, System.Globalization.CultureInfo.InvariantCulture) };

        Assert.Equal(expected, DriverRules.IsNewer(Sound, offer));
    }

    [Fact]
    public void Without_a_date_nothing_is_newer() => Assert.False(DriverRules.IsNewer(Sound, NewSound with { Date = null }));

    [Fact]
    public void A_device_without_a_driver_takes_what_there_is()
    {
        var device = Sound with { DriverVersion = null, DriverDate = null, Provider = null, Problem = 28 };

        Assert.Equal(DriverStatus.UpdateAvailable, Check(device, NewSound).Status);
        Assert.Equal(DriverStatus.NeedsAttention, Check(device).Status);
        Assert.StartsWith("It doesn't have a driver.", DriversText.Detail(Check(device)));
    }

    [Theory]
    [InlineData("Firmware", "System Firmware")]
    [InlineData("SCSIAdapter", "Standard NVM Express Controller")]
    [InlineData("HDC", "Intel(R) 500 Series Chipset Family SATA AHCI Controller")]
    [InlineData("DiskDrive", "Samsung SSD 990 PRO 2TB")]
    [InlineData("System", "Intel RST VMD Controller 467F")]
    [InlineData("System", "Dell BIOS 1.20.0")]
    public void Never_offers_firmware_or_the_drivers_the_drives_need(string deviceClass, string name)
    {
        var device = Sound with { Class = deviceClass, Name = name };

        Assert.Equal(DriverStatus.LeftAlone, Check(device, NewSound).Status);
    }

    [Theory]
    [InlineData("Firmware", "Lenovo Ltd. - Firmware - 1.0.0.52")]
    [InlineData("System", "Intel - SCSIAdapter RAID - 20.0.0.1038")]
    public void Never_offers_a_driver_that_is_really_firmware(string offerClass, string title) =>
        Assert.Equal(DriverStatus.NothingNewer, Check(Sound, NewSound with { Class = offerClass, Title = title }).Status);

    [Fact]
    public void An_extra_part_for_a_driver_is_not_compared_with_the_driver() =>
        Assert.Equal(DriverStatus.NothingNewer, Check(Sound, NewSound with { Class = "Extension" }).Status);

    [Fact]
    public void Picks_the_newest_of_several() =>
        Assert.Equal("2", Check(Sound, NewSound, NewSound with { Id = "2", Title = "Realtek - MEDIA - 6.0.9700.1", Date = new DateOnly(2024, 9, 1) }).Offer!.Id);

    [Fact]
    public void Identical_devices_share_a_line()
    {
        var result = Assert.Single(DriverChecker.Combine([Sound, Sound with { Id = "b" }], [], [], []));

        Assert.Equal(2, result.Count);
        Assert.Equal("Realtek High Definition Audio (2 of these)", DriversText.Name(result));
    }

    [Fact]
    public void Knows_the_drivers_that_are_part_of_Windows_and_the_ones_in_trouble()
    {
        Assert.Equal(DriverStatus.FromWindows, Check(Sound with { Provider = "Microsoft" }).Status);
        var broken = Check(Sound with { Problem = 43 });
        Assert.Equal(DriverStatus.NeedsAttention, broken.Status);
        Assert.Contains("Windows reports a problem with it (code 43).", DriversText.Detail(broken));
    }

    [Theory]
    [InlineData("Realtek - MEDIA - 6.0.9669.1", "6.0.9669.1")]
    [InlineData("Intel Corporation - Bluetooth - 23.60.0.1", "23.60.0.1")]
    [InlineData("NVIDIA driver update for NVIDIA GeForce RTX 4070", null)]
    public void Reads_the_version_from_the_title(string title, string? expected) => Assert.Equal(expected, new OfferedDriver("1", 1, title).Version);

    [Fact]
    public async Task Says_when_Windows_Update_did_not_answer()
    {
        var result = await new DriverChecker(new Devices(Sound), new Offers(null), new Maker(), new Lists(), new MemoryLog()).CheckAsync();

        Assert.False(result.WindowsUpdateAnswered);
        Assert.Equal("", DriversText.Summary(result));
    }

    [Fact]
    public void The_summary_says_who_was_asked()
    {
        Assert.Equal("Windows Update has no newer drivers for this PC.", DriversText.Summary(new DriverCheckResult([Check(Sound)], true)));
        Assert.Equal("Windows Update has a newer driver for 1 device. Windows says 1 device isn't working properly.",
            DriversText.Summary(new DriverCheckResult([Check(Sound, NewSound), Check(Sound with { Problem = 10 })], true)));
    }

    [Fact]
    public void The_words_pass_the_wording_rules() =>
        Assert.All(Enum.GetValues<DriverStatus>(), s => Assert.True(WordingRules.Passes(DriversText.Heading(s)) && WordingRules.Passes(DriversText.Explanation(s))));

    private sealed class Devices(params Device[] devices) : IDeviceList
    {
        public Task<IReadOnlyList<Device>> ReadAsync(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<Device>>(devices);
    }

    private sealed class Offers(IReadOnlyList<OfferedDriver>? offers) : IDriverOffers
    {
        public Task<IReadOnlyList<OfferedDriver>?> FindAsync(CancellationToken cancellationToken = default) => Task.FromResult(offers);
    }

    private sealed class Maker : IMakerDrivers
    {
        public PcModel Pc { get; } = new("Dell Inc.", "XPS 15 7590", "0905", null, null);

        public Task<MakerCheck> FindAsync(CancellationToken cancellationToken = default) => Task.FromResult(MakerCheck.None);
    }

    private sealed class Lists : IAppListSource
    {
        public Task<AppList> ReadAsync(CancellationToken cancellationToken = default) => Task.FromResult(AppList.Empty);
    }
}
