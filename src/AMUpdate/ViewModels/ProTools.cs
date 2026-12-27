using AMUpdate.Core.Licensing;
using AMUpdate.Core.Pro;

namespace AMUpdate.ViewModels;

/// <summary>What the screens share for Pro: the licence, the skip list and the history.</summary>
public sealed record ProTools(LicenceManager Licence, SkipList Skips, History History)
{
    public bool IsPro => Licence.Current.IsPro;

    /// <summary>Calls back on the window's own thread when the licence or the skip list changes, whichever thread that was on.</summary>
    /// <param name="alsoHistory">Call back when something is added to the history too.</param>
    public void Follow(Action changed, bool alsoHistory = false)
    {
        var screen = SynchronizationContext.Current;
        var thread = Environment.CurrentManagedThreadId;
        Licence.Changed += OnScreen;
        Skips.Changed += OnScreen;
        if (alsoHistory)
        {
            History.Changed += OnScreen;
        }

        void OnScreen()
        {
            if (screen is null || Environment.CurrentManagedThreadId == thread)
            {
                changed();
            }
            else
            {
                screen.Post(_ => changed(), null);
            }
        }
    }
}
