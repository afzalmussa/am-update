using System.Collections.ObjectModel;
using System.IO;
using AMUpdate.Core.Configuration;
using AMUpdate.Core.Licensing;
using AMUpdate.Core.Logging;
using AMUpdate.Core.Platform;
using AMUpdate.Core.Pro;
using AMUpdate.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AMUpdate.ViewModels;

/// <summary>The Pro tab. Without Pro it says what Pro adds. With it, it holds the weekly check, the skip list and the history.</summary>
/// <param name="pagePath">Where the page to print is written.</param>
public sealed partial class ProViewModel(ProTools pro, BatchViewModel batch, IWeeklyCheckSchedule weekly, IDialogService dialogs, IShell shell, IAppLog log, AppSettings settings, string pagePath)
    : ObservableObject
{
    /// <summary>How much of the history is on the screen. The printed page has all of it.</summary>
    public const int Shown = 25;

    public BatchViewModel Batch { get; } = batch;

    public bool IsPro => pro.IsPro;

    public bool IsFree => !IsPro;

    public bool CanBuy => IsFree && settings.HasCheckoutUrl;

    public string FreeHeading => ProText.FreeHeading;

    public string FreeIntro => ProText.FreeIntro;

    public IReadOnlyList<string> FreeList => ProText.FreeList;

    public string EverythingHeading => ProText.EverythingHeading;

    public string EverythingIntro => ProText.EverythingIntro;

    public string WeeklyHeading => ProText.WeeklyHeading;

    public string WeeklyIntro => ProText.WeeklyIntro;

    public string WeeklySwitch => ProText.WeeklySwitch;

    public string SkipHeading => ProText.SkipListHeading;

    public string SkipEmpty => ProText.SkipListEmpty;

    public string HistoryHeading => ProText.HistoryHeading;

    public string HistoryEmpty => ProText.HistoryEmpty;

    public string PrintText => ProText.HistoryPrint;

    [ObservableProperty]
    private bool _isWeeklyOn;

    [ObservableProperty]
    private string _weeklyStatus = "";

    public ObservableCollection<SkippedViewModel> Skipped { get; } = [];

    public bool HasSkipped => Skipped.Count > 0;

    public ObservableCollection<HistoryRowViewModel> History { get; } = [];

    public bool HasHistory => History.Count > 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMore))]
    private string _moreText = "";

    public bool HasMore => MoreText.Length > 0;

    /// <summary>Call once the window is ready, so the tab follows the licence, the skip list and the history.</summary>
    public void Follow() => pro.Follow(ShowAgain, alsoHistory: true);

    public async Task LoadAsync()
    {
        ShowAgain();
        ShowWeekly(await Task.Run(() =>
        {
            weekly.KeepUpToDate();
            return weekly.Read();
        }));
    }

    private void ShowAgain()
    {
        OnPropertyChanged(nameof(IsPro));
        OnPropertyChanged(nameof(IsFree));
        OnPropertyChanged(nameof(CanBuy));

        // Changed in place when it's the same list, so ticking a box in it doesn't lose the person's place.
        var skipped = pro.Skips.Items;
        if (Skipped.Select(s => s.Item.Key).SequenceEqual(skipped.Select(i => i.Key)))
        {
            foreach (var (row, item) in Skipped.Zip(skipped))
            {
                row.Item = item;
            }
        }
        else
        {
            Skipped.Clear();
            foreach (var item in skipped)
            {
                Skipped.Add(new SkippedViewModel(item, pro.Skips));
            }
        }

        OnPropertyChanged(nameof(HasSkipped));

        var history = pro.History.Read();
        History.Clear();
        foreach (var entry in history.Take(Shown))
        {
            History.Add(new HistoryRowViewModel(entry));
        }

        OnPropertyChanged(nameof(HasHistory));
        PrintCommand.NotifyCanExecuteChanged();
        MoreText = history.Count > Shown ? ProText.HistoryMore(history.Count - Shown) : "";

        // Once Pro has been taken off this PC, the weekly check has nothing to do.
        if (IsWeeklyOn && pro.Licence.Current.State == LicenceState.Free && !ToggleWeeklyCommand.IsRunning)
        {
            ToggleWeeklyCommand.Execute(null);
        }
    }

    private void ShowWeekly(WeeklyCheckStatus status)
    {
        IsWeeklyOn = status.IsOn;
        WeeklyStatus = ProText.WeeklyStatus(status);

        // Clicking the switch moves it, so this puts it back if Windows didn't accept the change.
        OnPropertyChanged(nameof(IsWeeklyOn));
    }

    [RelayCommand]
    private async Task ToggleWeeklyAsync()
    {
        var turnOn = !IsWeeklyOn;
        log.Info($"Switching the weekly check {(turnOn ? "on" : "off")}.");
        var (worked, status) = await Task.Run(() => (turnOn ? weekly.TurnOn() : weekly.TurnOff(), weekly.Read()));
        ShowWeekly(status);
        if (worked == false)
        {
            dialogs.ShowMessage(ProText.WeeklyFailedHeading, ProText.WeeklyFailed);
        }
    }

    [RelayCommand(CanExecute = nameof(HasHistory))]
    private void Print()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(pagePath) ?? ".");
            File.WriteAllText(pagePath, HistoryPage.Build(pro.History.Read(), Environment.MachineName, DateTimeOffset.Now));
            log.Info("The person opened the history to print it.");
            shell.OpenFile(pagePath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log.Error("The page to print couldn't be made.", ex);
            dialogs.ShowMessage(ProText.PrintFailedHeading, ProText.PrintFailed);
        }
    }

    [RelayCommand]
    private void EnterLicenceKey() => dialogs.ShowLicence();

    [RelayCommand]
    private void GetPro()
    {
        if (settings is { HasCheckoutUrl: true, CheckoutUrl: { } address })
        {
            log.Info("The person opened the Pro checkout page.");
            shell.OpenWebsite(address.Trim());
        }
    }
}

public sealed partial class SkippedViewModel(SkippedItem item, SkipList skips) : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Detail))]
    [NotifyPropertyChangedFor(nameof(EveryVersion))]
    private SkippedItem _item = item;

    public string Name => Item.Name;

    public string Detail => ProText.Skipping(Item);

    public string EveryText => ProText.SkipEvery;

    /// <summary>Says which one the box is for, because a screen reader reads each on its own.</summary>
    public string EveryName => $"{ProText.SkipEvery}, {Name}";

    public string RemoveText => ProText.SkipRemove;

    public string RemoveName => $"Offer {Name} again";

    public bool EveryVersion
    {
        get => Item.EveryVersion;
        set => skips.SetEveryVersion(Item.Key, value);
    }

    [RelayCommand]
    private void Remove() => skips.Remove(Item.Key);
}

public sealed class HistoryRowViewModel(HistoryEntry entry)
{
    public string When { get; } = ProText.When(entry.When);

    public string Name => entry.Name;

    public string Versions { get; } = ProText.Versions(entry);

    public bool HasVersions => Versions.Length > 0;

    public string Result => entry.Result;
}
