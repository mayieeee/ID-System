namespace SchoolIdManagementSystem.Models;

public sealed class ImportSaveResult
{
    public int TotalRows { get; set; }
    public int SuccessfulImports { get; set; }
    public int Duplicates { get; set; }
    public int Errors { get; set; }
    public int NewRecords { get; set; }
    public int UpdatedRecords { get; set; }
    public int UnchangedRecords { get; set; }
    public int SkippedDuplicates { get; set; }
    public int ConnectionsUsed { get; set; }
    public int TransactionsUsed { get; set; }
    public int InsertExecutions { get; set; }
    public int UpdateExecutions { get; set; }
    public int LoggingExecutions { get; set; }
    public int ExistingLrnQueries { get; set; }
    public TimeSpan PreparationElapsed { get; set; }
    public TimeSpan TransactionElapsed { get; set; }
    public TimeSpan TotalElapsed { get; set; }

    public string SummaryText =>
        $"Rows: {TotalRows} | Saved: {SuccessfulImports} | New: {NewRecords} | Updated: {UpdatedRecords} | Unchanged: {UnchangedRecords} | Duplicates: {Duplicates} | Errors: {Errors}";
}
