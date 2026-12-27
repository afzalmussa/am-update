using System.Xml.Linq;
using AMUpdate.Tests.Support;

namespace AMUpdate.Tests.Repository;

public class RepositoryFileTests
{
    private static readonly XNamespace V3 = "urn:schemas-microsoft-com:asm.v3";

    [Fact]
    public void The_app_opens_without_asking_for_administrator_rights()
    {
        // Running as administrator can mean running as a different account, which would list the wrong person's programs.
        var manifest = XDocument.Parse(RepoFiles.Read("src", "AMUpdate", "app.manifest"));
        var level = manifest.Descendants(V3 + "requestedExecutionLevel").Single().Attribute("level")?.Value;

        Assert.Equal("asInvoker", level);
    }

    [Fact]
    public void Core_has_no_Windows_only_code_so_it_tests_on_any_PC()
    {
        var project = XDocument.Parse(RepoFiles.Read("src", "AMUpdate.Core", "AMUpdate.Core.csproj"));

        Assert.Equal("net10.0", project.Descendants("TargetFramework").Single().Value);
    }

    [Fact]
    public void The_build_workflow_tests_Core_on_Linux_and_builds_the_app_on_Windows()
    {
        var workflow = RepoFiles.Read(".github", "workflows", "build.yml");

        Assert.Contains("runs-on: ubuntu-latest", workflow);
        Assert.Contains("runs-on: windows-latest", workflow);
        Assert.Contains("dotnet publish src/AMUpdate", workflow);
    }

    [Fact]
    public void A_release_has_the_file_the_download_link_asks_for()
    {
        var workflow = RepoFiles.Read(".github", "workflows", "release.yml");

        Assert.Contains("https://github.com/afzalmussa/am-update/releases/latest/download/AMUpdate.exe", RepoFiles.Read("README.md"));
        Assert.Contains("'publish/AMUpdate.exe', 'publish/AMUpdate.exe.sha256'", workflow);
        Assert.Contains("- \"v*\"", workflow);
    }

    [Fact]
    public void The_release_notes_say_what_Pro_costs_and_the_unproven_checks_come_first()
    {
        Assert.Contains(AMUpdate.Core.Licensing.LicenceText.Price, RepoFiles.Read("docs", "release-notes.md"));

        var steps = RepoFiles.Read("docs", "releasing.md");
        Assert.InRange(steps.IndexOf("A real driver install", StringComparison.Ordinal), 0, steps.IndexOf("## Before you release", StringComparison.Ordinal));
    }

    [Fact]
    public void Every_picture_in_the_README_is_in_the_repository()
    {
        foreach (System.Text.RegularExpressions.Match picture in System.Text.RegularExpressions.Regex.Matches(RepoFiles.Read("README.md"), @"!\[[^\]]*\]\(([^)]+)\)"))
        {
            Assert.True(File.Exists(Path.Combine([RepoFiles.Root, .. picture.Groups[1].Value.Split('/')])), picture.Value);
        }
    }
}
