namespace SchoolIdManagementSystem.Models;

public sealed class ImportSaveResult
{
    public int TotalRows { get; set; }
    public int SuccessfulImports { get; set; }
    public int Duplicates { get; set; }
    public int Errors { get; set; }
    public int NewRecords { get; set; }
    public int UpdatedRecords { get; set; }
    public int SkippedDuplicates { get; set; }

    public string SummaryText =>
        $"Rows: {TotalRows} | Saved: {SuccessfulImports} | New: {NewRecords} | Updated: {UpdatedRecords} | Duplicates: {Duplicates} | Errors: {Errors}";
}
