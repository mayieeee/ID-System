namespace SchoolIdManagementSystem.Models;

public sealed class BackupManifest
{
    public int BackupSchemaVersion { get; set; } = 1;
    public string ApplicationName { get; set; } = "School ID Management and Printing System";
    public string ApplicationVersion { get; set; } = "1.1.0";
    public string CreatedAtUtc { get; set; } = string.Empty;
    public int DatabaseSchemaVersion { get; set; }
    public string ConfidentialityNotice { get; set; } = "This backup contains confidential student information and is not encrypted.";
    public List<BackupManifestEntry> Files { get; set; } = new();
}
