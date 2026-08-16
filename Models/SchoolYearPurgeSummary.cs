namespace SchoolIdManagementSystem.Models;

public sealed class SchoolYearPurgeSummary
{
    public string SchoolYear { get; set; } = string.Empty;
    public int StudentCount { get; set; }
    public int OriginalPhotoCount { get; set; }
    public long OriginalPhotoSizeBytes { get; set; }
    public int ProcessedPhotoCount { get; set; }
    public long ProcessedPhotoSizeBytes { get; set; }
    public int PreviewPhotoCount { get; set; }
    public long PreviewPhotoSizeBytes { get; set; }
    public int SignatureCount { get; set; }
    public long SignatureSizeBytes { get; set; }
    public int OtherManagedFileCount { get; set; }
    public long OtherManagedFileSizeBytes { get; set; }

    public string OriginalPhotoSummary => $"{OriginalPhotoCount:N0} file(s), {StorageSizeFormatter.Format(OriginalPhotoSizeBytes)}";
    public string ProcessedPhotoSummary => $"{ProcessedPhotoCount:N0} file(s), {StorageSizeFormatter.Format(ProcessedPhotoSizeBytes)}";
    public string PreviewPhotoSummary => $"{PreviewPhotoCount:N0} file(s), {StorageSizeFormatter.Format(PreviewPhotoSizeBytes)}";
    public string SignatureSummary => $"{SignatureCount:N0} file(s), {StorageSizeFormatter.Format(SignatureSizeBytes)}";
    public string OtherManagedFileSummary => $"{OtherManagedFileCount:N0} file(s), {StorageSizeFormatter.Format(OtherManagedFileSizeBytes)}";
}
