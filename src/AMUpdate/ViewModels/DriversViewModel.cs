using System.Collections.ObjectModel;
using AMUpdate.Core.Drivers;
using AMUpdate.Core.Logging;
using AMUpdate.Core.Platform;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AMUpdate.ViewModels;

/// <summary>The Drivers screen: every device, grouped by what AM Update found out about its driver. Only reads.</summary>
public sealed partial class DriversViewModel(IDriverChecker checker, IShell shell, IAppLog log) : ObservableObject
{
    public const string OptionalUpdatesPage = "ms-settings:windowsupdate-optionalupdates";

    public ObservableCollection<DriverGroupViewModel> Groups { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CheckAgainCommand))]
    private bool _isChecking;

    [ObservableProperty]
    private string _summaryText = "";

    /// <summary>Something the person needs to know, such as Windows Update not answering. Empty when there's nothing.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNote))]
    private string _noteText = "";

    public bool HasNote => NoteText.Length > 0;

    /// <summary>Shown when there's something newer, because Windows can install most of it free of charge.</summary>
    [ObservableProperty]
    private bool _hasOffers;

    public string WhatIsADriver => DriversText.WhatIsADriver;

    public string FreeText => DriversText.FreeFromWindows;

    public string OpenOptionalUpdatesText => DriversText.OpenOptionalUpdates;

    private bool CanCheckAgain => !IsChecking;

    [RelayCommand(CanExecute = nameof(CanCheckAgain))]
    private Task CheckAgainAsync() => LoadAsync();

    [RelayCommand]
    private void OpenOptionalUpdates()
    {
        log.Info("The person opened Windows' optional updates.");
        shell.OpenSettings(OptionalUpdatesPage);
    }

    public async Task LoadAsync()
    {
        IsChecking = true;
        Groups.Clear();
        NoteText = "";
        HasOffers = false;
        SummaryText = DriversText.Checking;
        try
        {
            var result = await checker.CheckAsync();
            foreach (var group in result.Drivers.GroupBy(d => d.Status))
            {
                Groups.Add(new DriverGroupViewModel(group.Key, group.Select(d => new DriverViewModel(d)).ToList()));
            }

            SummaryText = DriversText.Summary(result);
            NoteText = result.WindowsUpdateAnswered ? "" : DriversText.NoWindowsUpdate;
            HasOffers = result.Count(DriverStatus.UpdateAvailable) > 0;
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
        }
    }
}

public sealed partial class DriverGroupViewModel(DriverStatus status, IReadOnlyList<DriverViewModel> drivers) : ObservableObject
{
    public DriverStatus Status { get; } = status;

    public string Title { get; } = $"{DriversText.Heading(status)} ({drivers.Count})";

    public string Explanation { get; } = DriversText.Explanation(status);

    public IReadOnlyList<DriverViewModel> Drivers { get; } = drivers;

    /// <summary>The groups worth looking at start open.</summary>
    [ObservableProperty]
    private bool _isOpen = status is DriverStatus.UpdateAvailable or DriverStatus.NeedsAttention;
}

public sealed class DriverViewModel(CheckedDriver item)
{
    public CheckedDriver Item { get; } = item;

    public string Name { get; } = DriversText.Name(item);

    public string Detail { get; } = DriversText.Detail(item);

    public string? Provider => Item.Device.Provider;

    public bool HasProvider => Provider is not null;
}
