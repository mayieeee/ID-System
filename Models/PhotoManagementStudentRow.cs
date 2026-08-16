namespace SchoolIdManagementSystem.Models;

public sealed class PhotoManagementStudentRow
{
    public string Lrn { get; init; } = string.Empty;
    public string Fullname { get; init; } = string.Empty;
    public string? TrackCode { get; init; }
    public string? SchoolYear { get; init; }
    public string? Year1 { get; init; }
    public string? Y1Section { get; init; }
    public string? Year2 { get; init; }
    public string? Y2Section { get; init; }
    public string? PhotoOriginalPath { get; init; }
    public string? PhotoProcessedPath { get; init; }
    public string? PhotoPreviewPath { get; init; }
    public string PhotoStatus { get; init; } = "No Photo";
    public string RecordStatus { get; init; } = "Active";
    public string? LatestWarningMessage { get; init; }

    public Student ToStudent()
    {
        return new Student
        {
            Lrn = Lrn,
            Fullname = Fullname,
            TrackCode = TrackCode,
            SchoolYear = SchoolYear,
            Year1 = Year1,
            Y1Section = Y1Section,
            Year2 = Year2,
            Y2Section = Y2Section,
            PhotoOriginalPath = PhotoOriginalPath,
            PhotoProcessedPath = PhotoProcessedPath,
            PhotoPreviewPath = PhotoPreviewPath,
            PhotoStatus = PhotoStatus,
            RecordStatus = RecordStatus
        };
    }

    public SmartCropResultRow ToPhotoCard()
    {
        return new SmartCropResultRow
        {
            Lrn = Lrn,
            StudentName = Fullname,
            Status = PhotoStatus,
            WarningMessage = LatestWarningMessage ?? string.Empty,
            OriginalPath = PhotoOriginalPath,
            ProcessedPath = PhotoProcessedPath,
            PreviewPath = PhotoPreviewPath
        };
    }
}
