using System.IO;
using System.IO.Compression;
using SchoolIdManagementSystem.Models;

namespace SchoolIdManagementSystem.Services;

public static class RestoreService
{
    public static BackupOperationResult RestoreBackup(string backupZipPath)
    {
        var validation = BackupService.ValidateBackup(backupZipPath);
        if (!validation.Success)
        {
            return validation;
        }

        var tempDirectory = Path.Combine(Path.GetTempPath(), "SchoolID_Restore_" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(tempDirectory);
            ZipFile.ExtractToDirectory(backupZipPath, tempDirectory);

            var restoredDatabasePath = Path.Combine(tempDirectory, Path.GetFileName(DatabaseService.DatabasePath));
            if (!File.Exists(restoredDatabasePath))
            {
                return BackupOperationResult.Fail("Restore failed. The backup database file could not be found after extraction.");
            }

            Directory.CreateDirectory(DatabaseService.DatabaseDirectory);
            ReplaceFile(restoredDatabasePath, DatabaseService.DatabasePath);
            ReplaceDirectory(Path.Combine(tempDirectory, "Storage", "Photos", "Original"), AppStorageService.PhotoOriginalDirectory);
            ReplaceDirectory(Path.Combine(tempDirectory, "Storage", "Photos", "Processed"), AppStorageService.PhotoProcessedDirectory);
            ReplaceDirectory(Path.Combine(tempDirectory, "Storage", "Photos", "Previews"), AppStorageService.PhotoPreviewDirectory);
            ReplaceDirectory(Path.Combine(tempDirectory, "Storage", "Photos", "Deleted"), AppStorageService.PhotoDeletedDirectory);
            ReplaceDirectory(Path.Combine(tempDirectory, "Storage", "Signatures"), AppStorageService.SignatureDirectory);
            ReplaceDirectory(Path.Combine(tempDirectory, "Templates"), AppStorageService.TemplateDirectory);
            ReplaceDirectory(Path.Combine(tempDirectory, "TemplateLayouts"), AppStorageService.TemplateLayoutDirectory);

            AppStorageService.EnsureStorageFolders();
            DatabaseService.InitializeDatabase();
            return BackupOperationResult.Ok("Restore completed successfully. Restart the app if any open page still shows old data.");
        }
        catch (Exception ex)
        {
            return BackupOperationResult.Fail($"Restore failed: {ex.Message}");
        }
        finally
        {
            try
            {
                if (Directory.Exists(tempDirectory))
                {
                    Directory.Delete(tempDirectory, recursive: true);
                }
            }
            catch
            {
                // Best-effort cleanup only.
            }
        }
    }

    private static void ReplaceFile(string sourcePath, string destinationPath)
    {
        var destinationDirectory = Path.GetDirectoryName(destinationPath);
        if (!string.IsNullOrWhiteSpace(destinationDirectory))
        {
            Directory.CreateDirectory(destinationDirectory);
        }

        File.Copy(sourcePath, destinationPath, overwrite: true);
    }

    private static void ReplaceDirectory(string sourceDirectory, string destinationDirectory)
    {
        if (!Directory.Exists(sourceDirectory))
        {
            Directory.CreateDirectory(destinationDirectory);
            return;
        }

        if (Directory.Exists(destinationDirectory))
        {
            Directory.Delete(destinationDirectory, recursive: true);
        }

        CopyDirectory(sourceDirectory, destinationDirectory);
    }

    private static void CopyDirectory(string sourceDirectory, string destinationDirectory)
    {
        Directory.CreateDirectory(destinationDirectory);

        foreach (var directory in Directory.EnumerateDirectories(sourceDirectory, "*", SearchOption.AllDirectories))
        {
            var targetDirectory = Path.Combine(destinationDirectory, Path.GetRelativePath(sourceDirectory, directory));
            Directory.CreateDirectory(targetDirectory);
        }

        foreach (var file in Directory.EnumerateFiles(sourceDirectory, "*", SearchOption.AllDirectories))
        {
            var targetFile = Path.Combine(destinationDirectory, Path.GetRelativePath(sourceDirectory, file));
            var targetDirectory = Path.GetDirectoryName(targetFile);
            if (!string.IsNullOrWhiteSpace(targetDirectory))
            {
                Directory.CreateDirectory(targetDirectory);
            }

            File.Copy(file, targetFile, overwrite: true);
        }
    }
}
