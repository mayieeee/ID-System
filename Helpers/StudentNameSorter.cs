namespace SchoolIdManagementSystem.Helpers;

public static class StudentNameSorter
{
    private static readonly HashSet<string> Suffixes = new(StringComparer.OrdinalIgnoreCase)
    {
        "JR", "JR.", "SR", "SR.", "II", "III", "IV", "V"
    };

    public static string SortKey(string? fullname)
    {
        if (string.IsNullOrWhiteSpace(fullname))
        {
            return string.Empty;
        }

        var clean = fullname.Trim();
        var commaIndex = clean.IndexOf(',');
        if (commaIndex > 0)
        {
            return Normalize(clean[..commaIndex]);
        }

        var words = clean
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(word => !Suffixes.Contains(word.Trim('.', ',')))
            .ToList();

        return words.Count == 0 ? Normalize(clean) : Normalize(words[^1]);
    }

    private static string Normalize(string value)
    {
        return value.Trim().ToUpperInvariant();
    }
}
