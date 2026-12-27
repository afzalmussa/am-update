namespace AMUpdate.Core.Programs;

/// <summary>Works out which of two version numbers is newer.</summary>
public static class VersionOrder
{
    /// <summary>
    /// Compares versions such as "3.0.21" and "3.0.9" number by number. "1.2" and "1.2.0" are the same version.
    /// </summary>
    /// <returns>Below zero if the first is older, zero if they're the same, above zero if it's newer, or null if either isn't made of plain numbers.</returns>
    public static int? Compare(string? first, string? second)
    {
        if (Numbers(first) is not { } a || Numbers(second) is not { } b)
        {
            return null;
        }

        for (var i = 0; i < Math.Max(a.Length, b.Length); i++)
        {
            var order = (i < a.Length ? a[i] : 0).CompareTo(i < b.Length ? b[i] : 0);
            if (order != 0)
            {
                return order;
            }
        }

        return 0;
    }

    private static long[]? Numbers(string? version)
    {
        var parts = (version ?? "").Trim().TrimStart('v', 'V').Split('.');
        var numbers = new long[parts.Length];
        for (var i = 0; i < parts.Length; i++)
        {
            if (!long.TryParse(parts[i], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out numbers[i]))
            {
                return null;
            }
        }

        return numbers;
    }
}
