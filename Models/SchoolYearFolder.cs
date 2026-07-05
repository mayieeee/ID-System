namespace SchoolIdManagementSystem.Models;

public sealed class SchoolYearFolder
{
    public SchoolYearFolder(string schoolYear, int totalStudents)
    {
        SchoolYear = schoolYear;
        TotalStudents = totalStudents;
    }

    public string SchoolYear { get; }
    public int TotalStudents { get; }
}
