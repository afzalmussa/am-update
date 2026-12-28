using AMUpdate.Core.Programs;

namespace AMUpdate.Tests.Programs;

public class OwnUpdatersTests
{
    private static readonly OwnUpdaters BuiltIn = OwnUpdaters.BuiltIn();

    [Theory]
    [InlineData("Stardew Valley", "ConcernedApe", "Steam App 413150", "Steam")]
    [InlineData("Microsoft 365 - en-gb", "Microsoft Corporation", "O365HomePremRetail - en-gb", "Microsoft 365")]
    [InlineData("Adobe Photoshop 2026", "Adobe Inc.", "PHSP_27_0", "Adobe Creative Cloud")]
    [InlineData("Android Studio", "Google LLC", "Android Studio", "its own Help menu, under Check for Updates")]
    [InlineData("Diablo IV", "Blizzard Entertainment", "Diablo IV", "Battle.net")]
    public void Knows_what_updates_common_programs(string name, string publisher, string key, string expected) =>
        Assert.Equal(expected, BuiltIn.For(new InstalledProgram(name, publisher, "1.0") { Keys = [key] }));

    [Theory]
    [InlineData("Steam", "Valve Corporation", "Steam")]
    [InlineData("Adobe Acrobat (64-bit)", "Adobe", "{AC76BA86-1033-FFFF-7760-BC15014EA700}")]
    [InlineData("Microsoft Edge", "Microsoft Corporation", "Microsoft Edge")]
    [InlineData("A program with no publisher", null, "abc")]
    public void Leaves_other_programs_to_be_checked(string name, string? publisher, string key) =>
        Assert.Null(BuiltIn.For(new InstalledProgram(name, publisher, "1.0") { Keys = [key] }));

    [Fact]
    public void Store_apps_are_updated_by_the_Store() =>
        Assert.Equal("the Microsoft Store", BuiltIn.For(new InstalledProgram("Spotify", "Spotify AB", "1.0") { Source = ProgramSource.MicrosoftStore }));

    [Fact]
    public void Every_line_of_the_list_can_match_something()
    {
        Assert.NotEmpty(BuiltIn.All);
        Assert.All(BuiltIn.All, u =>
        {
            Assert.False(string.IsNullOrWhiteSpace(u.Updater));
            var rules = u.KeyStarts.Concat(u.NameStarts).Concat(u.Publishers).ToList();
            Assert.NotEmpty(rules);
            // An empty rule would match every program on the PC.
            Assert.DoesNotContain(rules, string.IsNullOrWhiteSpace);
        });
        Assert.NotEmpty(BuiltIn.Parts);
        Assert.DoesNotContain(BuiltIn.Parts, string.IsNullOrWhiteSpace);
    }
}
