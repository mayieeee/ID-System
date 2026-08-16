namespace SchoolIdManagementSystem.Models;

public sealed class BackupOperationResult
{
    public bool Success { get; init; }
    public bool Canceled { get; init; }
    public string Message { get; init; } = string.Empty;
    public string? FilePath { get; init; }
    public int FilesProcessed { get; init; }
    public TimeSpan ValidationElapsed { get; init; }
    public TimeSpan TotalElapsed { get; init; }

    public static BackupOperationResult Ok(string message, string? filePath = null)
    {
        return new BackupOperationResult { Success = true, Message = message, FilePath = filePath };
    }

    public static BackupOperationResult Fail(string message)
    {
        return new BackupOperationResult { Success = false, Message = message };
    }

    public static BackupOperationResult Cancelled(string message = "Backup canceled.")
    {
        return new BackupOperationResult { Success = false, Canceled = true, Message = message };
    }
}
