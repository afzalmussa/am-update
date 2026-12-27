using System.Collections.ObjectModel;
using AMUpdate.Core.Logging;
using AMUpdate.Core.Platform;
using AMUpdate.Core.Programs;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AMUpdate.ViewModels;

/// <summary>The Programs screen: every installed program, grouped by what AM Update found out about it.</summary>
public sealed partial class ProgramsViewModel(IProgramChecker checker, IShell shell, IAppLog log) : ObservableObject
{
    public ObservableCollection<ProgramGroupViewModel> Groups { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CheckAgainCommand))]
    private bool _isChecking;

    [ObservableProperty]
    private string _summaryText = "";

    /// <summary>Something the person needs to know, such as winget not working. Empty when there's nothing.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNote))]
    private string _noteText = "";

    public bool HasNote => NoteText.Length > 0;

    private bool CanCheckAgain => !IsChecking;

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
            var result = await checker.CheckAsync();
            foreach (var group in result.Programs.GroupBy(p => p.Status))
            {
                Groups.Add(new ProgramGroupViewModel(group.Key, group.Select(p => new ProgramViewModel(p, OpenWebsite)).ToList()));
            }

            SummaryText = ProgramsText.Summary(result);
            NoteText = result.WingetAnswered ? "" : ProgramsText.NoWinget;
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
        }
    }

    private void OpenWebsite(string address)
    {
        log.Info($"The person opened {address}.");
        shell.OpenWebsite(address);
    }
}

public sealed partial class ProgramGroupViewModel(ProgramStatus status, IReadOnlyList<ProgramViewModel> programs) : ObservableObject
{
    public ProgramStatus Status { get; } = status;

    public string Title => $"{ProgramsText.Heading(Status)} ({Programs.Count})";

    public string Explanation => ProgramsText.Explanation(Status);

    public IReadOnlyList<ProgramViewModel> Programs { get; } = programs;

    /// <summary>The groups worth looking at start open. The long, uneventful ones start closed.</summary>
    [ObservableProperty]
    private bool _isOpen = status is ProgramStatus.UpdateAvailable or ProgramStatus.VersionUnknown or ProgramStatus.CouldNotCheck;
}

public sealed partial class ProgramViewModel(CheckedProgram item, Action<string> openWebsite) : ObservableObject
{
    public string Name => item.Program.Name;

    public string? Publisher => item.Program.Publisher;

    public bool HasPublisher => Publisher is not null;

    public string Detail => ProgramsText.Detail(item);

    /// <summary>Only offered where the person may need to look for themselves.</summary>
    public bool HasWebsite => item.Program.Website is not null && (item.Status is ProgramStatus.CouldNotCheck or ProgramStatus.VersionUnknown);

    public string WebsiteText => item.Program.Website is { } address ? $"Open {WebAddress.SiteName(address)}" : "";

    /// <summary>Says which program the link is for, because a screen reader reads each link on its own.</summary>
    public string WebsiteName => $"{WebsiteText} for {Name}";

    [RelayCommand]
    private void OpenWebsite()
    {
        if (item.Program.Website is { } address)
        {
            openWebsite(address);
        }
    }
}
