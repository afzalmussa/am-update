using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AMUpdate.Core.Configuration;
using AMUpdate.Core.DriverInstalls;
using AMUpdate.Core.Licensing;
using AMUpdate.Core.Updates;
using AMUpdate.ViewModels;
using AMUpdate.Views;

namespace AMUpdate.UI.Tests;

/// <summary>
/// Loads each window the way the app does. A missing style, broken binding source or bad
/// image path in the XAML throws here instead of on a customer's PC.
/// </summary>
public class WindowSmokeTests
{
    [Theory]
    [InlineData(1040, 760)]
    [InlineData(720, 480)]
    public async Task Main_window_lists_the_programs(int width, int height)
    {
        await WpfHost.RunAsync(async () =>
        {
            var programs = new ProgramsViewModel(new FakeChecker(), new FakeUpdater(), new FakeDialogs(), new FakeShell(), new MemoryLog(), new InstallTurn());
            await programs.LoadAsync();
            var content = Show(new MainWindow { DataContext = Screen(programs, AppOptions.Default) }, width, height);

            var texts = FindAll<TextBlock>(content).Select(t => t.Text).ToList();
            Assert.Contains("VLC media player", texts);
            Assert.Contains("You have 3.0.20. The latest is 3.0.21.", texts);
            Assert.Contains("Up to date (1)", texts);
            Assert.All(FindAll<Expander>(content), e => Assert.True(e.ActualWidth <= width));
            SavePicture(content, $"programs-{width}", width, height);
        });
    }

    [Fact]
    public async Task Main_window_loads_while_checking()
    {
        await WpfHost.RunAsync(async () =>
        {
            var checker = new FakeChecker { Gate = new TaskCompletionSource() };
            var programs = new ProgramsViewModel(checker, new FakeUpdater(), new FakeDialogs(), new FakeShell(), new MemoryLog(), new InstallTurn());
            var loading = programs.LoadAsync();
            var content = Show(new MainWindow { DataContext = Screen(programs, new AppOptions(true, [])) }, 1040, 760);

            Assert.Contains(FindAll<ProgressBar>(content), b => b.IsIndeterminate);
            Assert.Contains(FindAll<TextBlock>(content), t => t.Text.StartsWith("Test mode is on", StringComparison.Ordinal) && t.ActualHeight > 0);
            SavePicture(content, "checking", 1040, 760);
            checker.Gate.SetResult();
            await loading;
        });
    }

    [Fact]
    public async Task Main_window_shows_an_update_running()
    {
        await WpfHost.RunAsync(async () =>
        {
            var updater = new FakeUpdater { Gate = new TaskCompletionSource() };
            var programs = new ProgramsViewModel(new FakeChecker(), updater, new FakeDialogs(), new FakeShell(), new MemoryLog(), new InstallTurn());
            await programs.LoadAsync();
            var updating = programs.Groups[0].Programs[1].UpdateCommand.ExecuteAsync(null);
            await Task.Delay(50);
            var content = Show(new MainWindow { DataContext = Screen(programs, AppOptions.Default) }, 1040, 760);

            Assert.Contains(FindAll<TextBlock>(content), t => t.Text == "Downloading, 40% done." && t.ActualHeight > 0);
            Assert.Contains(FindAll<Button>(content), b => b.Content is "Stop" && b.ActualHeight > 0);
            Assert.All(FindAll<Button>(content).Where(b => b.Content is "Update"), b => Assert.False(b.IsEnabled));
            SavePicture(content, "updating", 1040, 760);
            updater.Gate.SetResult();
            await updating;
        });
    }

    [Fact]
    public async Task Main_window_lists_the_drivers()
    {
        await WpfHost.RunAsync(async () =>
        {
            var programs = new ProgramsViewModel(new FakeChecker(), new FakeUpdater(), new FakeDialogs(), new FakeShell(), new MemoryLog(), new InstallTurn());
            var screen = Screen(programs, AppOptions.Default);
            await screen.Drivers.LoadAsync();
            screen.SelectedTab = 1;
            var content = Show(new MainWindow { DataContext = screen }, 1040, 1100);

            var texts = FindAll<TextBlock>(content).Select(t => t.Text).ToList();
            Assert.Contains("Newer driver available (2)", texts);
            Assert.Contains("Realtek High Definition Audio", texts);
            Assert.Contains(FindAll<Button>(content), b => b.Content is "Open optional updates" && b.ActualHeight > 0);
            SavePicture(content, "drivers", 1040, 1100);
        });
    }

    [Fact]
    public async Task Main_window_shows_Pro_installing_a_driver()
    {
        await WpfHost.RunAsync(async () =>
        {
            var programs = new ProgramsViewModel(new FakeChecker(), new FakeUpdater(), new FakeDialogs(), new FakeShell(), new MemoryLog(), new InstallTurn());
            var updater = new FakeDriverUpdater { Outcome = DriverOutcome.InstalledNeedsRestart };
            var screen = Screen(programs, AppOptions.Default, pro: true, updater);
            await screen.Drivers.LoadAsync();
            screen.SelectedTab = 1;
            var drivers = screen.Drivers.Groups[0].Drivers;
            await drivers[0].InstallCommand.ExecuteAsync(null);
            updater.Gate = new TaskCompletionSource();
            var installing = drivers[1].InstallCommand.ExecuteAsync(null);
            await Task.Delay(50);
            var content = Show(new MainWindow { DataContext = screen }, 1040, 2300);

            Assert.Contains(FindAll<Button>(content), b => b.Content is "Restart now" && b.ActualHeight > 0);
            Assert.Contains(FindAll<Button>(content), b => b.Content is "Open System Restore" && b.ActualHeight > 0);
            Assert.Contains(FindAll<Button>(content), b => b.Content is "Stop" && b.ActualHeight > 0);
            SavePicture(content, "drivers-pro", 1040, 2300);
            updater.Gate.SetResult();
            await installing;
        });
    }

    [Fact]
    public void Driver_questions_load() =>
        WpfHost.Run(() =>
        {
            var driver = Samples.Drivers[0];
            var content = Show(new ChoiceWindow(new Choice(DriverInstallText.ConfirmHeading(driver), DriverInstallText.ConfirmBody(driver), DriverInstallText.No, DriverInstallText.Yes)), 580, 480);
            SavePicture(content, "driver-question", 580, 480);
            content = Show(new ChoiceWindow(new Choice(DriverInstallText.SwitchOnHeading, DriverInstallText.SwitchOnBody, DriverInstallText.SwitchOnNo, DriverInstallText.SwitchOnYes)), 580, 480);
            SavePicture(content, "protection-question", 580, 480);
        });

    private static MainViewModel Screen(ProgramsViewModel programs, AppOptions options, bool pro = false, FakeDriverUpdater? updater = null) =>
        new(new MemoryLog(), new FakeShell(), options, programs, new DriversViewModel(new FakeDriverChecker(), updater ?? new FakeDriverUpdater(), Licence(pro), new FakeDialogs(), new FakeShell(), new MemoryLog(), new InstallTurn()),
            Licence(pro), new FakeDialogs(), Buyable);

    private static readonly AppSettings Buyable = new() { CheckoutUrl = "https://example.com/buy" };

    private static LicenceManager Licence(bool pro = false) => new(new ScriptedLicenceService(), new MemoryStore(), new MemoryLog(), pro);

    [Fact]
    public void Licence_window_loads() =>
        WpfHost.Run(() =>
        {
            var model = new LicenceViewModel(Licence(), new FakeDialogs(), new FakeShell(), Buyable);
            var content = Show(new LicenceWindow { DataContext = model }, 600, 700);
            Assert.Contains(FindAll<Button>(content), b => b.Content is "Get AM Update Pro" && b.ActualHeight > 0);
            SavePicture(content, "licence", 600, 700);
        });

    [Fact]
    public void Question_window_loads() =>
        WpfHost.Run(() =>
        {
            var offer = new UpdateOffer(Samples.Programs[1], "3.0.21");
            var content = Show(new ChoiceWindow(new Choice(UpdateText.ConfirmHeading(offer), UpdateText.ConfirmBody(offer), UpdateText.No, UpdateText.Yes, UpdateText.ReadTerms, () => { })), 580, 480);
            Assert.Equal(3, FindAll<Button>(content).Count(b => b.ActualHeight > 0));
            SavePicture(content, "question", 580, 480);
        });

    [Fact]
    public void Message_window_loads() =>
        WpfHost.Run(() => Assert.Contains(FindAll<TextBlock>(Show(new MessageWindow("Heading", "Message"), 520, 300)), t => t.Text == "Message"));

    // A window that isn't on screen has no template of its own, so work with its content.
    private static FrameworkElement Show(Window window, int width, int height)
    {
        var content = (FrameworkElement)window.Content;
        content.Measure(new Size(width, height));
        content.Arrange(new Rect(0, 0, width, height));
        content.UpdateLayout();
        return content;
    }

    /// <summary>Set AMUPDATE_PICTURES to a folder to keep a picture of each screen, for checking how it looks.</summary>
    private static void SavePicture(FrameworkElement content, string name, int width, int height)
    {
        if (Environment.GetEnvironmentVariable("AMUPDATE_PICTURES") is not { Length: > 0 } folder)
        {
            return;
        }

        var visual = new DrawingVisual();
        using (var drawing = visual.RenderOpen())
        {
            var area = new Rect(0, 0, width, height);
            drawing.DrawRectangle((Brush)Application.Current.FindResource("LightBrush"), null, area);
            drawing.DrawRectangle(new VisualBrush(content) { Stretch = Stretch.None }, null, area);
        }

        var picture = new RenderTargetBitmap(width * 2, height * 2, 192, 192, PixelFormats.Pbgra32);
        picture.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(picture));
        Directory.CreateDirectory(folder);
        using var file = File.Create(Path.Combine(folder, name + ".png"));
        encoder.Save(file);
    }

    private static IEnumerable<T> FindAll<T>(DependencyObject parent)
        where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T match)
            {
                yield return match;
            }

            foreach (var nested in FindAll<T>(child))
            {
                yield return nested;
            }
        }
    }
}
