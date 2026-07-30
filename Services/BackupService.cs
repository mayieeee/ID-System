using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using SchoolIdManagementSystem.Models;

namespace SchoolIdManagementSystem.Services;

public static class BackupService
{
    public const string LastBackupDateSettingKey = "LastBackupDate";
    public const string BackupDestinationSettingKey = "BackupDestinationFolder";
    public const string BackupReminderDaysSettingKey = "BackupReminderDays";
    public const string ManifestEntryName = "backup_manifest.json";
    public const int BackupSchemaVersion = 1;
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static BackupOperationResult CreateBackup(string destinationFolder)
    {
        try
        {
            var correlationId = AuditLogService.NewCorrelationId();
            AuditLogService.Record("BackupCreateStarted", "Backup", AuditLogService.ResultSuccess, "Backup creation started. Backup will contain confidential student information and is not encrypted.", correlationId: correlationId);

            if (string.IsNullOrWhiteSpace(destinationFolder))
            {
                AuditLogService.Record("BackupCreated", "Backup", AuditLogService.ResultFailure, "Backup failed because destination folder was empty.", correlationId: correlationId);
                return BackupOperationResult.Fail("Please select a backup destination folder.");
            }

            if (!Directory.Exists(destinationFolder))
            {
                Directory.CreateDirectory(destinationFolder);
            }

            AppStorageService.EnsureStorageFolders();
            if (!File.Exists(DatabaseService.DatabasePath))
            {
                AuditLogService.Record("BackupCreated", "Backup", AuditLogService.ResultFailure, "Backup failed because database was missing.", correlationId: correlationId);
                return BackupOperationResult.Fail("Database file was not found. Open the app once to initialize the database before backing up.");
            }

            if (!DatabaseService.IntegrityCheck())
            {
                AuditLogService.Record("BackupCreated", "Backup", AuditLogService.ResultFailure, "Backup failed database integrity check.", correlationId: correlationId);
                return BackupOperationResult.Fail("Backup was cancelled because the database did not pass integrity checking.");
            }

            var fileName = $"SchoolID_Backup_{DateTime.Now:yyyy-MM-dd_HHmmss}.zip";
            var backupPath = Path.Combine(destinationFolder, fileName);

            var tempDatabaseCopy = Path.Combine(Path.GetTempPath(), $"school_id_system_backup_{Guid.NewGuid():N}.db");
            try
            {
                CreateDatabaseSnapshot(tempDatabaseCopy);

                var manifest = new BackupManifest
                {
                    BackupSchemaVersion = BackupSchemaVersion,
                    CreatedAtUtc = DateTime.UtcNow.ToString("O"),
                    DatabaseSchemaVersion = DatabaseService.GetAppliedSchemaVersion()
                };

                using (var archive = ZipFile.Open(backupPath, ZipArchiveMode.Create))
                {
                    AddFile(archive, manifest, tempDatabaseCopy, Path.GetFileName(DatabaseService.DatabasePath));
                    AddDirectory(archive, manifest, AppStorageService.PhotoOriginalDirectory, "Storage/Photos/Original");
                    AddDirectory(archive, manifest, AppStorageService.PhotoProcessedDirectory, "Storage/Photos/Processed");
                    AddDirectory(archive, manifest, AppStorageService.PhotoPreviewDirectory, "Storage/Photos/Previews");
                    AddDirectory(archive, manifest, AppStorageService.PhotoDeletedDirectory, "Storage/Photos/Deleted");
                    AddDirectory(archive, manifest, AppStorageService.SignatureDirectory, "Storage/Signatures");
                    AddDirectory(archive, manifest, AppStorageService.TemplateDirectory, "Templates");
                    AddDirectory(archive, manifest, AppStorageService.TemplateLayoutDirectory, "TemplateLayouts");

                    var manifestEntry = archive.CreateEntry(ManifestEntryName, CompressionLevel.Optimal);
                    using var writer = new StreamWriter(manifestEntry.Open());
                    writer.Write(JsonSerializer.Serialize(manifest, JsonOptions));
                }
            }
            finally
            {
                try
                {
                    if (File.Exists(tempDatabaseCopy))
                    {
                        File.Delete(tempDatabaseCopy);
                    }
                }
                catch
                {
                    // Temporary backup snapshot cleanup is best effort only.
                }
            }

            SettingsService.SetSetting(LastBackupDateSettingKey, DateTime.UtcNow.ToString("O"));
            SettingsService.SetSetting(BackupDestinationSettingKey, destinationFolder);
            AuditLogService.Record("BackupCreated", "Backup", AuditLogService.ResultSuccess, "Backup created. File contains confidential student information and is not encrypted.", entityType: "Backup", entityId: Path.GetFileName(backupPath), correlationId: correlationId);
            return BackupOperationResult.Ok($"Backup created successfully. This ZIP contains confidential student information and is not encrypted: {backupPath}", backupPath);
        }
        catch (Exception ex)
        {
            DiagnosticLogService.Error(nameof(BackupService), nameof(CreateBackup), "Backup failed.", null, ex);
            AuditLogService.Record("BackupCreated", "Backup", AuditLogService.ResultFailure, "Backup failed. See diagnostic logs for details.");
            return BackupOperationResult.Fail("Backup failed. Please check the selected folder and diagnostic logs.");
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

            var manifest = ReadManifest(archive);
            if (manifest.BackupSchemaVersion > BackupSchemaVersion)
            {
                return BackupOperationResult.Fail("This backup was created by a newer backup format and cannot be restored by this version.");
            }

            foreach (var file in manifest.Files)
            {
                var safePath = PathSafetyService.SafeZipEntryPath(file.Path);
                var entry = archive.GetEntry(safePath);
                if (entry is null)
                {
                    return BackupOperationResult.Fail($"Backup validation failed. A required file is missing: {safePath}");
                }

                if (entry.Length != file.SizeBytes)
                {
                    return BackupOperationResult.Fail($"Backup validation failed. A file size does not match: {safePath}");
                }

                using var stream = entry.Open();
                var hash = Convert.ToHexString(SHA256.HashData(stream));
                if (!string.Equals(hash, file.Sha256, StringComparison.OrdinalIgnoreCase))
                {
                    return BackupOperationResult.Fail($"Backup validation failed. A file hash does not match: {safePath}");
                }
            }

            return BackupOperationResult.Ok("Backup file is valid. It contains confidential student information and is not encrypted.", backupZipPath);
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

    public static BackupManifest ReadManifest(ZipArchive archive)
    {
        var entry = archive.GetEntry(ManifestEntryName)
            ?? throw new InvalidDataException("Backup manifest is missing.");

        using var stream = entry.Open();
        var manifest = JsonSerializer.Deserialize<BackupManifest>(stream)
            ?? throw new InvalidDataException("Backup manifest could not be read.");

        return manifest;
    }

    private static void AddDirectory(ZipArchive archive, BackupManifest manifest, string sourceDirectory, string zipDirectory)
    {
        if (!Directory.Exists(sourceDirectory))
        {
            return;
        }

        PathSafetyService.EnsureInsideManagedStorage(sourceDirectory);

        foreach (var file in Directory.EnumerateFiles(sourceDirectory, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(sourceDirectory, file).Replace('\\', '/');
            AddFile(archive, manifest, file, $"{zipDirectory}/{relative}");
        }
    }

    private static void AddFile(ZipArchive archive, BackupManifest manifest, string sourcePath, string entryName)
    {
        if (!File.Exists(sourcePath))
        {
            return;
        }

        entryName = PathSafetyService.SafeZipEntryPath(entryName);
        var entry = archive.CreateEntry(entryName, CompressionLevel.Optimal);
        using var sourceStream = File.Open(sourcePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var entryStream = entry.Open();
        sourceStream.CopyTo(entryStream);

        manifest.Files.Add(new BackupManifestEntry
        {
            Path = entryName,
            SizeBytes = new FileInfo(sourcePath).Length,
            Sha256 = ComputeSha256(sourcePath)
        });
    }

    private static string ComputeSha256(string sourcePath)
    {
        using var stream = File.OpenRead(sourcePath);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    private static void CreateDatabaseSnapshot(string destinationPath)
    {
        using var source = DatabaseService.CreateConnection();
        source.Open();

        var destinationConnectionString = new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder
        {
            DataSource = destinationPath,
            ForeignKeys = true
        }.ToString();

        using var destination = new Microsoft.Data.Sqlite.SqliteConnection(destinationConnectionString);
        destination.Open();
        source.BackupDatabase(destination);

        SqliteConnection.ClearAllPools();
    }
}
