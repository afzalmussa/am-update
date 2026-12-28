using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Threading;
using AMUpdate.Core.Configuration;
using AMUpdate.Core.DriverInstalls;
using AMUpdate.Core.Drivers;
using AMUpdate.Core.Licensing;
using AMUpdate.Core.Logging;
using AMUpdate.Core.Makers;
using AMUpdate.Core.OwnList;
using AMUpdate.Core.Pro;
using AMUpdate.Core.Programs;
using AMUpdate.Core.Updates;
using AMUpdate.Services;
using AMUpdate.ViewModels;
using AMUpdate.Views;
using AMUpdate.Windows.Drivers;
using AMUpdate.Windows.Licensing;
using AMUpdate.Windows.Makers;
using AMUpdate.Windows.Platform;
using AMUpdate.Windows.Pro;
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
        if (options.InstallDriversFor is { } name)
        {
            InstallDrivers(name);
            return;
        }

        _log = new FileAppLog(FileAppLog.DefaultDirectory, options.DryRun);

        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;

        if (options.WeeklyCheck)
        {
            // Nothing closes the app until the check decides whether there's anything to say.
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            if (Mutex.TryOpenExisting(SingleInstanceName, out var open))
            {
                // The person can see everything in the window already.
                open.Dispose();
                _log.Info("The weekly check started while AM Update was open, so it didn't run this time.");
                Shutdown();
                return;
            }

            Start(options, _log);
            return;
        }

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

        Start(options, _log);
    }

    private void Start(AppOptions options, IAppLog log)
    {
        log.Info($"{AppInfo.ProductName} {AppInfo.Version} started on {Environment.OSVersion.VersionString} " +
                  $"from {Environment.ProcessPath}. Dry run: {(options.DryRun ? "yes, nothing will be installed" : "no")}.");
        if (options.UnknownArguments.Count > 0)
        {
            log.Warning($"Ignored unrecognised command-line arguments: {string.Join(' ', options.UnknownArguments)}");
        }

        // Checking only reads. Nothing is installed until the person clicks the button for it and then says yes.
        var dialogs = new DialogService();
        var http = new HttpClient();
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"AMUpdate/{AppInfo.Version}");
        IProgramUpdater updater = new ProgramUpdater(new WingetUpdater(log), new OwnListUpdater(http, log));
        IDriverUpdater driverUpdater = new DriverHelper(Environment.ProcessPath ?? "AMUpdate.exe", log);
        if (options.DryRun)
        {
            updater = new DryRunUpdater(updater, log);
            driverUpdater = new DryRunDriverUpdater(log);
        }

        var shell = new WindowsShell(log);

        // Checking a licence sends only the key, AM Software's Polar organisation id and a random
        // label for this PC. Nothing about the PC or what's on it.
        var settings = AppSettings.LoadEmbedded();
        var polar = settings.Polar ?? new PolarSettings();
        var licence = new LicenceManager(
            new PolarLicenceService(PolarLicenceService.CreateHttpClient(polar), polar),
            new DpapiLicenceStore(AppPaths.Licence),
            log,
            DeveloperMode.IsOn());
        log.Info($"Licence: {licence.Current.State}.");
        dialogs.Licence = new LicenceViewModel(licence, dialogs, shell, settings);

        var turn = new InstallTurn();
        var registry = new WindowsRegistryReader();
        var ownList = new OnlineAppList(http, log);
        var checker = new ProgramChecker(
            [new InstalledProgramReader(registry, log), new StoreAppReader(log)],
            new WingetCatalogue(log),
            ownList,
            OwnUpdaters.BuiltIn(),
            log);
        var windows = OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000) ? "Windows 11" : "Windows 10";
        var driverChecker = new DriverChecker(
            new WindowsDeviceList(log),
            new WindowsUpdateDrivers(log),
            new MakerDriverFinder(PcModel.Read(registry, log), [new DellList(http, new WindowsCabinet(), windows), new LenovoList(http, windows)], log),
            ownList,
            log);
        var pro = new ProTools(licence, new SkipList(AppPaths.Skipped, log), new History(AppPaths.History, log));
        if (options.WeeklyCheck)
        {
            _ = RunWeeklyCheckAsync(licence, new WeeklyCheckRun(checker, driverChecker, pro.Skips, pro.History, AppPaths.WeeklySeen, log), dialogs, log);
            return;
        }

        var programs = new ProgramsViewModel(checker, updater, dialogs, shell, log, turn, pro);
        var drivers = new DriversViewModel(driverChecker, driverUpdater, pro, dialogs, shell, log, turn);
        var batch = new BatchViewModel(programs, drivers, pro, turn, dialogs, log);
        var weekly = new WindowsWeeklyCheckSchedule(Environment.ProcessPath ?? "AMUpdate.exe", AppPaths.WeeklyCopy, WindowsWeeklyCheckSchedule.TaskName, log);
        var proTab = new ProViewModel(pro, batch, weekly, dialogs, shell, log, settings, AppPaths.HistoryPage);
        programs.Follow();
        drivers.Follow();
        proTab.Follow();

        var viewModel = new MainViewModel(log, shell, options, programs, drivers, proTab, licence, dialogs, settings);
        viewModel.FollowLicence();
        var window = new MainWindow { DataContext = viewModel };
        MainWindow = window;
        window.Closing += (_, args) =>
        {
            if (drivers.IsInstalling && !dialogs.Confirm(DriverInstallText.CloseHeading, DriverInstallText.Close, UpdateText.CloseYes, UpdateText.CloseNo))
            {
                args.Cancel = true;
                return;
            }

            if (programs.IsUpdating && !dialogs.Confirm(UpdateText.CloseHeading, UpdateText.Close, UpdateText.CloseYes, UpdateText.CloseNo))
            {
                args.Cancel = true;
                return;
            }

            programs.LetGo();
        };
        window.ContentRendered += async (_, _) => await Task.WhenAll(viewModel.CheckLicenceInBackground(), programs.LoadAsync(), drivers.LoadAsync(), proTab.LoadAsync());
        window.Show();
    }

    /// <summary>
    /// Started by Windows once a week. There's no window unless something is new, and nothing is ever installed.
    /// </summary>
    private async Task RunWeeklyCheckAsync(LicenceManager licence, WeeklyCheckRun check, IDialogService dialogs, IAppLog log)
    {
        try
        {
            try
            {
                await licence.CheckIfDueAsync();
            }
            catch (Exception ex)
            {
                log.Warning("The licence check didn't finish.", ex);
            }

            if (await Task.Run(() => check.RunAsync(licence.Current.IsPro)) is { } news &&
                dialogs.Confirm(ProText.NoticeHeading(news), ProText.NoticeBody(news), ProText.NoticeOpen, ProText.NoticeLater))
            {
                log.Info("The person opened AM Update from the weekly check's message.");
                using var _ = Process.Start(Environment.ProcessPath ?? "AMUpdate.exe");
            }
        }
        catch (Exception ex)
        {
            log.Error("The weekly check didn't finish.", ex);
        }

        Shutdown();
    }

    /// <summary>
    /// This copy was started by one whose window is open, with administrator permission, to install drivers. It has no
    /// window of its own, sends its log to the other copy and closes when it's done.
    /// </summary>
    private async void InstallDrivers(string name)
    {
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        try
        {
            await DriverHelper.RunAsync(name);
        }
        catch (Exception ex) when (ex is IOException or OperationCanceledException or UnauthorizedAccessException)
        {
            // The window has gone, so there's nobody to install for and nobody to tell.
        }

        Shutdown();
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
