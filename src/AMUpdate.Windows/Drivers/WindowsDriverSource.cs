using System.Globalization;
using AMUpdate.Core.DriverInstalls;
using AMUpdate.Core.Drivers;
using AMUpdate.Core.Logging;

namespace AMUpdate.Windows.Drivers;

/// <summary>
/// Downloads and installs one driver at a time with the Windows Update that's part of Windows, which checks Microsoft's
/// signature on it. Needs administrator permission.
/// </summary>
public sealed class WindowsDriverSource : IDriverSource
{
    private readonly IAppLog _log;
    private readonly string _question;
    private readonly dynamic _session;

    public WindowsDriverSource(IAppLog log)
        : this(log, WindowsUpdateDrivers.Question)
    {
    }

    /// <param name="question">Only changed by a test, which tries an ordinary update because a build machine has no newer drivers.</param>
    internal WindowsDriverSource(IAppLog log, string question)
    {
        _log = log;
        _question = question;
        _session = WindowsUpdateDrivers.OpenSession();
    }

    public bool NeedsRestartFirst => (bool)_session.CreateUpdateInstaller().RebootRequiredBeforeInstallation;

    public IDriverPackage? Find(DriverRequest wanted)
    {
        if (Guid.TryParse(wanted.Id, out var id) == false)
        {
            return null;
        }

        var answer = _session.CreateUpdateSearcher().Search($"{_question} and UpdateID='{id:D}' and RevisionNumber={wanted.Revision.ToString(CultureInfo.InvariantCulture)}");
        return (int)answer.Updates.Count == 0 ? null : new Package(_session, answer.Updates.Item(0), _log);
    }

    private sealed class Package(dynamic session, dynamic update, IAppLog log) : IDriverPackage
    {
        // Windows Update's own numbers for how something went.
        private const int Worked = 2;
        private const int WorkedWithErrors = 3;

        private OfferedDriver? _offer;

        // Read when it's needed, because the test's ordinary update has none of a driver's details.
        public OfferedDriver Offer => _offer ??= WindowsUpdateDrivers.ReadOne(update);

        public string? Terms => (bool)update.EulaAccepted ? null : (string?)update.EulaText ?? "";

        public void AcceptTerms()
        {
            if ((bool)update.EulaAccepted == false)
            {
                update.AcceptEula();
            }
        }

        public bool Download()
        {
            if ((bool)update.IsDownloaded)
            {
                return true;
            }

            var downloader = session.CreateUpdateDownloader();
            downloader.Updates = JustThis();
            var answer = downloader.Download();
            log.Info($"Download answer: result {(int)answer.ResultCode}, code {(int)answer.HResult:X8}.");
            return (int)answer.ResultCode is Worked or WorkedWithErrors && (bool)update.IsDownloaded;
        }

        public InstallAnswer Install()
        {
            var installer = session.CreateUpdateInstaller();
            installer.Updates = JustThis();
            installer.ForceQuiet = true;
            var answer = installer.Install();
            var one = answer.GetUpdateResult(0);
            return new InstallAnswer(
                (int)one.ResultCode == Worked,
                (bool)answer.RebootRequired,
                $"result {(int)one.ResultCode}, code {(int)one.HResult:X8}, restart needed {(bool)answer.RebootRequired}");
        }

        private dynamic JustThis()
        {
            var type = Type.GetTypeFromProgID("Microsoft.Update.UpdateColl") ?? throw new InvalidOperationException("Windows Update isn't on this PC.");
            dynamic list = Activator.CreateInstance(type) ?? throw new InvalidOperationException("Windows Update didn't start.");
            list.Add(update);
            return list;
        }
    }
}
