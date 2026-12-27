namespace AMUpdate.Core.Configuration;

/// <summary>
/// Command-line options. Unknown arguments are kept so they can be written to the log
/// rather than silently ignored.
/// </summary>
public sealed record AppOptions(bool DryRun, IReadOnlyList<string> UnknownArguments)
{
    /// <summary>Runs everything as normal but installs nothing, only logging what it would have done.</summary>
    public const string DryRunFlag = "--dry-run";

    /// <summary>
    /// Only used by AM Update itself. Starts it without a window, with administrator permission, to install drivers for
    /// the copy whose window is open. The next argument is the name that copy is listening on.
    /// </summary>
    public const string InstallDriversFlag = "--install-drivers";

    public string? InstallDriversFor { get; init; }

    /// <summary>Used by the scheduled task. Checks without a window, and shows a message only if there's something new.</summary>
    public const string WeeklyCheckFlag = "--weekly-check";

    public bool WeeklyCheck { get; init; }

    public static AppOptions Default { get; } = new(false, []);

    public static AppOptions Parse(IEnumerable<string>? args)
    {
        var dryRun = false;
        var unknown = new List<string>();
        string? installFor = null;
        var isName = false;
        var weekly = false;

        foreach (var raw in args ?? [])
        {
            var arg = raw.Trim();
            if (isName)
            {
                // Always the same shape, so anything else is a mistake.
                installFor = Guid.TryParseExact(arg, "N", out _) ? arg : null;
                isName = false;
                continue;
            }

            if (arg.Length == 0)
            {
                continue;
            }

            // Accept the common Windows spellings too, so a typo in a shortcut doesn't
            // quietly turn a test run into a real one.
            switch (arg.ToLowerInvariant())
            {
                case DryRunFlag:
                case "--dryrun":
                case "/dry-run":
                case "/dryrun":
                    dryRun = true;
                    break;
                case InstallDriversFlag:
                    isName = true;
                    break;
                case WeeklyCheckFlag:
                    weekly = true;
                    break;
                default:
                    unknown.Add(arg);
                    break;
            }
        }

        return new AppOptions(dryRun, unknown) { InstallDriversFor = installFor, WeeklyCheck = weekly };
    }
}
