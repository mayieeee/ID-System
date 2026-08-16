namespace SchoolIdManagementSystem.Models;

public sealed class SchoolYearPurgeResult
{
    public bool Success { get; init; }
    public string Message { get; init; } = string.Empty;
    public int StudentsRemoved { get; init; }
    public int FilesMoved { get; init; }
    public int FilesSkipped { get; init; }
    public int Errors { get; init; }
    public string? SafetyBackupPath { get; init; }
    public string? RecoveryManifestPath { get; init; }
    public bool DatabaseCommitted { get; init; }
    public bool VacuumSucceeded { get; init; } = true;
}
