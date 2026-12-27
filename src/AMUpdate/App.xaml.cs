using System.Net.Http;
using System.Windows;
using System.Windows.Threading;
using AMUpdate.Core.Configuration;
using AMUpdate.Core.Drivers;
using AMUpdate.Core.Licensing;
using AMUpdate.Core.Logging;
using AMUpdate.Core.Makers;
using AMUpdate.Core.OwnList;
using AMUpdate.Core.Programs;
using AMUpdate.Core.Updates;
using AMUpdate.Services;
using AMUpdate.ViewModels;
using AMUpdate.Views;
using AMUpdate.Windows.Drivers;
using AMUpdate.Windows.Licensing;
using AMUpdate.Windows.Makers;
using AMUpdate.Windows.Platform;
using AMUpdate.Windows.Programs;
using AMUpdate.Windows.Updates;

namespace AMUpdate;

public partial class App : Application
{
    // Two copies installing updates at once would get in each other's way, so only one is allowed.
    // "Local" keeps it per signed-in account.
    private const string SingleInstanceName = @"Local\AMSoftware.Update.SingleInstance";

    private Mutex? _singleInstance;
    private IAppLog? _log;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var options = AppOptions.Parse(e.Args);
        _log = new FileAppLog(FileAppLog.DefaultDirectory, options.DryRun);

        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;

        _singleInstance = new Mutex(initiallyOwned: true, SingleInstanceName, out var isFirstInstance);
        if (!isFirstInstance)
        {
            _log.Info("A second copy was started while AM Update was already open. Closing the second copy.");
            MessageWindow.Show(
                null,
                "AM Update is already open",
                "AM Update is already running. Look for it on the taskbar at the bottom of your screen.");
            _singleInstance.Dispose();
            _singleInstance = null;
            Shutdown();
            return;
        }

        _log.Info($"{AppInfo.ProductName} {AppInfo.Version} started on {Environment.OSVersion.VersionString} " +
                  $"from {Environment.ProcessPath}. Dry run: {(options.DryRun ? "yes, nothing will be installed" : "no")}.");
        if (options.UnknownArguments.Count > 0)
        {
            _log.Warning($"Ignored unrecognised command-line arguments: {string.Join(' ', options.UnknownArguments)}");
        }

        // Checking only reads. A program is only updated after the person clicks Update and then says yes.
        var dialogs = new DialogService();
        var http = new HttpClient();
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"AMUpdate/{AppInfo.Version}");
        IProgramUpdater updater = new ProgramUpdater(new WingetUpdater(_log), new OwnListUpdater(http, _log));
        if (options.DryRun)
        {
            updater = new DryRunUpdater(updater, _log);
        }

        var shell = new WindowsShell(_log);

        // Checking a licence sends only the key, AM Software's Polar organisation id and a random
        // label for this PC. Nothing about the PC or what's on it.
        var settings = AppSettings.LoadEmbedded();
        var polar = settings.Polar ?? new PolarSettings();
        var licence = new LicenceManager(
            new PolarLicenceService(PolarLicenceService.CreateHttpClient(polar), polar),
            new DpapiLicenceStore(AppPaths.Licence),
            _log,
            DeveloperMode.IsOn());
        _log.Info($"Licence: {licence.Current.State}.");
        dialogs.Licence = new LicenceViewModel(licence, dialogs, shell, settings);

        var registry = new WindowsRegistryReader();
        var ownList = new OnlineAppList(http, _log);
        var checker = new ProgramChecker(
            [new InstalledProgramReader(registry, _log), new StoreAppReader(_log)],
            new WingetCatalogue(_log),
            ownList,
            OwnUpdaters.BuiltIn(),
            _log);
        var programs = new ProgramsViewModel(checker, updater, dialogs, shell, _log);
        var windows = OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000) ? "Windows 11" : "Windows 10";
        var drivers = new DriversViewModel(
            new DriverChecker(
                new WindowsDeviceList(_log),
                new WindowsUpdateDrivers(_log),
                new MakerDriverFinder(PcModel.Read(registry, _log), [new DellList(http, new WindowsCabinet(), windows), new LenovoList(http, windows)], _log),
                ownList,
                _log),
            shell,
            _log);

        var viewModel = new MainViewModel(_log, shell, options, programs, drivers, licence, dialogs, settings);
        viewModel.FollowLicence();
        var window = new MainWindow { DataContext = viewModel };
        MainWindow = window;
        window.Closing += (_, args) =>
        {
            if (programs.IsUpdating && !dialogs.Confirm(UpdateText.CloseHeading, UpdateText.Close, UpdateText.CloseYes, UpdateText.CloseNo))
            {
                args.Cancel = true;
            }
        };
        window.ContentRendered += async (_, _) => await Task.WhenAll(viewModel.CheckLicenceInBackground(), programs.LoadAsync(), drivers.LoadAsync());
        window.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _log?.Info($"{AppInfo.ProductName} closed.");
        if (_singleInstance is not null)
        {
            _singleInstance.ReleaseMutex();
            _singleInstance.Dispose();
        }

        base.OnExit(e);
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        _log?.Error("Something unexpected went wrong.", e.Exception);
        e.Handled = true;
        MessageWindow.Show(
            MainWindow is { IsVisible: true } ? MainWindow : null,
            "Something went wrong",
            "AM Update ran into a problem it didn't expect. If a program was being updated, click Check again to see whether it finished. " +
            "The details have been saved in the log, which you can open with \"View log\" at the bottom of the window.");
    }

    private void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e) =>
        _log?.Error("A serious error closed the app.", e.ExceptionObject as Exception);

    private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        _log?.Error("A background task failed.", e.Exception);
        e.SetObserved();
    }
}
