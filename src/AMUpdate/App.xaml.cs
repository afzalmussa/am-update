using System.Windows;
using System.Windows.Threading;
using AMUpdate.Core.Configuration;
using AMUpdate.Core.Logging;
using AMUpdate.Core.Programs;
using AMUpdate.ViewModels;
using AMUpdate.Views;
using AMUpdate.Windows.Platform;
using AMUpdate.Windows.Programs;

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

        // Everything here only reads. This version doesn't install or change anything.
        var shell = new WindowsShell(_log);
        var checker = new ProgramChecker(
            [new InstalledProgramReader(new WindowsRegistryReader(), _log), new StoreAppReader(_log)],
            new WingetCatalogue(_log),
            OwnUpdaters.BuiltIn(),
            _log);
        var programs = new ProgramsViewModel(checker, shell, _log);

        var window = new MainWindow { DataContext = new MainViewModel(_log, shell, options, programs) };
        MainWindow = window;
        window.ContentRendered += async (_, _) => await programs.LoadAsync();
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
            "AM Update ran into a problem it didn't expect. Nothing on this PC was changed. " +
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
