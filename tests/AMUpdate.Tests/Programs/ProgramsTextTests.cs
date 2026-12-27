using AMUpdate.Core.Programs;
using AMUpdate.Core.Wording;

namespace AMUpdate.Tests.Programs;

public class ProgramsTextTests
{
    private static CheckedProgram Item(ProgramStatus status, string? version = "1.0", bool driver = false) =>
        new(new InstalledProgram("App", "Maker", version) { IsDriver = driver }, status) { LatestVersion = "2.0", InstallVersion = "2.0", Updater = "Steam" };

    private static string Summary(params ProgramStatus[] statuses) => ProgramsText.Summary(new CheckResult(statuses.Select(s => Item(s)).ToList(), true));

    [Fact]
    public void Says_how_many_updates_there_are()
    {
        Assert.Equal("1 of your 2 programs has an update.", Summary(ProgramStatus.UpdateAvailable, ProgramStatus.UpToDate));
        Assert.Equal("2 of your 2 programs have an update.", Summary(ProgramStatus.UpdateAvailable, ProgramStatus.UpdateAvailable));
    }

    [Fact]
    public void Always_says_when_some_programs_could_not_be_checked()
    {
        Assert.Equal("No updates found in the programs AM Update could check, out of 2. AM Update couldn't be sure about 1.",
            Summary(ProgramStatus.UpToDate, ProgramStatus.CouldNotCheck));
        Assert.EndsWith("couldn't be sure about 2.", Summary(ProgramStatus.UpdateAvailable, ProgramStatus.CouldNotCheck, ProgramStatus.VersionUnknown));
    }

    [Fact]
    public void Parts_of_other_programs_are_not_counted_as_programs() =>
        Assert.Equal("1 of your 2 programs has an update.", Summary(ProgramStatus.UpdateAvailable, ProgramStatus.UpToDate, ProgramStatus.Part));

    [Fact]
    public void Shows_both_versions_for_an_update() =>
        Assert.Equal("You have 1.0. The latest is 2.0.", ProgramsText.Detail(Item(ProgramStatus.UpdateAvailable)));

    [Fact]
    public void Says_when_an_update_has_to_come_from_the_maker() =>
        Assert.Contains("get it from the maker's website", ProgramsText.Detail(Item(ProgramStatus.UpdateAvailable) with { InstallVersion = null }));

    [Fact]
    public void Says_what_updates_a_program() => Assert.Equal("Updated by Steam.", ProgramsText.Detail(Item(ProgramStatus.UpdatesItself)));

    [Fact]
    public void Every_status_has_words_that_pass_the_wording_rules()
    {
        foreach (var status in Enum.GetValues<ProgramStatus>())
        {
            foreach (var item in new[] { Item(status), Item(status, null), Item(status, driver: true) })
            {
                Assert.True(WordingRules.Passes(ProgramsText.Detail(item)));
                Assert.NotEmpty(ProgramsText.Detail(item));
            }

            Assert.True(WordingRules.Passes(ProgramsText.Heading(status)));
            Assert.True(WordingRules.Passes(ProgramsText.Explanation(status)));
        }
    }
}
