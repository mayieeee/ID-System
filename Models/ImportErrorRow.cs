namespace SchoolIdManagementSystem.Models;

public sealed class ImportErrorRow
{
    public string SourceFileName { get; set; } = string.Empty;
    public int RowNumber { get; set; }
    public string Message { get; set; } = string.Empty;
}
