namespace SchoolIdManagementSystem.Models;

public sealed class PhotoLog
{
    public int Id { get; set; }
    public string? StudentLrn { get; set; }
    public string? OriginalFileName { get; set; }
    public string? OriginalPath { get; set; }
    public string? ProcessedPath { get; set; }
    public string? Status { get; set; }
    public string? WarningMessage { get; set; }
    public string? ApprovedAt { get; set; }
}
