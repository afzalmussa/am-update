using System.Net.Http;
using AMUpdate.Core.Makers;
using AMUpdate.Windows.Makers;
using Xunit.Abstractions;

namespace AMUpdate.UI.Tests;

/// <summary>Reads the real lists from Dell and Lenovo. Only when AMUPDATE_REAL_LISTS is set, because it needs their websites.</summary>
public class RealMakerListTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData("Dell Inc.", "XPS 15 7590", "0905")]
    [InlineData("LENOVO", "IdeaPad Slim 5 16IRL8", "82XV")]
    public async Task Reads_a_makers_list_for_a_real_model(string maker, string model, string sku)
    {
        if (Environment.GetEnvironmentVariable("AMUPDATE_REAL_LISTS") is not { Length: > 0 })
        {
            return;
        }

        using var http = new HttpClient();
        var log = new MemoryLog();
        var check = await new MakerDriverFinder(new PcModel(maker, model, sku, null, null), [new DellList(http, new WindowsCabinet(), "Windows 11"), new LenovoList(http, "Windows 11")], log).FindAsync();

        log.Lines.ForEach(output.WriteLine);
        Assert.Equal(MakerAnswer.Checked, check.Answer);
        Assert.True(check.Drivers.Count > 5);
        Assert.Contains(check.Drivers, d => d.Title.Contains("Graphics", StringComparison.OrdinalIgnoreCase));
    }
}
