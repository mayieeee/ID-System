namespace SchoolIdManagementSystem.Models;

public sealed class ExcelStudentPreviewRow
{
    public string SourceFileName { get; set; } = string.Empty;
    public int RowNumber { get; set; }
    public string Lrn { get; set; } = string.Empty;
    public string Fullname { get; set; } = string.Empty;
    public string? Address { get; set; }
    public string? Sex { get; set; }
    public string? BirthDate { get; set; }
    public string? TrackCode { get; set; }
    public string? Guardian { get; set; }
    public string? Year1 { get; set; }
    public string? Y1Section { get; set; }
    public string? Year2 { get; set; }
    public string? Y2Section { get; set; }
    public string? Year3 { get; set; }
    public string? Y3Section { get; set; }
    public string? Year4 { get; set; }
    public string? Y4Section { get; set; }
    public string Status { get; set; } = "Ready";
    public bool ExistsInDatabase { get; set; }

    public Student ToStudent(string schoolYear)
    {
        return new Student
        {
            Lrn = Lrn,
            Fullname = Fullname,
            Address = Address,
            Sex = Sex,
            BirthDate = BirthDate,
            TrackCode = TrackCode,
            Guardian = Guardian,
            Year1 = Year1,
            Y1Section = Y1Section,
            Year2 = Year2,
            Y2Section = Y2Section,
            Year3 = Year3,
            Y3Section = Y3Section,
            Year4 = Year4,
            Y4Section = Y4Section,
            SchoolYear = schoolYear,
            SignaturePath = null,
            PhotoStatus = "No Photo",
            RecordStatus = "Active"
        };
    }
}
