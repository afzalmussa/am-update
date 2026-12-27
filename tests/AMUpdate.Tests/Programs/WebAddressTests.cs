using AMUpdate.Core.Programs;

namespace AMUpdate.Tests.Programs;

public class WebAddressTests
{
    [Theory]
    [InlineData("https://www.mozilla.org/firefox", "https://www.mozilla.org/firefox")]
    [InlineData("http://www.7-zip.org/", "https://www.7-zip.org/")]
    [InlineData("www.videolan.org", "https://www.videolan.org/")]
    public void Makes_ordinary_addresses_https(string given, string expected) => Assert.Equal(expected, WebAddress.Clean(given));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Contact your administrator")]
    [InlineData(@"C:\Program Files\App\readme.txt")]
    [InlineData("file:///C:/Windows/System32/calc.exe")]
    [InlineData("mailto:help@example.com")]
    [InlineData("javascript:alert(1)")]
    [InlineData("http://localhost/")]
    [InlineData("http://192.168.0.1/")]
    [InlineData("https://bank.example@other.example/")]
    [InlineData("https://example.com:8443/")]
    public void Turns_down_anything_else(string? given) => Assert.Null(WebAddress.Clean(given));

    [Fact]
    public void Shows_the_part_people_recognise() => Assert.Equal("mozilla.org", WebAddress.SiteName("https://www.mozilla.org/firefox"));
}
