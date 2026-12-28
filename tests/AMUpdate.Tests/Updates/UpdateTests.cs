using AMUpdate.Core.Programs;
using AMUpdate.Core.Updates;
using AMUpdate.Core.Wording;
using AMUpdate.Tests.Support;

namespace AMUpdate.Tests.Updates;

public class UpdateTests
{
    private static readonly CheckedProgram Vlc = new(new InstalledProgram("VLC media player", "VideoLAN", "3.0.20"), ProgramStatus.UpdateAvailable)
    {
        LatestVersion = "3.0.21",
        InstallVersion = "3.0.21",
        WingetId = "VideoLAN.VLC",
    };

    [Theory]
    [InlineData(0, UpdateOutcome.Updated)]
    [InlineData(unchecked((int)0x8A150109), UpdateOutcome.UpdatedNeedsRestart)]
    [InlineData(unchecked((int)0x8A15010A), UpdateOutcome.RestartFirst)]
    [InlineData(unchecked((int)0x8A150011), UpdateOutcome.WrongFile)]
    [InlineData(unchecked((int)0x8A150101), UpdateOutcome.InUse)]
    [InlineData(unchecked((int)0x8A15010C), UpdateOutcome.Cancelled)]
    [InlineData(unchecked((int)0x800704C7), UpdateOutcome.Cancelled)]
    [InlineData(unchecked((int)0x80072EE7), UpdateOutcome.NoInternet)]
    [InlineData(-1, UpdateOutcome.Failed)]
    public void Knows_wingets_codes(int code, UpdateOutcome expected) => Assert.Equal(expected, InstallCodes.FromWinget(code));

    [Theory]
    [InlineData(0, UpdateOutcome.Updated)]
    [InlineData(3010, UpdateOutcome.UpdatedNeedsRestart)]
    [InlineData(1602, UpdateOutcome.Cancelled)]
    [InlineData(1618, UpdateOutcome.Busy)]
    [InlineData(1603, UpdateOutcome.Failed)]
    public void Knows_the_usual_installer_codes(uint code, UpdateOutcome expected) => Assert.Equal(expected, InstallCodes.FromInstaller(code));

    [Fact]
    public void Every_result_has_words_and_a_failure_never_sounds_like_success()
    {
        Assert.True(WordingRules.Passes(UpdateText.Behind("qBittorrent")));
        Assert.True(WordingRules.Passes(UpdateText.Slow));
        var offer = new UpdateOffer(Vlc, "3.0.21");
        foreach (var result in Enum.GetValues<UpdateOutcome>().Select(o => new UpdateResult(o)))
        {
            var text = UpdateText.Result(offer, result);
            Assert.True(WordingRules.Passes(text), text);
            // Nobody knows how an installer that was left turned out, so its words claim neither.
            var start = result.Outcome == UpdateOutcome.LeftRunning ? "AM Update stopped waiting" : "Not updated";
            Assert.Equal(!result.IsGood, text.StartsWith(start, StringComparison.Ordinal));
        }
    }

    [Fact]
    public void The_question_says_what_will_be_installed_and_what_is_there_now()
    {
        var text = UpdateText.ConfirmBody(new UpdateOffer(Vlc, "3.0.21"));

        Assert.Contains("download version 3.0.21", text);
        Assert.Contains("You have 3.0.20.", text);
        Assert.DoesNotContain("There's also", text);
        Assert.True(WordingRules.Passes(text));
    }

    [Fact]
    public void The_question_is_honest_when_it_is_not_the_newest_version() =>
        Assert.Contains("There's also 4.0", UpdateText.ConfirmBody(new UpdateOffer(Vlc with { LatestVersion = "4.0" }, "3.0.21")));

    [Fact]
    public async Task Test_mode_installs_nothing()
    {
        var real = new NeverInstalls();
        var result = await new DryRunUpdater(real, new MemoryLog()).UpdateAsync(new UpdateOffer(Vlc, "3.0.21"), new Progress<UpdateProgress>());

        Assert.True(result.IsGood);
    }

    private sealed class NeverInstalls : IProgramUpdater
    {
        public Task<UpdateOffer?> PrepareAsync(CheckedProgram program, CancellationToken cancellationToken = default) => Task.FromResult<UpdateOffer?>(null);

        public Task<UpdateResult> UpdateAsync(UpdateOffer offer, IProgress<UpdateProgress> progress, CancellationToken cancellationToken = default, CancellationToken leave = default) =>
            throw new InvalidOperationException("Test mode tried to install something.");
    }
}
