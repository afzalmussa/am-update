using System.IO;
using AMUpdate.Core.Configuration;
using AMUpdate.Core.Licensing;
using AMUpdate.Core.Logging;
using AMUpdate.Core.Platform;
using AMUpdate.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AMUpdate.ViewModels;

public sealed partial class MainViewModel(IAppLog log, IShell shell, AppOptions options, ProgramsViewModel programs, DriversViewModel drivers, ProViewModel pro,
    LicenceManager licence, IDialogService dialogs, AppSettings settings) : ObservableObject
{
    public const string WebsiteAddress = "https://www.amsoftware.uk";

    public string ProductName => AppInfo.ProductName;

    public string VersionText => $"Version {AppInfo.Version}";

    public bool IsDryRun { get; } = options.DryRun;

    public ProgramsViewModel Programs { get; } = programs;

    public DriversViewModel Drivers { get; } = drivers;

    public ProViewModel Pro { get; } = pro;

    public BatchViewModel Batch => Pro.Batch;

    [ObservableProperty]
    private int _selectedTab;

    /// <summary>"Free version" or "Pro", shown in the header.</summary>
    public string LicenceStatusText => LicenceText.Badge(licence.Current);

    public bool IsPro => licence.Current.IsPro;

    public bool CanGetPro => !IsPro && settings.HasCheckoutUrl;

    /// <summary>Call once the window is ready, so the header follows the licence.</summary>
    public void FollowLicence() => licence.Changed += () =>
    {
        OnPropertyChanged(nameof(LicenceStatusText));
        OnPropertyChanged(nameof(IsPro));
        OnPropertyChanged(nameof(CanGetPro));
    };

    [RelayCommand]
    private void EnterLicenceKey()
    {
        log.Info("The person opened the licence window.");
        dialogs.ShowLicence();
    }

    [RelayCommand]
    private void GetPro()
    {
        if (settings is { HasCheckoutUrl: true, CheckoutUrl: { } address })
        {
            log.Info("The person opened the Pro checkout page.");
            shell.OpenWebsite(address.Trim());
        }
    }

    /// <summary>Checks the licence online if it's due (every 7 days), in the background so the window isn't held up.</summary>
    public Task CheckLicenceInBackground() => Task.Run(async () =>
    {
        try
        {
            await licence.CheckIfDueAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            log.Warning("The licence check didn't finish.", ex);
        }
    });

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
