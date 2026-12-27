using System.Collections.ObjectModel;
using AMUpdate.Core.DriverInstalls;
using AMUpdate.Core.Drivers;
using AMUpdate.Core.Logging;
using AMUpdate.Core.Makers;
using AMUpdate.Core.Platform;
using AMUpdate.Core.Updates;
using AMUpdate.Core.Pro;
using AMUpdate.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AMUpdate.ViewModels;

/// <summary>The Drivers screen: every device, grouped by what AM Update found out about its driver. With Pro, it also installs the newer ones.</summary>
public sealed partial class DriversViewModel(
    IDriverChecker checker, IDriverUpdater updater, ProTools pro, IDialogService dialogs, IShell shell, IAppLog log, InstallTurn turn) : ObservableObject
{
    private DriverCheckResult? _result;
    private bool _isOutOfDate;

    public const string OptionalUpdatesPage = "ms-settings:windowsupdate-optionalupdates";

    public ObservableCollection<DriverGroupViewModel> Groups { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBusy))]
    [NotifyCanExecuteChangedFor(nameof(CheckAgainCommand))]
    private bool _isChecking;

    /// <summary>True from the moment a driver is being installed until it has finished.</summary>
    [ObservableProperty]
    private bool _isInstalling;

    /// <summary>One thing at a time: Windows can't run two installers at once.</summary>
    public bool IsBusy => IsChecking || turn.IsTaken;

    partial void OnIsInstallingChanged(bool value) => turn.IsTaken = value;

    public bool IsPro => pro.IsPro;

    /// <summary>Installing everything that's ticked.</summary>
    public BatchViewModel? Batch { get; internal set; }

    internal IReadOnlyList<DriverViewModel> Ticked => [.. Groups.SelectMany(g => g.Drivers).Where(d => d is { CanInstall: true, IsTicked: true })];

    /// <summary>Shown on the free version when there's something Pro could install.</summary>
    public bool ShowProOffer => HasOffers && !IsPro;

    public string ProHeading => DriverInstallText.ProHeading;

    public string ProOffer => DriverInstallText.ProOffer;

    public string ProButton => DriverInstallText.ProButton;

    /// <summary>Call once the window is ready, so the screen follows the licence, the skip list and the Programs screen.</summary>
    public void Follow()
    {
        turn.PropertyChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(IsBusy));
            CheckAgainCommand.NotifyCanExecuteChanged();
            Batch?.Refresh();
            if (_isOutOfDate)
            {
                ShowAgain();
            }
        };
        pro.Follow(ShowAgain);
    }

    /// <summary>Lists everything again after something was skipped or Pro was switched on, unless that would hide what's happening now.</summary>
    private void ShowAgain()
    {
        OnPropertyChanged(nameof(IsPro));
        OnPropertyChanged(nameof(ShowProOffer));
        _isOutOfDate = IsBusy;
        if (_isOutOfDate == false && _result is not null)
        {
            Show(_result);
        }
    }

    private void Show(DriverCheckResult result)
    {
        // A device that's already listed keeps its tick and what it says about its last install.
        var before = Groups.SelectMany(g => g.Drivers).ToList();
        Groups.Clear();
        var shown = Shown(result);
        foreach (var group in shown.Drivers.GroupBy(d => d.Status))
        {
            Groups.Add(new DriverGroupViewModel(group.Key, group.Select(d => before.Find(b => ReferenceEquals(b.Item, d)) ?? new DriverViewModel(d, this)).ToList()));
        }

        foreach (var driver in Groups.SelectMany(g => g.Drivers))
        {
            driver.LicenceChanged();
        }

        SummaryText = DriversText.Summary(shown);
        HasOffers = shown.Count(DriverStatus.UpdateAvailable) > 0;
        Batch?.Refresh();
    }

    // Skipping is part of Pro, so without it everything is offered.
    private DriverCheckResult Shown(DriverCheckResult result) => IsPro ? pro.Skips.Apply(result) : result;

    internal void Skip(DriverViewModel driver)
    {
        log.Info($"The person skipped {driver.Item.Offer?.Title} for {driver.Name}.");
        pro.Skips.Skip(driver.Item);
    }

    [RelayCommand]
    private void OpenLicence()
    {
        log.Info("The person opened the licence window from the Drivers screen.");
        dialogs.ShowLicence();
    }

    [ObservableProperty]
    private string _summaryText = "";

    /// <summary>Something the person needs to know, such as Windows Update not answering. Empty when there's nothing.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNote))]
    private string _noteText = "";

    public bool HasNote => NoteText.Length > 0;

    /// <summary>Shown when there's something newer, because Windows can install most of it free of charge.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowProOffer))]
    private bool _hasOffers;

    /// <summary>A driver went in that needs a restart to finish.</summary>
    [ObservableProperty]
    private bool _needsRestart;

    public string RestartHeading => DriverInstallText.RestartHeading;

    public string RestartBody => DriverInstallText.RestartBody;

    public string RestartButton => DriverInstallText.RestartButton;

    public string UndoHeading => DriverInstallText.UndoHeading;

    public string UndoDriver => DriverInstallText.UndoDriver;

    public string UndoRestore => DriverInstallText.UndoRestore;

    public string UndoStuck => DriverInstallText.UndoStuck;

    public string OpenDeviceManagerText => DriverInstallText.OpenDeviceManager;

    public string OpenSystemRestoreText => DriverInstallText.OpenSystemRestore;

    /// <summary>Opens by itself when a driver has just gone in.</summary>
    [ObservableProperty]
    private bool _isUndoOpen;

    /// <summary>Which restore point to choose, once there's one.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPoint))]
    private string _pointText = "";

    public bool HasPoint => PointText.Length > 0;

    public string WhatIsADriver => DriversText.WhatIsADriver;

    public string FreeText => DriversText.FreeFromWindows;

    public string OpenOptionalUpdatesText => DriversText.OpenOptionalUpdates;

    public string MakerHeading => DriversText.MakerHeading;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMaker))]
    private string _makerText = "";

    public bool HasMaker => MakerText.Length > 0 || MakerLinks.Count > 0;

    /// <summary>The PC's maker first, then the maker of each graphics card.</summary>
    public ObservableCollection<MakerLinkViewModel> MakerLinks { get; } = [];

    private bool CanCheckAgain => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanCheckAgain))]
    private Task CheckAgainAsync() => LoadAsync();

    [RelayCommand]
    private void OpenOptionalUpdates()
    {
        log.Info("The person opened Windows' optional updates.");
        shell.OpenSettings(OptionalUpdatesPage);
    }

    [RelayCommand]
    private void OpenDeviceManager()
    {
        log.Info("The person opened Device Manager.");
        shell.OpenDeviceManager();
    }

    [RelayCommand]
    private void OpenSystemRestore()
    {
        log.Info("The person opened System Restore.");
        shell.OpenSystemRestore();
    }

    [RelayCommand]
    private void Restart()
    {
        if (dialogs.Confirm(DriverInstallText.RestartAskHeading, DriverInstallText.RestartAskBody, DriverInstallText.RestartYes, DriverInstallText.RestartNo))
        {
            log.Info("The person chose to restart the PC.");
            shell.Restart();
        }
    }

    /// <summary>Shows what will happen and installs the driver if the person says yes. Only with Pro.</summary>
    internal async Task AskAndInstallAsync(DriverViewModel driver)
    {
        if (IsBusy || !IsPro || driver.Item.Offer is not { } offer)
        {
            return;
        }

        if (!dialogs.Confirm(DriverInstallText.ConfirmHeading(driver.Item), DriverInstallText.ConfirmBody(driver.Item), DriverInstallText.Yes, DriverInstallText.No))
        {
            log.Info($"The person chose not to install a driver for {driver.Name}.");
            return;
        }

        using var stop = new CancellationTokenSource();
        await InstallAllAsync([driver], _ => { }, stop);
    }

    /// <summary>Installs drivers one at a time, after one restore point for all of them. It stops at the first that goes wrong.</summary>
    /// <param name="starting">Told the name of each device as its driver starts.</param>
    /// <returns>How many devices got their driver.</returns>
    internal async Task<int> InstallAllAsync(IReadOnlyList<DriverViewModel> drivers, Action<string> starting, CancellationTokenSource stop)
    {
        // Several devices can share a driver, and it only has to be installed once.
        var byOffer = drivers.Where(d => d.Item.Offer is not null).ToLookup(d => d.Item.Offer!.Id);
        var wanted = byOffer.Select(g => new DriverRequest(g.Key, g.First().Item.Offer!.Revision)).ToList();
        var started = new HashSet<string>();
        var worked = 0;
        var isOver = false;
        IsInstalling = true;
        try
        {
            foreach (var driver in drivers.Skip(1))
            {
                driver.Wait();
            }

            drivers[0].Start(stop);
            var run = await updater.InstallAsync(wanted, new ScreenTalk(ShowProgress, dialogs), stop.Token);
            isOver = true;
            foreach (var driver in drivers)
            {
                worked += Finish(driver, run) ? 1 : 0;
            }
        }
        catch (Exception ex)
        {
            isOver = true;
            log.Error("Installing drivers didn't finish.", ex);
            foreach (var driver in drivers)
            {
                driver.Finish(DriverInstallText.Result(DriverOutcome.LostTouch), isDone: false);
            }
        }
        finally
        {
            IsInstalling = false;
        }

        Batch?.Refresh();
        return worked;

        void ShowProgress(DriverProgress progress)
        {
            // Progress can arrive just after the result, and the result matters more.
            if (isOver)
            {
                return;
            }

            // Asking for permission and making the restore point are for all of them, so the first one shows those.
            foreach (var driver in progress.Id is { } id ? byOffer[id] : drivers.Take(1))
            {
                if (progress.Id is { } now && started.Add(now))
                {
                    starting(driver.Name);
                    if (now != drivers[0].Item.Offer?.Id)
                    {
                        drivers[0].Pause();
                    }
                }

                if (driver.IsRunning == false)
                {
                    driver.Start(stop);
                }

                driver.Show(progress.Stage);
            }
        }
    }

    /// <returns>True if the driver went in.</returns>
    private bool Finish(DriverViewModel driver, DriverRun run)
    {
        var offer = driver.Item.Offer!;
        var result = run.Results.FirstOrDefault(r => r.Id == offer.Id) ?? new DriverResult(offer.Id, DriverOutcome.LostTouch);
        log.Info($"Installing {offer.Title} for {driver.Name}: {result.Outcome}. Restore point {run.Point?.Number.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "none"}.");
        driver.Finish(DriverInstallText.Result(result.Outcome, offer.Version), result.IsInstalled);
        if (run.Point is { } point)
        {
            PointText = DriverInstallText.LastPoint(point);
        }

        if (result.IsInstalled || result.Outcome is DriverOutcome.Failed or DriverOutcome.LostTouch)
        {
            pro.History.Add(new HistoryEntry(DateTimeOffset.Now, HistoryKind.Driver, driver.Name, driver.ProgressText)
            {
                From = driver.Item.Device.DriverVersion,
                To = offer.Version,
                Point = run.Point,
            });
        }

        NeedsRestart |= result.Outcome is DriverOutcome.InstalledNeedsRestart or DriverOutcome.InstalledWithProblem or DriverOutcome.RestartFirst;
        if (result.IsInstalled)
        {
            IsUndoOpen = true;
            Groups.FirstOrDefault(g => g.Drivers.Contains(driver))?.CountAgain();
        }

        return result.IsInstalled;
    }

    private void OpenWebsite(string address)
    {
        log.Info($"The person opened {address}.");
        shell.OpenWebsite(address);
    }

    public async Task LoadAsync()
    {
        IsChecking = true;
        Groups.Clear();
        NoteText = "";
        HasOffers = false;
        MakerLinks.Clear();
        MakerText = "";
        SummaryText = DriversText.Checking;
        try
        {
            var result = _result = await checker.CheckAsync();
            Show(result);
            PointText = pro.History.LastPoint() is { } point ? DriverInstallText.LastPoint(point) : "";
            var makers = result.Drivers.Where(d => d.Device.Class == "Display").Select(d => MakerSupport.ForGraphics(d.Device.Name))
                .Prepend(result.Pc is null ? null : MakerSupport.ForPc(result.Pc))
                .OfType<MakerSupport>().Distinct();
            foreach (var maker in makers)
            {
                MakerLinks.Add(new MakerLinkViewModel(DriversText.Open(maker), () => OpenWebsite(maker.Address)));
            }

            MakerText = DriversText.Maker(result);
            OnPropertyChanged(nameof(HasMaker));
            NoteText = result.WindowsUpdateAnswered ? "" : DriversText.NoWindowsUpdate;
        }
        catch (Exception ex)
        {
            log.Error("Checking the drivers didn't finish.", ex);
            SummaryText = "";
            NoteText = DriversText.Failed;
        }
        finally
        {
            IsChecking = false;
            Batch?.Refresh();
        }
    }
}

public sealed partial class MakerLinkViewModel(string text, Action open)
{
    public string Text { get; } = text;

    [RelayCommand]
    private void Open() => open();
}

public sealed partial class DriverGroupViewModel(DriverStatus status, IReadOnlyList<DriverViewModel> drivers) : ObservableObject
{
    public DriverStatus Status { get; } = status;

    public string Title => $"{DriversText.Heading(Status)} ({Drivers.Count(d => d.IsDone == false)})";

    public string Explanation { get; } = DriversText.Explanation(status);

    public IReadOnlyList<DriverViewModel> Drivers { get; } = drivers;

    /// <summary>The groups worth looking at start open.</summary>
    [ObservableProperty]
    private bool _isOpen = status is DriverStatus.UpdateAvailable or DriverStatus.MakerHasNewer or DriverStatus.NeedsAttention;

    public void CountAgain() => OnPropertyChanged(nameof(Title));
}

public sealed partial class DriverViewModel(CheckedDriver item, DriversViewModel screen) : ObservableObject
{
    private CancellationTokenSource? _stop;

    public CheckedDriver Item { get; } = item;

    public string Name { get; } = DriversText.Name(item);

    public string Detail { get; } = DriversText.Detail(item);

    public string? Provider => Item.Device.Provider;

    public bool HasProvider => Provider is not null;

    /// <summary>What's happening to it now, or how it went. Empty until the person clicks Install.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasProgress))]
    private string _progressText = "";

    public bool HasProgress => ProgressText.Length > 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanInstall))]
    private bool _isRunning;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanInstall))]
    private bool _isDone;

    /// <summary>Until Windows starts installing, there's still time to change your mind.</summary>
    [ObservableProperty]
    private bool _canStop;

    public bool CanInstall => screen.IsPro && Item is { Status: DriverStatus.UpdateAvailable, Offer: not null } && !IsRunning && !IsDone;

    /// <summary>Says which device the button is for, because a screen reader reads each button on its own.</summary>
    public string InstallName => $"Install a driver for {Name}";

    public string StopName => $"Stop before installing a driver for {Name}";

    [RelayCommand]
    private Task InstallAsync() => screen.AskAndInstallAsync(this);

    [RelayCommand]
    private void Stop()
    {
        CanStop = false;
        ProgressText = DriverInstallText.Stopping;
        _stop?.Cancel();
    }

    /// <summary>Starts unticked, because there's no rush to change a driver that works.</summary>
    [ObservableProperty]
    private bool _isTicked;

    partial void OnIsTickedChanged(bool value) => screen.Batch?.Refresh();

    public string TickName => $"Install a driver for {Name} with the others";

    public string SkipText => ProText.SkipButton;

    public string SkipName => $"Skip the newer driver for {Name}";

    [RelayCommand]
    private void Skip() => screen.Skip(this);

    internal void LicenceChanged() => OnPropertyChanged(nameof(CanInstall));

    internal void Wait() => ProgressText = UpdateText.Waiting;

    /// <summary>Back to waiting for the answer, which comes for all of them at the end.</summary>
    internal void Pause()
    {
        CanStop = false;
        IsRunning = false;
    }

    internal void Start(CancellationTokenSource stop)
    {
        _stop = stop;
        IsRunning = true;
        Show(DriverStage.Permission);
    }

    internal void Show(DriverStage stage)
    {
        // Progress can arrive just after the result, and the result matters more.
        if (!IsRunning || (_stop is { IsCancellationRequested: true } && stage != DriverStage.Installing))
        {
            return;
        }

        ProgressText = DriverInstallText.Progress(stage);
        CanStop = stage is DriverStage.Checking or DriverStage.RestorePoint or DriverStage.Downloading;
    }

    internal void Finish(string text, bool isDone)
    {
        _stop = null;
        CanStop = false;
        IsRunning = false;
        IsDone = isDone;
        ProgressText = text;
    }
}
