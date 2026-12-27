namespace AMUpdate.Core.Programs;

/// <summary>Where a program was installed from, which decides who updates it.</summary>
public enum ProgramSource
{
    /// <summary>An ordinary installer, listed in Settings > Apps > Installed apps.</summary>
    Installer,

    /// <summary>The Microsoft Store, which updates it.</summary>
    MicrosoftStore,

    /// <summary>A Store-style package that came from somewhere else.</summary>
    Package,
}

/// <param name="Version">The version Windows has on record, or null if the program didn't give one.</param>
public sealed record InstalledProgram(string Name, string? Publisher, string? Version)
{
    public ProgramSource Source { get; init; } = ProgramSource.Installer;

    /// <summary>
    /// How Windows names the program: its entry in the list of installed programs, or its package family.
    /// Usually one, but a program can have more than one entry.
    /// </summary>
    public IReadOnlyList<string> Keys { get; init; } = [];

    /// <summary>The maker's website, as the program gave it to Windows. Always https.</summary>
    public string? Website { get; init; }

    /// <summary>The program's own file, when it told Windows where that is. Used to see which company signed it.</summary>
    public string? MainFile { get; init; }

    /// <summary>True if it's in Windows' list of 32-bit programs.</summary>
    public bool Is32Bit { get; init; }

    /// <summary>A driver or a tool for one of the PC's own parts, such as graphics or sound.</summary>
    public bool IsDriver { get; init; }
}

/// <summary>Lists the programs installed on this PC. Only reads.</summary>
public interface IInstalledPrograms
{
    IReadOnlyList<InstalledProgram> Read();
}
