using AMUpdate.Core.Logging;
using AMUpdate.Core.Pro;
using AMUpdate.Core.Updates;
using AMUpdate.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AMUpdate.ViewModels;

/// <summary>Updates everything that's ticked in one go, after asking once. Part of Pro.</summary>
public sealed partial class BatchViewModel : ObservableObject
{
    private readonly ProgramsViewModel _programs;
    private readonly DriversViewModel _drivers;
    private readonly ProTools _pro;
    private readonly InstallTurn _turn;
    private readonly IDialogService _dialogs;
    private readonly IAppLog _log;
    private CancellationTokenSource? _stop;

    public BatchViewModel(ProgramsViewModel programs, DriversViewModel drivers, ProTools pro, InstallTurn turn, IDialogService dialogs, IAppLog log)
    {
        (_programs, _drivers, _pro, _turn, _dialogs, _log) = (programs, drivers, pro, turn, dialogs, log);
        programs.Batch = this;
        drivers.Batch = this;
        programs.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(ProgramsViewModel.SlowProgram))
            {
                ShowSlow();
            }
        };
    }

    public string ProgramsText => ProText.TickedPrograms(_programs.Ticked.Count);

    public string DriversText => ProText.TickedDrivers(_drivers.Ticked.Count);

    public string EverythingText => ProText.EverythingButton(_programs.Ticked.Count, _drivers.Ticked.Count);

    /// <summary>The buttons are only there when there's something that could be ticked.</summary>
    public bool ShowPrograms => _pro.IsPro && _programs.Groups.SelectMany(g => g.Programs).Any(p => p.CanTick);

    public bool ShowDrivers => _pro.IsPro && _drivers.Groups.SelectMany(g => g.Drivers).Any(d => d.CanInstall);

    public string StopText => ProText.Stop;

    public string LeaveText => UpdateText.Leave;

    /// <summary>The way on when an installer is stuck, so it doesn't hold up the rest.</summary>
    public bool CanLeave => IsRunning && _programs.SlowProgram is not null;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StopCommand))]
    [NotifyPropertyChangedFor(nameof(CanLeave))]
    private bool _isRunning;

    /// <summary>Which one it's on, and then how it all went. Shown whichever tab is open.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    private string _statusText = "";

    public bool HasStatus => StatusText.Length > 0;

    /// <summary>Counts the ticks again.</summary>
    internal void Refresh()
    {
        OnPropertyChanged(nameof(ProgramsText));
        OnPropertyChanged(nameof(DriversText));
        OnPropertyChanged(nameof(EverythingText));
        OnPropertyChanged(nameof(ShowPrograms));
        OnPropertyChanged(nameof(ShowDrivers));
        UpdateProgramsCommand.NotifyCanExecuteChanged();
        InstallDriversCommand.NotifyCanExecuteChanged();
        UpdateEverythingCommand.NotifyCanExecuteChanged();
    }

    private bool IsFree => _pro.IsPro && !_programs.IsBusy && !_drivers.IsBusy;

    private bool CanUpdatePrograms => IsFree && _programs.Ticked.Count > 0;

    private bool CanInstallDrivers => IsFree && _drivers.Ticked.Count > 0;

    private bool CanUpdateEverything => CanUpdatePrograms || CanInstallDrivers;

    private bool CanStop => IsRunning && _stop is { IsCancellationRequested: false };

    [RelayCommand(CanExecute = nameof(CanUpdatePrograms))]
    private Task UpdateProgramsAsync() => RunAsync(_programs.Ticked, []);

    [RelayCommand(CanExecute = nameof(CanInstallDrivers))]
    private Task InstallDriversAsync() => RunAsync([], _drivers.Ticked);

    [RelayCommand(CanExecute = nameof(CanUpdateEverything))]
    private Task UpdateEverythingAsync() => RunAsync(_programs.Ticked, _drivers.Ticked);

    [RelayCommand(CanExecute = nameof(CanStop))]
    private void Stop()
    {
        _log.Info("The person asked to stop after this one.");
        _stop?.Cancel();
        StatusText = ProText.StoppingAfter;
        ShowSlow();
        StopCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand]
    private void Leave() => _programs.SlowProgram?.LeaveCommand.Execute(null);

    private void ShowSlow()
    {
        OnPropertyChanged(nameof(CanLeave));
        if (CanLeave)
        {
            StatusText = $"{StatusText} {UpdateText.Slow}";
        }
        else if (IsRunning)
        {
            StatusText = StatusText.Replace(" " + UpdateText.Slow, "", StringComparison.Ordinal);
        }
    }

    private async Task RunAsync(IReadOnlyList<ProgramViewModel> programs, IReadOnlyList<DriverViewModel> drivers)
    {
        var body = ProText.ConfirmBody([.. programs.Select(p => $"{p.Name} ({p.Item.InstallVersion})")], [.. drivers.Select(d => $"{d.Name} ({d.Item.Offer?.Version})")]);
        if (!_dialogs.Confirm(ProText.ConfirmHeading(programs.Count, drivers.Count), body, ProText.Yes, ProText.No))
        {
            _log.Info("The person chose not to update what's ticked.");
            return;
        }

        _log.Info($"Updating {programs.Count} programs and {drivers.Count} drivers in one go.");
        using var stop = _stop = new CancellationTokenSource();
        IsRunning = true;
        var total = programs.Count + drivers.Count;
        var number = 0;
        var worked = 0;
        try
        {
            // Programs first, because a driver can need a restart before anything else can be installed.
            if (programs.Count > 0)
            {
                worked += await _programs.UpdateAllAsync(programs, Starting, stop.Token);
            }

            if (drivers.Count > 0 && !stop.IsCancellationRequested)
            {
                worked += await _drivers.InstallAllAsync(drivers, Starting, stop);
            }
        }
        finally
        {
            _stop = null;
            IsRunning = false;
            var left = stop.IsCancellationRequested ? total - number : 0;
            StatusText = ProText.Finished(worked, total - left - worked, left);
            _log.Info(StatusText);
            Refresh();
        }

        void Starting(string name)
        {
            number++;
            if (!stop.IsCancellationRequested)
            {
                StatusText = ProText.Working(number, total, name);
            }
        }
    }
}
