using System.IO;

namespace SchoolIdManagementSystem.Services;

public static class AppStorageService
{
    public static string StorageDirectory => Path.Combine(DatabaseService.DatabaseDirectory, "Storage");

    public static string PhotoOriginalDirectory => Path.Combine(StorageDirectory, "Photos", "Original");

    public static string PhotoProcessedDirectory => Path.Combine(StorageDirectory, "Photos", "Processed");

    public static string PhotoPreviewDirectory => Path.Combine(StorageDirectory, "Photos", "Previews");

    public static string PhotoDeletedDirectory => Path.Combine(StorageDirectory, "Photos", "Deleted");

    public static string SignatureDirectory => Path.Combine(StorageDirectory, "Signatures");

    public static string TemplateDirectory => Path.Combine(DatabaseService.DatabaseDirectory, "Templates");

    public static string TemplateLayoutDirectory => Path.Combine(DatabaseService.DatabaseDirectory, "TemplateLayouts");

    public static void EnsureStorageFolders()
    {
        Directory.CreateDirectory(PhotoOriginalDirectory);
        Directory.CreateDirectory(PhotoProcessedDirectory);
        Directory.CreateDirectory(PhotoPreviewDirectory);
        Directory.CreateDirectory(PhotoDeletedDirectory);
        Directory.CreateDirectory(SignatureDirectory);
        Directory.CreateDirectory(TemplateDirectory);
        Directory.CreateDirectory(TemplateLayoutDirectory);
    }
}
