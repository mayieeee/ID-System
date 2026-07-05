namespace SchoolIdManagementSystem.Models;

public sealed class ExcelImportPreviewResult
{
    public List<ExcelStudentPreviewRow> Rows { get; } = [];
    public List<ImportErrorRow> Errors { get; } = [];
}
