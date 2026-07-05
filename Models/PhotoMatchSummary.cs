namespace SchoolIdManagementSystem.Models;

public sealed class PhotoMatchSummary
{
    public int TotalPhotosFound { get; set; }
    public int MatchedPhotos { get; set; }
    public int UnmatchedPhotos { get; set; }
    public int MissingPhotos { get; set; }
    public int Duplicates { get; set; }
    public int CopiedPhotos { get; set; }
    public int SkippedExisting { get; set; }
    public int Errors { get; set; }
}
