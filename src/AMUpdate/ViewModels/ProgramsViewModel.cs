using System.Collections.ObjectModel;
using AMUpdate.Core.Logging;
using AMUpdate.Core.OwnList;
using AMUpdate.Core.Platform;
using AMUpdate.Core.Pro;
using AMUpdate.Core.Programs;
using AMUpdate.Core.Updates;
using AMUpdate.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AMUpdate.ViewModels;

/// <summary>The Programs screen: every installed program, grouped by what AM Update found out about it.</summary>
public sealed partial class ProgramsViewModel(IProgramChecker checker, IProgramUpdater updater, IDialogService dialogs, IShell shell, IAppLog log, InstallTurn turn, ProTools pro) : ObservableObject
{
    private CheckResult? _result;
    private bool _isOutOfDate;
    private ProgramViewModel? _running;

    public ObservableCollection<ProgramGroupViewModel> Groups { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBusy))]
    [NotifyCanExecuteChangedFor(nameof(CheckAgainCommand))]
    private bool _isChecking;

    /// <summary>True from the moment a program is being updated until it has finished.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBusy))]
    [NotifyCanExecuteChangedFor(nameof(CheckAgainCommand))]
    private bool _isUpdating;

    /// <summary>How long an installer can run, or wait for the one before it, before the person is told it may be waiting for them.</summary>
    internal TimeSpan LongWait { get; set; } = TimeSpan.FromMinutes(2);

    /// <summary>The same when it's waiting for an installer from earlier, which is more likely to be stuck.</summary>
    internal TimeSpan ShortWait { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>The program whose installer seems stuck, if there is one.</summary>
    [ObservableProperty]
    private ProgramViewModel? _slowProgram;

    [ObservableProperty]
    private string _summaryText = "";

    /// <summary>Something the person needs to know, such as winget not working. Empty when there's nothing.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNote))]
    private string _noteText = "";

    public bool HasNote => NoteText.Length > 0;

    /// <summary>One thing at a time: Windows can't run two installers at once.</summary>
    public bool IsBusy => IsChecking || turn.IsTaken;

    public bool IsPro => pro.IsPro;

    /// <summary>Updating everything that's ticked, with Pro.</summary>
    public BatchViewModel? Batch { get; internal set; }

    /// <summary>Call once the window is ready, so this screen follows the licence, the skip list and the Drivers screen.</summary>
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
        _isOutOfDate = IsBusy;
        if (_isOutOfDate == false && _result is not null)
        {
            Show(_result);
        }
    }

    private void Show(CheckResult result)
    {
        // A program that's already listed keeps its tick and what it says about its last update.
        var before = Groups.SelectMany(g => g.Programs).ToList();
        Groups.Clear();
        var shown = Shown(result);
        foreach (var group in shown.Programs.GroupBy(p => p.Status))
        {
            Groups.Add(new ProgramGroupViewModel(group.Key, group.Select(p => before.Find(b => ReferenceEquals(b.Item, p)) ?? new ProgramViewModel(p, this)).ToList(), this));
        }

        foreach (var program in Groups.SelectMany(g => g.Programs))
        {
            program.LicenceChanged();
        }

        SummaryText = ProgramsText.Summary(shown);
        Batch?.Refresh();
    }

    // Skipping is part of Pro, so without it everything is offered.
    private CheckResult Shown(CheckResult result) => IsPro ? pro.Skips.Apply(result) : result;

    internal IReadOnlyList<ProgramViewModel> Ticked => [.. Groups.SelectMany(g => g.Programs).Where(p => p is { CanTick: true, IsTicked: true })];

    internal void Skip(ProgramViewModel program)
    {
        log.Info($"The person skipped {program.Name} {program.Item.LatestVersion}.");
        pro.Skips.Skip(program.Item);
    }

    partial void OnIsUpdatingChanged(bool value) => turn.IsTaken = value;

    private bool CanCheckAgain => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanCheckAgain))]
    private Task CheckAgainAsync() => LoadAsync();

    public async Task LoadAsync()
    {
        IsChecking = true;
        Groups.Clear();
        NoteText = "";
        SummaryText = ProgramsText.Checking;
        try
        {
            _result = await checker.CheckAsync();
            Show(_result);
            NoteText = _result.WingetAnswered ? "" : ProgramsText.NoWinget;
        }
        catch (Exception ex)
        {
            log.Error("Checking the programs didn't finish.", ex);
            SummaryText = "";
            NoteText = ProgramsText.Failed;
        }
        finally
        {
            IsChecking = false;
            Batch?.Refresh();
        }
    }

    /// <summary>Looks the update up, shows what will happen, and installs it if the person says yes.</summary>
    internal async Task AskAndUpdateAsync(ProgramViewModel program)
    {
        if (IsBusy)
        {
            return;
        }

        IsUpdating = true;
        try
        {
            program.Start(UpdateText.Preparing);
            var offer = await updater.PrepareAsync(program.Item);
            program.Finish("", isDone: false);
            if (offer is null)
            {
                dialogs.ShowMessage(UpdateText.GoneHeading, UpdateText.Gone);
                return;
            }

            var terms = offer.TermsAddress is { } address ? new DialogLink(UpdateText.ReadTerms, () => OpenWebsite(address)) : null;
            if (!dialogs.Confirm(UpdateText.ConfirmHeading(offer), UpdateText.ConfirmBody(offer), UpdateText.Yes, UpdateText.No, terms))
            {
                log.Info($"The person chose not to update {program.Name}.");
                return;
            }

            await InstallAsync(program, offer);
        }
        catch (Exception ex)
        {
            log.Error($"Updating {program.Name} didn't finish.", ex);
            program.Finish(UpdateText.Result(new UpdateOffer(program.Item, ""), new UpdateResult(UpdateOutcome.Failed)), isDone: false);
        }
        finally
        {
            IsUpdating = false;
        }
    }

    /// <summary>Updates several, one after another. One that doesn't work doesn't stop the next, because they have nothing to do with each other.</summary>
    /// <param name="starting">Told the name of each one as it starts.</param>
    /// <param name="stop">Stops before the next one.</param>
    /// <returns>How many went in.</returns>
    internal async Task<int> UpdateAllAsync(IReadOnlyList<ProgramViewModel> programs, Action<string> starting, CancellationToken stop)
    {
        var worked = 0;
        IsUpdating = true;
        try
        {
            foreach (var program in programs)
            {
                program.Wait();
            }

            foreach (var program in programs)
            {
                if (stop.IsCancellationRequested)
                {
                    program.Finish("", isDone: false);
                    continue;
                }

                starting(program.Name);
                try
                {
                    program.Start(UpdateText.Preparing);
                    if (await updater.PrepareAsync(program.Item, CancellationToken.None) is { } offer)
                    {
                        worked += await InstallAsync(program, offer) ? 1 : 0;
                    }
                    else
                    {
                        program.Finish(UpdateText.GoneShort, isDone: false);
                    }
                }
                catch (Exception ex)
                {
                    log.Error($"Updating {program.Name} didn't finish.", ex);
                    program.Finish(UpdateText.Result(new UpdateOffer(program.Item, ""), new UpdateResult(UpdateOutcome.Failed)), isDone: false);
                }
            }
        }
        finally
        {
            IsUpdating = false;
        }

        return worked;
    }

    private async Task<bool> InstallAsync(ProgramViewModel program, UpdateOffer offer)
    {
        UpdateResult result;
        do
        {
            using var stop = new CancellationTokenSource();
            using var leave = new CancellationTokenSource();
            _running = program;
            program.Start(UpdateText.Progress(new UpdateProgress(UpdateStage.Waiting)), stop, leave);
            result = await updater.UpdateAsync(offer, new Progress<UpdateProgress>(program.Show), stop.Token, leave.Token);
        }
        while (result.Outcome == UpdateOutcome.WayCleared);

        _running = null;
        program.Finish(UpdateText.Result(offer, result), result.IsGood);
        if (result.Outcome != UpdateOutcome.Cancelled)
        {
            pro.History.Add(new HistoryEntry(DateTimeOffset.Now, HistoryKind.Program, program.Name, program.ProgressText) { From = program.Item.Program.Version, To = offer.Version });
        }

        if (!result.IsGood || _result is null)
        {
            return result.IsGood;
        }

        // The row stays where it is, so the person sees what happened. Only the counts change.
        var updated = program.Item with { Status = ProgramStatus.UpToDate, Program = program.Item.Program with { Version = offer.Version } };
        _result = _result with { Programs = _result.Programs.Select(p => ReferenceEquals(p, program.Item) ? updated : p).ToList() };
        SummaryText = ProgramsText.Summary(Shown(_result));
        foreach (var group in Groups)
        {
            group.CountAgain();
        }

        Batch?.Refresh();
        return true;
    }

    /// <summary>
    /// Call when the window closes. winget runs on its own, so without this it would go on waiting for a stuck installer, and
    /// nothing else could be installed the next time AM Update is opened.
    /// </summary>
    public void LetGo() => _running?.LetGo();

    internal void TakingLong(ProgramViewModel program)
    {
        log.Info($"{program.Name}: this is taking a while, so the person was offered to stop waiting.");
        SlowProgram = program;
    }

    internal void TellUs(IEnumerable<CheckedProgram> programs)
    {
        log.Info("The person opened an email about the programs that couldn't be checked.");
        if (!shell.OpenEmail(TellUsEmail.Address(programs)))
        {
            dialogs.ShowMessage(TellUsEmail.NoEmailHeading, TellUsEmail.NoEmail);
        }
    }

    internal void OpenWebsite(string address)
    {
        log.Info($"The person opened {address}.");
        shell.OpenWebsite(address);
    }
}

public sealed partial class ProgramGroupViewModel(ProgramStatus status, IReadOnlyList<ProgramViewModel> programs, ProgramsViewModel screen) : ObservableObject
{
    public ProgramStatus Status { get; } = status;

    public string Title => $"{ProgramsText.Heading(Status)} ({Programs.Count(p => p.IsDone == false)})";

    public string Explanation => ProgramsText.Explanation(Status);

    public IReadOnlyList<ProgramViewModel> Programs { get; } = programs;

    /// <summary>The groups worth looking at start open. The long, uneventful ones start closed.</summary>
    [ObservableProperty]
    private bool _isOpen = status is ProgramStatus.UpdateAvailable or ProgramStatus.VersionUnknown or ProgramStatus.CouldNotCheck;

    /// <summary>Offered under the programs nothing recognised, so they can be added to the list.</summary>
    public bool CanTellUs { get; } = TellUsEmail.Worth(programs.Select(p => p.Item)).Count > 0;

    public string TellUsText => TellUsEmail.Button;

    public string TellUsExplanation => TellUsEmail.Explanation;

    [RelayCommand]
    private void TellUs() => screen.TellUs(Programs.Select(p => p.Item));

    public void CountAgain() => OnPropertyChanged(nameof(Title));
}

public sealed partial class ProgramViewModel(CheckedProgram item, ProgramsViewModel screen) : ObservableObject
{
    private CancellationTokenSource? _stop;
    private CancellationTokenSource? _leave;
    private UpdateProgress _step = new(UpdateStage.Waiting);

    public CheckedProgram Item { get; } = item;

    public string Name => Item.Program.Name;

    public string? Publisher => Item.Program.Publisher;

    public bool HasPublisher => Publisher is not null;

    public string Detail => ProgramsText.Detail(Item);

    /// <summary>What's happening to it now, or how its update went. Empty until the person clicks Update.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasProgress))]
    private string _progressText = "";

    public bool HasProgress => ProgressText.Length > 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanUpdate))]
    [NotifyPropertyChangedFor(nameof(CanTick))]
    private bool _isRunning;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanUpdate))]
    [NotifyPropertyChangedFor(nameof(CanTick))]
    private bool _isDone;

    /// <summary>Only a download can be stopped. Stopping an installer half way can leave a program broken.</summary>
    [ObservableProperty]
    private bool _canStop;

    /// <summary>Offered when an installer has been running for a while. It isn't closed, only left to itself.</summary>
    [ObservableProperty]
    private bool _canLeave;

    /// <summary>What to do about it when it seems stuck.</summary>
    public string SlowText => _step.Behind is { } name ? UpdateText.Behind(name) : UpdateText.Slow;

    public string LeaveText => UpdateText.Leave;

    public string LeaveName => $"Stop waiting for {Name}";

    [ObservableProperty]
    private int _percent;

    [ObservableProperty]
    private bool _isPercentKnown;

    public bool CanUpdate => Item is { Status: ProgramStatus.UpdateAvailable, InstallVersion: not null } && !IsRunning && !IsDone;

    /// <summary>With Pro, each program that can be updated has a tick box and can be skipped.</summary>
    public bool CanTick => screen.IsPro && CanUpdate;

    [ObservableProperty]
    private bool _isTicked = true;

    partial void OnIsTickedChanged(bool value) => screen.Batch?.Refresh();

    public string TickName => $"Update {Name} with the others";

    public string SkipText => ProText.SkipButton;

    public string SkipName => $"Skip {Name}";

    [RelayCommand]
    private void Skip() => screen.Skip(this);

    /// <summary>Says which program the button is for, because a screen reader reads each button on its own.</summary>
    public string UpdateName => $"Update {Name}";

    public string StopName => $"Stop downloading {Name}";

    /// <summary>Only offered where the person may need to look for themselves.</summary>
    public bool HasWebsite => Item.Program.Website is not null
        && (Item.Status is ProgramStatus.CouldNotCheck or ProgramStatus.VersionUnknown || Item is { Status: ProgramStatus.UpdateAvailable, InstallVersion: null });

    public string WebsiteText => Item.Program.Website is { } address ? $"Open {WebAddress.SiteName(address)}" : "";

    /// <summary>Says which program the link is for, because a screen reader reads each link on its own.</summary>
    public string WebsiteName => $"{WebsiteText} for {Name}";

    [RelayCommand]
    private void OpenWebsite()
    {
        if (Item.Program.Website is { } address)
        {
            screen.OpenWebsite(address);
        }
    }

    [RelayCommand]
    private Task UpdateAsync() => screen.AskAndUpdateAsync(this);

    [RelayCommand]
    private void Stop()
    {
        CanStop = false;
        _stop?.Cancel();
    }

    [RelayCommand]
    private void Leave()
    {
        CanLeave = false;
        _leave?.Cancel();
    }

    internal void LicenceChanged() => OnPropertyChanged(nameof(CanTick));

    internal void Wait() => ProgressText = UpdateText.Waiting;

    internal void Start(string text, CancellationTokenSource? stop = null, CancellationTokenSource? leave = null)
    {
        (_stop, _leave, _step) = (stop, leave, new(UpdateStage.Waiting));
        IsRunning = true;
        IsPercentKnown = false;
        ProgressText = text;
        CanLeave = false;
        screen.SlowProgram = null;
        if (leave is not null)
        {
            _ = WatchAsync(leave, _step);
        }
    }

    internal void Show(UpdateProgress progress)
    {
        // Progress can arrive just after the result, and the result matters more. winget also says more than once that
        // it's waiting or installing, which mustn't replace what the person was told since.
        if (!IsRunning || progress == _step)
        {
            return;
        }

        ProgressText = UpdateText.Progress(progress);
        CanStop = progress.Stage == UpdateStage.Downloading && _stop is { IsCancellationRequested: false };
        IsPercentKnown = progress.Percent is not null;
        Percent = progress.Percent ?? 0;
        var isSameStep = progress.Stage == _step.Stage && progress.Behind == _step.Behind;
        _step = progress;
        if (isSameStep)
        {
            return;
        }

        // It has moved on, so it isn't stuck. A download shows how far it has got and has its own Stop button.
        CanLeave = false;
        screen.SlowProgram = null;
        if (progress.Stage != UpdateStage.Downloading && _leave is { } leave)
        {
            _ = WatchAsync(leave, progress);
        }
    }

    /// <summary>winget can also wait before the download, for an installer it's still busy with.</summary>
    private async Task WatchAsync(CancellationTokenSource leave, UpdateProgress step)
    {
        await Task.Delay(step.Behind is null ? screen.LongWait : screen.ShortWait);
        if (IsRunning && leave == _leave && step == _step && !leave.IsCancellationRequested)
        {
            ProgressText = SlowText;
            CanLeave = true;
            screen.TakingLong(this);
        }
    }

    /// <summary>Stops a download, or leaves an installer that's running to itself.</summary>
    internal void LetGo() => (_step.Stage == UpdateStage.Installing ? _leave : _stop)?.Cancel();

    internal void Finish(string text, bool isDone)
    {
        (_stop, _leave) = (null, null);
        CanStop = false;
        CanLeave = false;
        screen.SlowProgram = null;
        IsRunning = false;
        IsDone = isDone;
        ProgressText = text;
    }
}
