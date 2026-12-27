using System.Text;
using AMUpdate.Core.Configuration;

namespace AMUpdate.Tests.Configuration;

public class AppSettingsTests
{
    private static AppSettings Parse(string json) => AppSettings.Load(new MemoryStream(Encoding.UTF8.GetBytes(json)));

    [Fact]
    public void The_settings_built_into_the_app_load()
    {
        var settings = AppSettings.LoadEmbedded();

        Assert.NotNull(settings.Polar);
        Assert.False(settings.Polar.Sandbox);
    }

    [Fact]
    public void Shipped_settings_hold_no_secrets()
    {
        // The app only needs ids that Polar says are safe to publish. An access token must never be in the repository.
        var text = AMUpdate.Tests.Support.RepoFiles.Read("src", "AMUpdate.Core", "Configuration", "appsettings.json");

        Assert.DoesNotContain("polar_oat_", text, StringComparison.Ordinal);
        Assert.DoesNotContain("polar_pat_", text, StringComparison.Ordinal);
        Assert.DoesNotContain("token", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("secret", text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Reads_every_value()
    {
        var settings = Parse("""
            {
              "checkoutUrl": "https://buy.polar.sh/polar_cl_abc",
              "polar": { "organizationId": "11111111-1111-1111-1111-111111111111", "benefitId": "22222222-2222-2222-2222-222222222222" }
            }
            """);

        Assert.True(settings.HasCheckoutUrl);
        Assert.Equal(Guid.Parse("11111111-1111-1111-1111-111111111111"), settings.Polar!.OrganizationGuid);
        Assert.Equal(Guid.Parse("22222222-2222-2222-2222-222222222222"), settings.Polar.BenefitGuid);
        Assert.False(settings.Polar.Sandbox);
        Assert.True(settings.Polar.IsConfigured);
    }

    [Fact]
    public void Comments_and_trailing_commas_are_allowed_so_hand_edits_dont_break_it()
    {
        var settings = Parse("""
            {
              // the shop page
              "checkoutUrl": "https://example.com/buy",
            }
            """);

        Assert.True(settings.HasCheckoutUrl);
    }

    [Fact]
    public void A_broken_file_falls_back_to_nothing_set_up()
    {
        var settings = Parse("{ not json");

        Assert.False(settings.HasCheckoutUrl);
        Assert.Null(settings.Polar);
    }

    [Theory]
    [InlineData("https://example.com/buy", true)]
    [InlineData("  https://example.com/buy  ", true)]
    [InlineData("http://example.com/buy", false)]
    [InlineData("file:///C:/Windows/notepad.exe", false)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("example.com/buy", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Only_https_addresses_are_usable(string? url, bool usable)
    {
        Assert.Equal(usable, AppSettings.IsUsableUrl(url));
    }

    [Theory]
    [InlineData(null, null, false)]
    [InlineData("11111111-1111-1111-1111-111111111111", null, false)]
    [InlineData(null, "22222222-2222-2222-2222-222222222222", false)]
    [InlineData("11111111-1111-1111-1111-111111111111", "22222222-2222-2222-2222-222222222222", true)]
    public void Polar_needs_both_the_organisation_and_the_benefit(string? organisation, string? benefit, bool configured)
    {
        Assert.Equal(configured, new PolarSettings { OrganizationId = organisation, BenefitId = benefit }.IsConfigured);
    }
}
