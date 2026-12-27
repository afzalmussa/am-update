using System.IO;
using AMUpdate.Core.Configuration;
using AMUpdate.Core.Logging;
using AMUpdate.Core.Platform;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AMUpdate.ViewModels;

public sealed partial class MainViewModel(IAppLog log, IShell shell, AppOptions options, ProgramsViewModel programs, DriversViewModel drivers) : ObservableObject
{
    public const string WebsiteAddress = "https://www.amsoftware.uk";

    public string ProductName => AppInfo.ProductName;

    public string VersionText => $"Version {AppInfo.Version}";

    public bool IsDryRun { get; } = options.DryRun;

    public ProgramsViewModel Programs { get; } = programs;

    public DriversViewModel Drivers { get; } = drivers;

    [ObservableProperty]
    private int _selectedTab;

    [RelayCommand]
    private void OpenWebsite() => shell.OpenWebsite(WebsiteAddress);

    [RelayCommand]
    private void ViewLog()
    {
        log.Info("The person opened the log.");
        if (File.Exists(log.CurrentLogFile))
        {
            shell.OpenFile(log.CurrentLogFile);
        }
        else
        {
            shell.OpenFolder(log.LogDirectory);
        }
    }
}
