namespace AMUpdate.Core.Updates;

/// <summary>What the numbers winget, Windows and installers give back mean. Kept here so it can be tested on any PC.</summary>
public static class InstallCodes
{
    /// <summary>winget's own codes, from its published list, and the Windows codes it passes on.</summary>
    public static UpdateOutcome FromWinget(int code) => unchecked((uint)code) switch
    {
        0 => UpdateOutcome.Updated,
        0x8A150109 or 0x8A15010B => UpdateOutcome.UpdatedNeedsRestart,
        0x8A15010A => UpdateOutcome.RestartFirst,
        0x8A15002B or 0x8A15010D or 0x8A15010E => UpdateOutcome.AlreadyUpToDate,
        0x8A15010C or 0x8A150077 or 0x800704C7 => UpdateOutcome.Cancelled,
        0x8A150101 or 0x8A150103 or 0x8A150111 or 0x80073D02 => UpdateOutcome.InUse,
        0x8A150102 => UpdateOutcome.Busy,
        0x8A150107 or 0x80072EE7 or 0x80072EFD or 0x80072EE2 or 0x80072EFE => UpdateOutcome.NoInternet,
        0x8A150105 or 0x80070070 => UpdateOutcome.NotEnoughSpace,
        0x8A15003A or 0x8A15010F => UpdateOutcome.NotAllowed,
        0x8A150010 or 0x8A150014 or 0x8A150113 or 0x8A150114 => UpdateOutcome.NotAvailable,
        0x8A150011 => UpdateOutcome.WrongFile,
        _ => UpdateOutcome.Failed,
    };

    /// <summary>
    /// The number an installer finishes with. Windows' own installer publishes these, and most others follow it.
    /// </summary>
    public static UpdateOutcome FromInstaller(uint code) => code switch
    {
        0 => UpdateOutcome.Updated,
        1641 or 3010 => UpdateOutcome.UpdatedNeedsRestart,
        1602 or 1223 => UpdateOutcome.Cancelled,
        1618 => UpdateOutcome.Busy,
        112 => UpdateOutcome.NotEnoughSpace,
        1625 => UpdateOutcome.NotAllowed,
        1638 => UpdateOutcome.AlreadyUpToDate,
        _ => UpdateOutcome.Failed,
    };
}
