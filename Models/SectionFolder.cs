namespace SchoolIdManagementSystem.Models;

public sealed class SectionFolder
{
    public SectionFolder(string schoolYear, string yearLevel, string sectionName, int totalStudents)
    {
        SchoolYear = schoolYear;
        YearLevel = yearLevel;
        SectionName = sectionName;
        TotalStudents = totalStudents;
    }

    public string SchoolYear { get; }
    public string YearLevel { get; }
    public string SectionName { get; }
    public int TotalStudents { get; }

    public string DisplayName => string.IsNullOrWhiteSpace(YearLevel)
        ? SectionName
        : $"{YearLevel} - {SectionName}";

    public string StorageKey => $"{SchoolYear}\t{YearLevel}\t{SectionName}";

    public static SectionFolder? FromStorageKey(string value)
    {
        var parts = value.Split('\t');
        return parts.Length == 3
            ? new SectionFolder(parts[0], parts[1], parts[2], 0)
            : null;
    }
}
