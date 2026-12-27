using System.Text;
using AMUpdate.Core.Programs;

namespace AMUpdate.Core.OwnList;

/// <summary>
/// The email behind "Tell AM Software". It opens in the person's own email program, already written, so they can see
/// and change everything in it. Nothing is sent unless they press Send there.
/// </summary>
public static class TellUsEmail
{
    public const string To = "contact@amsoftware.uk";

    public const string Subject = "Programs AM Update couldn't check";

    public const string Button = "Tell AM Software";

    public const string Explanation =
        "This opens an email with the names and versions of the programs above. You can read and change it first, and nothing is sent until you press Send. It helps us add them to the list.";

    public const string NoEmailHeading = "No email program found";

    public const string NoEmail = $"This PC doesn't have an email program set up. You can email {To} from your phone or from your email website instead. A photo of the list is enough.";

    // Windows cuts longer addresses short, which would lose the end of the email.
    private const int LongestAddress = 1900;

    /// <summary>Drivers are left out, because they're looked up elsewhere.</summary>
    public static IReadOnlyList<CheckedProgram> Worth(IEnumerable<CheckedProgram> programs) =>
        programs.Where(p => p is { Status: ProgramStatus.CouldNotCheck, Program.IsDriver: false }).ToList();

    public static string Address(IEnumerable<CheckedProgram> programs)
    {
        const string Ending = "\r\nand more\r\n";
        var body = new StringBuilder("AM Update couldn't check these programs:\r\n\r\n");
        foreach (var program in Worth(programs).Select(p => p.Program))
        {
            var line = $"{program.Name}, {program.Publisher ?? "maker not given"}, {program.Version ?? "version not given"}\r\n";
            if (Link(body + line + Ending).Length > LongestAddress)
            {
                body.Append(Ending);
                break;
            }

            body.Append(line);
        }

        return Link(body.ToString());
    }

    private static string Link(string body) => $"mailto:{To}?subject={Uri.EscapeDataString(Subject)}&body={Uri.EscapeDataString(body)}";
}
