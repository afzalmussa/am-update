using AMUpdate.Windows.Programs;

namespace AMUpdate.UI.Tests;

public sealed class WingetDescriptionTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("amupdate").FullName;

    private string FilePath => Path.Combine(_folder, WingetDescription.FileName);

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void Is_hidden_beside_the_app_during_a_check_and_gone_afterwards()
    {
        using (WingetDescription.Place(_folder, new MemoryLog()))
        {
            Assert.True(new FileInfo(FilePath).Length > 0);
            Assert.True(File.GetAttributes(FilePath).HasFlag(FileAttributes.Hidden));
        }

        Assert.False(File.Exists(FilePath));
    }

    [Fact]
    public void Leaves_a_copy_someone_else_put_there()
    {
        File.WriteAllText(FilePath, "theirs");
        WingetDescription.Place(_folder, new MemoryLog()).Dispose();

        Assert.Equal("theirs", File.ReadAllText(FilePath));
    }
}
