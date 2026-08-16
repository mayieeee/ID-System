namespace SchoolIdManagementSystem.Models;

public sealed class PurgeRecoveryManifest
{
    public string OperationId { get; set; } = string.Empty;
    public string SchoolYear { get; set; } = string.Empty;
    public string CreatedAtUtc { get; set; } = string.Empty;
    public string UpdatedAtUtc { get; set; } = string.Empty;
    public string Status { get; set; } = "Preparing";
    public string? SafetyBackupPath { get; set; }
    public int StudentsAffected { get; set; }
    public bool DatabaseCommitted { get; set; }
    public List<PurgeFileOperation> FileOperations { get; set; } = [];
    public List<string> Errors { get; set; } = [];
}

public sealed class PurgeFileOperation
{
    public string StudentLrn { get; set; } = string.Empty;
    public string Kind { get; set; } = string.Empty;
    public string SourcePath { get; set; } = string.Empty;
    public string DestinationPath { get; set; } = string.Empty;
    public string Status { get; set; } = "Pending";
    public string? Error { get; set; }
}
