using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using SchoolIdManagementSystem.Models;

namespace SchoolIdManagementSystem.Services;

public static class RestoreService
{
    public static BackupOperationResult RestoreBackup(string backupZipPath)
    {
        var correlationId = AuditLogService.NewCorrelationId();
        AuditLogService.Record("RestoreAttempted", "Restore", AuditLogService.ResultSuccess, "Restore validation started.", correlationId: correlationId);

        var validation = BackupService.ValidateBackup(backupZipPath);
        if (!validation.Success)
        {
            AuditLogService.Record("RestoreFailed", "Restore", AuditLogService.ResultFailure, "Restore rejected during backup validation.", correlationId: correlationId);
            return validation;
        }

        var tempDirectory = Path.Combine(Path.GetTempPath(), "SchoolID_Restore_" + Guid.NewGuid().ToString("N"));
        var rollbackDirectory = Path.Combine(Path.GetTempPath(), "SchoolID_RestoreRollback_" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(tempDirectory);
            Directory.CreateDirectory(rollbackDirectory);
            var safetyBackup = BackupService.CreateBackup(Path.Combine(DatabaseService.DatabaseDirectory, "PreRestoreBackups"));
            if (!safetyBackup.Success)
            {
                AuditLogService.Record("RestoreFailed", "Restore", AuditLogService.ResultFailure, "Restore cancelled because a pre-restore safety backup could not be created.", correlationId: correlationId);
                return BackupOperationResult.Fail("Restore was cancelled because the safety backup could not be created.");
            }

            using (var archive = ZipFile.OpenRead(backupZipPath))
            {
                ExtractVerifiedArchive(archive, tempDirectory);
            }

            var restoredDatabasePath = Path.Combine(tempDirectory, Path.GetFileName(DatabaseService.DatabasePath));
            if (!File.Exists(restoredDatabasePath))
            {
                AuditLogService.Record("RestoreFailed", "Restore", AuditLogService.ResultFailure, "Restore failed because staged database was missing.", correlationId: correlationId);
                return BackupOperationResult.Fail("Restore failed. The backup database file could not be found after extraction.");
            }

            if (!DatabaseService.IntegrityCheck(restoredDatabasePath) || !DatabaseService.RequiredTablesExist(restoredDatabasePath))
            {
                AuditLogService.Record("RestoreFailed", "Restore", AuditLogService.ResultFailure, "Restore failed staged database validation.", correlationId: correlationId);
                return BackupOperationResult.Fail("Restore was cancelled because the staged database did not pass validation.");
            }

            SqliteConnectionClear();
            SnapshotCurrentData(rollbackDirectory);

            try
            {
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
                AuditLogService.Record("RestoreSucceeded", "Restore", AuditLogService.ResultSuccess, "Restore completed after staged validation and safety backup.", correlationId: correlationId);
                return BackupOperationResult.Ok("Restore completed successfully. A pre-restore safety backup was created. Restart the app if any open page still shows old data.");
            }
            catch
            {
                RestoreRollback(rollbackDirectory);
                throw;
            }
        }
        catch (Exception ex)
        {
            DiagnosticLogService.Error(nameof(RestoreService), nameof(RestoreBackup), "Restore failed.", correlationId, ex);
            AuditLogService.Record("RestoreFailed", "Restore", AuditLogService.ResultFailure, "Restore failed. Previous data was preserved or rolled back when possible.", correlationId: correlationId);
            return BackupOperationResult.Fail("Restore failed. Current data was preserved or rolled back when possible. See diagnostic logs for details.");
        }
        finally
        {
            DeleteDirectoryBestEffort(tempDirectory);
            DeleteDirectoryBestEffort(rollbackDirectory);
        }
    }

    private static void ExtractVerifiedArchive(ZipArchive archive, string destinationDirectory)
    {
        var manifest = BackupService.ReadManifest(archive);
        if (manifest.BackupSchemaVersion > BackupService.BackupSchemaVersion)
        {
            throw new InvalidDataException("Backup schema version is not compatible.");
        }

        var expectedFiles = manifest.Files.ToDictionary(file => PathSafetyService.SafeZipEntryPath(file.Path), StringComparer.OrdinalIgnoreCase);
        foreach (var entry in archive.Entries.Where(entry => !string.Equals(entry.FullName, BackupService.ManifestEntryName, StringComparison.OrdinalIgnoreCase)))
        {
            var safeEntryName = PathSafetyService.SafeZipEntryPath(entry.FullName);
            if (!expectedFiles.TryGetValue(safeEntryName, out var expected))
            {
                throw new InvalidDataException("Backup contains an unexpected file.");
            }

            if (entry.Length != expected.SizeBytes)
            {
                throw new InvalidDataException("Backup contains a file with an unexpected size.");
            }

            using var entryStream = entry.Open();
            var hash = Convert.ToHexString(SHA256.HashData(entryStream));
            if (!string.Equals(hash, expected.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException("Backup contains a file with an invalid hash.");
            }

            var destinationPath = Path.GetFullPath(Path.Combine(destinationDirectory, safeEntryName.Replace('/', Path.DirectorySeparatorChar)));
            if (!PathSafetyService.IsInside(destinationPath, destinationDirectory))
            {
                throw new InvalidDataException("Backup contains an unsafe file path.");
            }

            Directory.CreateDirectory(Path.GetDirectoryName(destinationPath)!);
            entry.ExtractToFile(destinationPath, overwrite: false);
        }

        var missing = expectedFiles.Keys.Except(archive.Entries.Select(entry => entry.FullName), StringComparer.OrdinalIgnoreCase).ToList();
        if (missing.Count > 0)
        {
            throw new InvalidDataException("Backup is missing expected files.");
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

    private static void SnapshotCurrentData(string rollbackDirectory)
    {
        Directory.CreateDirectory(rollbackDirectory);
        if (File.Exists(DatabaseService.DatabasePath))
        {
            File.Copy(DatabaseService.DatabasePath, Path.Combine(rollbackDirectory, Path.GetFileName(DatabaseService.DatabasePath)), overwrite: true);
        }

        CopyDirectoryIfExists(AppStorageService.StorageDirectory, Path.Combine(rollbackDirectory, "Storage"));
        CopyDirectoryIfExists(AppStorageService.TemplateDirectory, Path.Combine(rollbackDirectory, "Templates"));
        CopyDirectoryIfExists(AppStorageService.TemplateLayoutDirectory, Path.Combine(rollbackDirectory, "TemplateLayouts"));
    }

    private static void RestoreRollback(string rollbackDirectory)
    {
        SqliteConnectionClear();
        var rollbackDatabase = Path.Combine(rollbackDirectory, Path.GetFileName(DatabaseService.DatabasePath));
        if (File.Exists(rollbackDatabase))
        {
            ReplaceFile(rollbackDatabase, DatabaseService.DatabasePath);
        }

        ReplaceDirectory(Path.Combine(rollbackDirectory, "Storage"), AppStorageService.StorageDirectory);
        ReplaceDirectory(Path.Combine(rollbackDirectory, "Templates"), AppStorageService.TemplateDirectory);
        ReplaceDirectory(Path.Combine(rollbackDirectory, "TemplateLayouts"), AppStorageService.TemplateLayoutDirectory);
    }

    private static void CopyDirectoryIfExists(string sourceDirectory, string destinationDirectory)
    {
        if (Directory.Exists(sourceDirectory))
        {
            CopyDirectory(sourceDirectory, destinationDirectory);
        }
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

    private static void SqliteConnectionClear()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
    }

    private static void DeleteDirectoryBestEffort(string directory)
    {
        try
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
        catch
        {
            // Staging cleanup is best effort only.
        }
    }
}
