namespace SchoolIdManagementSystem.Models;

public sealed class PhotoMatchScanResult
{
    public PhotoMatchSummary Summary { get; set; } = new();
    public List<PhotoMatchRow> Rows { get; } = [];
}
