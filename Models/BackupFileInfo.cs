namespace SchoolIdManagementSystem.Models;

public sealed class BackupFileInfo
{
    public string FileName { get; set; } = string.Empty;
    public string FullPath { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public long SizeBytes { get; set; }
    public string DisplayCreatedAt => CreatedAt.ToString("yyyy-MM-dd hh:mm tt");
    public string DisplaySize => StorageSizeFormatter.Format(SizeBytes);
}
