namespace SchoolIdManagementSystem.Models;

public sealed class StudentRecordsReturnContext
{
    public string? SchoolYear { get; init; }
    public string? YearLevel { get; init; }
    public string? SectionName { get; init; }
    public string? StudentLrn { get; init; }
    public bool IsBoardView { get; init; }
    public bool WasStudentDetailsPanelOpen { get; init; }
}
