using AMUpdate.Core.Programs;

namespace AMUpdate.Tests.Programs;

public class VersionOrderTests
{
    [Theory]
    [InlineData("3.0.9", "3.0.21", -1)]
    [InlineData("146.0", "146.0.0", 0)]
    [InlineData("25.8.4.2", "25.8.4", 1)]
    [InlineData("v2.0", "2.0", 0)]
    [InlineData("32.0.15.6636", "32.0.15.6614", 1)]
    [InlineData("2.0-beta1", "2.0", null)]
    [InlineData("", "2.0", null)]
    [InlineData(null, "2.0", null)]
    public void Compares_number_by_number(string? first, string? second, int? expected) =>
        Assert.Equal(expected, VersionOrder.Compare(first, second) is { } order ? Math.Sign(order) : null);
}
