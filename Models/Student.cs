namespace SchoolIdManagementSystem.Models;

public sealed class Student
{
    public int Id { get; set; }
    public string Lrn { get; set; } = string.Empty;
    public string Fullname { get; set; } = string.Empty;
    public string? Address { get; set; }
    public string? Sex { get; set; }
    public string? BirthDate { get; set; }
    public string? TrackCode { get; set; }
    public string? Guardian { get; set; }
    public string? Year1 { get; set; }
    public string? Y1Section { get; set; }
    public string? Year2 { get; set; }
    public string? Y2Section { get; set; }
    public string? Year3 { get; set; }
    public string? Y3Section { get; set; }
    public string? Year4 { get; set; }
    public string? Y4Section { get; set; }
    public string? SchoolYear { get; set; }
    public string? PhotoOriginalPath { get; set; }
    public string? PhotoProcessedPath { get; set; }
    public string? PhotoPreviewPath { get; set; }
    public string? SignaturePath { get; set; }
    public string? DisplayPhotoPath => !string.IsNullOrWhiteSpace(PhotoPreviewPath)
        ? PhotoPreviewPath
        : !string.IsNullOrWhiteSpace(PhotoProcessedPath)
            ? PhotoProcessedPath
            : PhotoOriginalPath;
    public string PhotoStatus { get; set; } = "No Photo";
    public string RecordStatus { get; set; } = "Active";
    public string? CreatedAt { get; set; }
    public string? UpdatedAt { get; set; }
}
