namespace SchoolIdManagementSystem.Models;

public sealed class ExcelImportPreviewResult
{
    public List<ExcelStudentPreviewRow> Rows { get; } = [];
    public List<ImportErrorRow> Errors { get; } = [];
    public int SourceRows { get; set; }
    public int ExistingLrnQueries { get; set; }
    public int ExistingLrnChunkSize { get; set; }
    public TimeSpan ParsingElapsed { get; set; }
    public TimeSpan ExistingLrnLookupElapsed { get; set; }
    public TimeSpan TotalElapsed { get; set; }
}
