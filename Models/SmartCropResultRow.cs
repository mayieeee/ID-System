namespace SchoolIdManagementSystem.Models;

public sealed class SmartCropResultRow
{
    public string Lrn { get; set; } = string.Empty;
    public string StudentName { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public string WarningMessage { get; set; } = string.Empty;
    public string? OriginalPath { get; set; }
    public string? ProcessedPath { get; set; }
    public string? PreviewPath { get; set; }
    public string? DisplayPhotoPath => !string.IsNullOrWhiteSpace(PreviewPath)
        ? PreviewPath
        : !string.IsNullOrWhiteSpace(ProcessedPath)
            ? ProcessedPath
            : OriginalPath;
    public bool CanOpenManualCrop => !string.IsNullOrWhiteSpace(Lrn);
}
