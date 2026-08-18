namespace SchoolIdManagementSystem.Models;

public sealed class DashboardSummary
{
    public int TotalStudents { get; set; }
    public int StudentsWithPhotos { get; set; }
    public int StudentsMissingPhotos { get; set; }
    public int SectionCount { get; set; }
    public int ImportedRecords { get; set; }
    public int PhotosProcessed { get; set; }
    public int PhotosNeedingReview { get; set; }
    public int PrintedIds { get; set; }
    public int RecentImports { get; set; }
}
