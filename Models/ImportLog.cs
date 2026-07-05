namespace SchoolIdManagementSystem.Models;

public sealed class ImportLog
{
    public int Id { get; set; }
    public string? FileName { get; set; }
    public string? SchoolYear { get; set; }
    public int TotalRows { get; set; }
    public int SuccessfulImports { get; set; }
    public int Duplicates { get; set; }
    public int Errors { get; set; }
    public string? ImportedAt { get; set; }
}
