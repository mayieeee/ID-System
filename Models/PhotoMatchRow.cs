namespace SchoolIdManagementSystem.Models;

public sealed class PhotoMatchRow
{
    public string Status { get; set; } = string.Empty;
    public string Lrn { get; set; } = string.Empty;
    public string? StudentName { get; set; }
    public string? FileName { get; set; }
    public string? SourcePath { get; set; }
    public string? StoredPath { get; set; }
    public string Message { get; set; } = string.Empty;
    public bool CanProcess { get; set; }
}
