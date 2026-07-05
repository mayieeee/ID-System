namespace SchoolIdManagementSystem.Models;

public sealed class CropEditorResult
{
    public bool WasSaved { get; set; }
    public string StudentLrn { get; set; } = string.Empty;
    public string? NewProcessedPath { get; set; }
    public string? NewPhotoStatus { get; set; }
}
