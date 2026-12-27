using CommunityToolkit.Mvvm.ComponentModel;

namespace AMUpdate.ViewModels;

/// <summary>Shared by the Programs and Drivers screens, because Windows can't run two installers at once.</summary>
public sealed partial class InstallTurn : ObservableObject
{
    /// <summary>True while either screen is installing something.</summary>
    [ObservableProperty]
    private bool _isTaken;
}
