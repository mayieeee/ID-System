using System.IO;
using System.IO.Compression;
using SchoolIdManagementSystem.Models;

namespace SchoolIdManagementSystem.Services;

public static class BackupService
{
    public const string LastBackupDateSettingKey = "LastBackupDate";
    public const string BackupDestinationSettingKey = "BackupDestinationFolder";
    public const string BackupReminderDaysSettingKey = "BackupReminderDays";
    private const string ManifestEntryName = "backup_manifest.txt";

    public static BackupOperationResult CreateBackup(string destinationFolder)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(destinationFolder))
            {
                return BackupOperationResult.Fail("Please select a backup destination folder.");
            }

            if (!Directory.Exists(destinationFolder))
            {
                Directory.CreateDirectory(destinationFolder);
            }

            AppStorageService.EnsureStorageFolders();
            if (!File.Exists(DatabaseService.DatabasePath))
            {
                return BackupOperationResult.Fail("Database file was not found. Open the app once to initialize the database before backing up.");
            }

            var fileName = $"SchoolID_Backup_{DateTime.Now:yyyy-MM-dd_HHmmss}.zip";
            var backupPath = Path.Combine(destinationFolder, fileName);

            using (var archive = ZipFile.Open(backupPath, ZipArchiveMode.Create))
            {
                AddFile(archive, DatabaseService.DatabasePath, Path.GetFileName(DatabaseService.DatabasePath));
                AddDirectory(archive, AppStorageService.PhotoOriginalDirectory, "Storage/Photos/Original");
                AddDirectory(archive, AppStorageService.PhotoProcessedDirectory, "Storage/Photos/Processed");
                AddDirectory(archive, AppStorageService.PhotoPreviewDirectory, "Storage/Photos/Previews");
                AddDirectory(archive, AppStorageService.PhotoDeletedDirectory, "Storage/Photos/Deleted");
                AddDirectory(archive, AppStorageService.SignatureDirectory, "Storage/Signatures");
                AddDirectory(archive, AppStorageService.TemplateDirectory, "Templates");
                AddDirectory(archive, AppStorageService.TemplateLayoutDirectory, "TemplateLayouts");

                var manifest = archive.CreateEntry(ManifestEntryName);
                using var writer = new StreamWriter(manifest.Open());
                writer.WriteLine("School ID Management Backup");
                writer.WriteLine($"CreatedAt={DateTime.UtcNow:O}");
                writer.WriteLine($"Database={Path.GetFileName(DatabaseService.DatabasePath)}");
            }

            SettingsService.SetSetting(LastBackupDateSettingKey, DateTime.UtcNow.ToString("O"));
            SettingsService.SetSetting(BackupDestinationSettingKey, destinationFolder);
            return BackupOperationResult.Ok($"Backup created successfully: {backupPath}", backupPath);
        }
        catch (Exception ex)
        {
            return BackupOperationResult.Fail($"Backup failed: {ex.Message}");
        }
    }

    public static BackupOperationResult ValidateBackup(string backupZipPath)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(backupZipPath) || !File.Exists(backupZipPath))
            {
                return BackupOperationResult.Fail("Backup ZIP file was not found.");
            }

            using var archive = ZipFile.OpenRead(backupZipPath);
            if (archive.GetEntry(ManifestEntryName) is null)
            {
                return BackupOperationResult.Fail("This ZIP does not look like a School ID backup. The backup manifest is missing.");
            }

            if (archive.GetEntry(Path.GetFileName(DatabaseService.DatabasePath)) is null)
            {
                return BackupOperationResult.Fail("This backup is invalid. The SQLite database file is missing.");
            }

            return BackupOperationResult.Ok("Backup file is valid.", backupZipPath);
        }
        catch (InvalidDataException)
        {
            return BackupOperationResult.Fail("The selected file is not a valid ZIP backup.");
        }
        catch (Exception ex)
        {
            return BackupOperationResult.Fail($"Backup validation failed: {ex.Message}");
        }
    }

    public static string GetDefaultBackupDestination()
    {
        var saved = SettingsService.GetSetting(BackupDestinationSettingKey);
        if (!string.IsNullOrWhiteSpace(saved))
        {
            return saved;
        }

        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "School ID Backups");
    }

    public static int GetReminderDays()
    {
        var saved = SettingsService.GetSetting(BackupReminderDaysSettingKey);
        return int.TryParse(saved, out var days) && days > 0 ? days : 7;
    }

    private static void AddDirectory(ZipArchive archive, string sourceDirectory, string zipDirectory)
    {
        if (!Directory.Exists(sourceDirectory))
        {
            return;
        }

        foreach (var file in Directory.EnumerateFiles(sourceDirectory, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(sourceDirectory, file).Replace('\\', '/');
            AddFile(archive, file, $"{zipDirectory}/{relative}");
        }
    }

    private static void AddFile(ZipArchive archive, string sourcePath, string entryName)
    {
        if (!File.Exists(sourcePath))
        {
            return;
        }

        archive.CreateEntryFromFile(sourcePath, entryName, CompressionLevel.Optimal);
    }
}
