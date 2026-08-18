namespace SchoolIdManagementSystem.Models;

public sealed class GradeLevelSectionGroup
{
    public GradeLevelSectionGroup(string yearLevel, IReadOnlyList<SectionFolder> sections)
    {
        YearLevel = yearLevel;
        Sections = sections;
    }

    public string YearLevel { get; }
    public IReadOnlyList<SectionFolder> Sections { get; }
    public int SectionCount => Sections.Count;
}
