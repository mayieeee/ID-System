namespace SchoolIdManagementSystem.Models;

public sealed class RestoreOperationResult
{
    public bool Success => Outcome == RestoreOutcome.RestoreSucceeded;
    public bool Canceled { get; init; }
    public RestoreOutcome Outcome { get; init; }
    public string Message { get; init; } = string.Empty;
    public string? SafetyBackupPath { get; init; }
    public string? RecoveryPath { get; init; }
    public TimeSpan ValidationElapsed { get; init; }
    public TimeSpan SafetyBackupElapsed { get; init; }
    public TimeSpan StagingElapsed { get; init; }
    public TimeSpan CommitElapsed { get; init; }
    public TimeSpan TotalElapsed { get; init; }
}

public enum RestoreOutcome
{
    RestoreSucceeded,
    RestoreFailedBeforeCommit,
    RestoreFailedRollbackSucceeded,
    RestoreFailedRollbackFailed
}
