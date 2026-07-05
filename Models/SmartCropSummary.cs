namespace SchoolIdManagementSystem.Models;

public sealed class SmartCropSummary
{
    public int TotalProcessed { get; set; }
    public int AutoCropped { get; set; }
    public int NeedsReview { get; set; }
    public int ManualCropNeeded { get; set; }
    public int Failed { get; set; }
    public int Approved { get; set; }
}
