namespace SchoolIdManagementSystem.Models;

public static class PhotoMatchStatus
{
    public const string Matched = "Matched";
    public const string Unmatched = "Unmatched";
    public const string Duplicate = "Duplicate";
    public const string MissingStudentPhoto = "Student Without Photo";
    public const string SkippedExisting = "Skipped Existing";
    public const string SkippedUnchanged = "Skipped Unchanged";
    public const string Copied = "Copied";
    public const string Error = "Error";
}
