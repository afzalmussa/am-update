using System.Text.RegularExpressions;
using AMUpdate.Core.Logging;
using AMUpdate.Core.Platform;

namespace AMUpdate.Core.Programs;

/// <summary>
/// Reads the list Windows keeps for Settings > Apps > Installed apps: the "Uninstall" keys for 64-bit
/// and 32-bit programs, and for programs installed just for this account. Only reads.
/// </summary>
public sealed partial class InstalledProgramReader(IRegistryReader registry, IAppLog log) : IInstalledPrograms
{
    internal const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";

    private static readonly string[] UpdateReleaseTypes = ["Update", "Hotfix", "Security Update", "Service Pack", "Update Rollup"];

    // Where programs put their maker's address, the most useful first.
    private static readonly string[] WebsiteValues = ["URLUpdateInfo", "URLInfoAbout", "HelpLink"];

    public IReadOnlyList<InstalledProgram> Read()
    {
        var found = new List<InstalledProgram>();

        foreach (var (root, use32Bit) in new[] { (RegistryRoot.LocalMachine, false), (RegistryRoot.LocalMachine, true), (RegistryRoot.CurrentUser, false) })
        {
            foreach (var subKey in registry.GetSubKeyNames(root, UninstallKey, use32Bit))
            {
                if (ReadOne(root, subKey, use32Bit) is { } program)
                {
                    Add(found, program);
                }
            }
        }

        log.Info($"Windows lists {found.Count} programs installed with an ordinary installer.");
        return found;
    }

    /// <summary>
    /// The same program can have two entries, for example for its 32-bit and 64-bit parts. Those become one line.
    /// Two different versions of a program are both kept, because each can be out of date.
    /// </summary>
    private static void Add(List<InstalledProgram> found, InstalledProgram program)
    {
        var same = found.FindIndex(p =>
            string.Equals(p.Name, program.Name, StringComparison.OrdinalIgnoreCase)
            && (p.Version is null || program.Version is null || p.Version == program.Version));
        if (same < 0)
        {
            found.Add(program);
            return;
        }

        var existing = found[same];
        found[same] = existing with
        {
            Version = existing.Version ?? program.Version,
            Publisher = existing.Publisher ?? program.Publisher,
            Website = existing.Website ?? program.Website,
            MainFile = existing.MainFile ?? program.MainFile,
            Keys = [.. existing.Keys, .. program.Keys],
        };
    }

    private InstalledProgram? ReadOne(RegistryRoot root, string subKey, bool use32Bit)
    {
        var key = $@"{UninstallKey}\{subKey}";
        var name = Text("DisplayName");
        if (name is null)
        {
            return null;
        }

        // Hidden parts of other programs, and Windows updates, aren't shown in Settings either.
        if (registry.GetValue(root, key, "SystemComponent", use32Bit) is 1
            || Text("ParentKeyName") is not null
            || UpdateReleaseTypes.Contains(Text("ReleaseType"), StringComparer.OrdinalIgnoreCase)
            || WindowsUpdateName().IsMatch(name))
        {
            return null;
        }

        return new InstalledProgram(name, Text("Publisher"), Text("DisplayVersion"))
        {
            Keys = [subKey],
            Website = WebsiteValues.Select(v => WebAddress.Clean(Text(v))).FirstOrDefault(a => a is not null),
            MainFile = MainFile(Text("DisplayIcon")),
            Is32Bit = use32Bit,
            IsDriver = DriverName().IsMatch(name) && !SoftwareDriverName().IsMatch(name),
        };

        string? Text(string value)
        {
            var text = (registry.GetValue(root, key, value, use32Bit) as string)?.Trim();
            return string.IsNullOrEmpty(text) ? null : text;
        }
    }

    /// <summary>
    /// Windows' list has the file a program's icon comes from, such as "C:\Program Files\App\app.exe",0, which is
    /// nearly always the program itself.
    /// </summary>
    internal static string? MainFile(string? icon)
    {
        var path = icon ?? "";
        var comma = path.LastIndexOf(',');
        if (comma > 0 && int.TryParse(path[(comma + 1)..], out _))
        {
            path = path[..comma];
        }

        path = Environment.ExpandEnvironmentVariables(path.Trim().Trim('"'));
        return path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? path : null;
    }

    [GeneratedRegex(@"\(KB\d{6,}\)|^(?:Security )?Update for |^Hotfix for ", RegexOptions.IgnoreCase)]
    private static partial Regex WindowsUpdateName();

    [GeneratedRegex(@"\bdrivers?\b|^Intel\(R\) (?:Management Engine|Chipset|Serial IO|Rapid Storage|Wireless Bluetooth|PROSet)|^Realtek |^NVIDIA (?:Graphics Driver|HD Audio|PhysX|FrameView)|^AMD (?:Chipset|Software)|^Synaptics |^Elan |^Conexant |^Dolby |^Waves MaxxAudio", RegexOptions.IgnoreCase)]
    private static partial Regex DriverName();

    // These connect programs to each other. They have nothing to do with the PC's own parts.
    [GeneratedRegex(@"\b(?:ODBC|OLE DB|JDBC|Application) Driver\b", RegexOptions.IgnoreCase)]
    private static partial Regex SoftwareDriverName();
}
