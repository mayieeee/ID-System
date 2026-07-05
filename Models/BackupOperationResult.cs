namespace SchoolIdManagementSystem.Models;

public sealed class BackupOperationResult
{
    public bool Success { get; init; }
    public string Message { get; init; } = string.Empty;
    public string? FilePath { get; init; }

    public static BackupOperationResult Ok(string message, string? filePath = null)
    {
        return new BackupOperationResult { Success = true, Message = message, FilePath = filePath };
    }

    public static BackupOperationResult Fail(string message)
    {
        return new BackupOperationResult { Success = false, Message = message };
    }
}
