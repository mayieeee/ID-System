namespace SchoolIdManagementSystem.Models;

public sealed class BackupManifestEntry
{
    public string Path { get; set; } = string.Empty;
    public long SizeBytes { get; set; }
    public string Sha256 { get; set; } = string.Empty;
}
