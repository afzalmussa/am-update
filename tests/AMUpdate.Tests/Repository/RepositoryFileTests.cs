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
}
