using System.Diagnostics;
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
        if (!AdministrativeOperationGuard.TryEnter(out var lease))
        {
            return BusyResult();
        }

        using (lease)
        {
            return CreateBackupCore(destinationFolder, CancellationToken.None, null, updateSettings: true);
        }
    }

    public static Task<BackupOperationResult> CreateBackupAsync(
        string destinationFolder,
        CancellationToken cancellationToken,
        IProgress<AdministrativeOperationProgress>? progress = null)
    {
        return CreateBackupAsync(destinationFolder, cancellationToken, progress, null);
    }

    internal static Task<BackupOperationResult> CreateBackupAsync(
        string destinationFolder,
        CancellationToken cancellationToken,
        IProgress<AdministrativeOperationProgress>? progress,
        BackupOperationOptions? options)
    {
        if (!AdministrativeOperationGuard.TryEnter(out var lease))
        {
            return Task.FromResult(BusyResult());
        }

        return Task.Run(() =>
        {
            using (lease)
            {
                return CreateBackupCore(destinationFolder, cancellationToken, progress, updateSettings: true, options);
            }
        });
    }

    public static BackupOperationResult ValidateBackup(string backupZipPath)
    {
        if (!AdministrativeOperationGuard.TryEnter(out var lease))
        {
            return BusyResult();
        }

        using (lease)
        {
            return ValidateBackupCore(backupZipPath, CancellationToken.None, null);
        }
    }

    public static Task<BackupOperationResult> ValidateBackupAsync(
        string backupZipPath,
        CancellationToken cancellationToken,
        IProgress<AdministrativeOperationProgress>? progress = null)
    {
        if (!AdministrativeOperationGuard.TryEnter(out var lease))
        {
            return Task.FromResult(BusyResult());
        }

        return Task.Run(() =>
        {
            using (lease)
            {
                return ValidateBackupCore(backupZipPath, cancellationToken, progress);
            }
        });
    }

    internal static BackupOperationResult CreateSafetyBackup(
        string destinationFolder,
        CancellationToken cancellationToken,
        IProgress<AdministrativeOperationProgress>? progress)
    {
        return CreateBackupCore(destinationFolder, cancellationToken, progress, updateSettings: false, recordAudit: false);
    }

    internal static BackupOperationResult CreateBackupCore(
        string destinationFolder,
        CancellationToken cancellationToken,
        IProgress<AdministrativeOperationProgress>? progress,
        bool updateSettings,
        BackupOperationOptions? options = null,
        bool recordAudit = true)
    {
        var totalWatch = Stopwatch.StartNew();
        var correlationId = AuditLogService.NewCorrelationId();
        string? partialPath = null;
        string? tempDatabaseCopy = null;
        try
        {
            Report(progress, options, "Preparing", "Preparing backup...");
            if (recordAudit)
            {
                AuditLogService.Record("BackupCreateStarted", "Backup", AuditLogService.ResultSuccess,
                    "Backup creation started. Backup will contain confidential student information and is not encrypted.",
                    correlationId: correlationId);
            }
            cancellationToken.ThrowIfCancellationRequested();

            if (string.IsNullOrWhiteSpace(destinationFolder))
            {
                return BackupOperationResult.Fail("Please select a backup destination folder.");
            }

            Directory.CreateDirectory(destinationFolder);
            AppStorageService.EnsureStorageFolders();
            if (!File.Exists(DatabaseService.DatabasePath))
            {
                return BackupOperationResult.Fail("Database file was not found. Open the app once to initialize the database before backing up.");
            }

            if (!DatabaseService.IntegrityCheck())
            {
                return BackupOperationResult.Fail("Backup was cancelled because the database did not pass integrity checking.");
            }

            cancellationToken.ThrowIfCancellationRequested();
            var backupPath = NextBackupPath(destinationFolder);
            partialPath = backupPath + $".partial.{Guid.NewGuid():N}";
            tempDatabaseCopy = Path.Combine(Path.GetTempPath(), $"school_id_system_backup_{Guid.NewGuid():N}.db");

            Report(progress, options, "DatabaseSnapshot", "Creating database snapshot...");
            CreateDatabaseSnapshot(tempDatabaseCopy);
            cancellationToken.ThrowIfCancellationRequested();

            Report(progress, options, "CollectingFiles", "Collecting managed files...");
            var sources = CollectBackupSources(tempDatabaseCopy, cancellationToken);
            var manifest = new BackupManifest
            {
                BackupSchemaVersion = BackupSchemaVersion,
                CreatedAtUtc = DateTime.UtcNow.ToString("O"),
                DatabaseSchemaVersion = DatabaseService.GetAppliedSchemaVersion()
            };

            using (var archive = ZipFile.Open(partialPath, ZipArchiveMode.Create))
            {
                for (var index = 0; index < sources.Count; index++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var source = sources[index];
                    Report(progress, options, "Archiving",
                        $"Processing {index + 1:N0} of {sources.Count:N0} files...", index, sources.Count);
                    AddFile(archive, manifest, source.SourcePath, source.EntryName, cancellationToken);
                }

                cancellationToken.ThrowIfCancellationRequested();
                var manifestEntry = archive.CreateEntry(ManifestEntryName, CompressionLevel.Optimal);
                using var writer = new StreamWriter(manifestEntry.Open());
                writer.Write(JsonSerializer.Serialize(manifest, JsonOptions));
            }

            cancellationToken.ThrowIfCancellationRequested();
            Report(progress, options, "Validating", "Validating completed backup...", sources.Count, sources.Count);
            var validation = ValidateBackupCore(partialPath, cancellationToken, progress);
            if (!validation.Success)
            {
                return BackupOperationResult.Fail($"Backup failed validation: {validation.Message}");
            }

            cancellationToken.ThrowIfCancellationRequested();
            File.Move(partialPath, backupPath, overwrite: false);
            partialPath = null;
            totalWatch.Stop();

            if (updateSettings)
            {
                try
                {
                    SettingsService.SetSetting(LastBackupDateSettingKey, DateTime.UtcNow.ToString("O"));
                    SettingsService.SetSetting(BackupDestinationSettingKey, destinationFolder);
                }
                catch (Exception ex)
                {
                    DiagnosticLogService.Warning(nameof(BackupService), nameof(CreateBackupCore),
                        "Backup succeeded, but reminder settings could not be updated.", correlationId, ex);
                }
            }

            if (recordAudit)
            {
                AuditLogService.Record("BackupCreated", "Backup", AuditLogService.ResultSuccess,
                    "Backup created and validated. File contains confidential student information and is not encrypted.",
                    "Backup", Path.GetFileName(backupPath), correlationId);
            }
            Report(progress, options, "Complete", "Backup complete.", sources.Count, sources.Count, canCancel: false);
            return new BackupOperationResult
            {
                Success = true,
                Message = $"Backup created successfully. This ZIP contains confidential student information and is not encrypted: {backupPath}",
                FilePath = backupPath,
                FilesProcessed = sources.Count,
                ValidationElapsed = validation.ValidationElapsed,
                TotalElapsed = totalWatch.Elapsed
            };
        }
        catch (OperationCanceledException)
        {
            totalWatch.Stop();
            DiagnosticLogService.Info(nameof(BackupService), nameof(CreateBackupCore), "Backup canceled.", correlationId);
            if (recordAudit)
            {
                AuditLogService.Record("BackupCanceled", "Backup", AuditLogService.ResultCancelled,
                    "Backup creation was canceled before a completed archive was published.", correlationId: correlationId);
            }
            return new BackupOperationResult
            {
                Canceled = true,
                Message = "Backup canceled.",
                TotalElapsed = totalWatch.Elapsed
            };
        }
        catch (Exception ex)
        {
            totalWatch.Stop();
            DiagnosticLogService.Error(nameof(BackupService), nameof(CreateBackupCore), "Backup failed.", correlationId, ex);
            if (recordAudit)
            {
                AuditLogService.Record("BackupCreated", "Backup", AuditLogService.ResultFailure,
                    "Backup failed. See diagnostic logs for details.", correlationId: correlationId);
            }
            return new BackupOperationResult
            {
                Message = "Backup failed. Please check the selected folder and diagnostic logs.",
                TotalElapsed = totalWatch.Elapsed
            };
        }
        finally
        {
            DeleteFileBestEffort(partialPath);
            DeleteFileBestEffort(tempDatabaseCopy);
        }
    }

    internal static BackupOperationResult ValidateBackupCore(
        string backupZipPath,
        CancellationToken cancellationToken,
        IProgress<AdministrativeOperationProgress>? progress)
    {
        var watch = Stopwatch.StartNew();
        string? stagedDatabase = null;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(backupZipPath) || !File.Exists(backupZipPath))
            {
                return ValidationFailure("Backup ZIP file was not found.", watch);
            }

            using var archive = ZipFile.OpenRead(backupZipPath);
            if (archive.GetEntry(ManifestEntryName) is null)
            {
                return ValidationFailure("This ZIP does not look like a School ID backup. The backup manifest is missing.", watch);
            }

            var databaseEntryName = Path.GetFileName(DatabaseService.DatabasePath);
            var databaseEntry = archive.GetEntry(databaseEntryName);
            if (databaseEntry is null)
            {
                return ValidationFailure("This backup is invalid. The SQLite database file is missing.", watch);
            }

            var manifest = ReadManifest(archive);
            if (manifest.BackupSchemaVersion > BackupSchemaVersion)
            {
                return ValidationFailure("This backup was created by a newer backup format and cannot be restored by this version.", watch);
            }

            for (var index = 0; index < manifest.Files.Count; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var file = manifest.Files[index];
                Report(progress, null, "Validating",
                    $"Validating {index + 1:N0} of {manifest.Files.Count:N0} files...", index, manifest.Files.Count);
                var safePath = PathSafetyService.SafeZipEntryPath(file.Path);
                var entry = archive.GetEntry(safePath);
                if (entry is null)
                {
                    return ValidationFailure($"Backup validation failed. A required file is missing: {safePath}", watch);
                }

                if (entry.Length != file.SizeBytes)
                {
                    return ValidationFailure($"Backup validation failed. A file size does not match: {safePath}", watch);
                }

                using var stream = entry.Open();
                var hash = HashStream(stream, cancellationToken);
                if (!string.Equals(hash, file.Sha256, StringComparison.OrdinalIgnoreCase))
                {
                    return ValidationFailure($"Backup validation failed. A file hash does not match: {safePath}", watch);
                }
            }

            cancellationToken.ThrowIfCancellationRequested();
            stagedDatabase = Path.Combine(Path.GetTempPath(), $"SchoolID_BackupValidation_{Guid.NewGuid():N}.db");
            using (var source = databaseEntry.Open())
            using (var destination = File.Create(stagedDatabase))
            {
                CopyStream(source, destination, cancellationToken, null);
            }

            var databaseValid = false;
            try
            {
                databaseValid = DatabaseService.IntegrityCheck(stagedDatabase) &&
                                DatabaseService.RequiredTablesExist(stagedDatabase);
            }
            catch (SqliteException)
            {
                databaseValid = false;
            }
            finally
            {
                SqliteConnection.ClearAllPools();
            }

            if (!databaseValid)
            {
                return ValidationFailure("Backup validation failed. The database snapshot is invalid.", watch);
            }

            watch.Stop();
            return new BackupOperationResult
            {
                Success = true,
                Message = "Backup file is valid. It contains confidential student information and is not encrypted.",
                FilePath = backupZipPath,
                FilesProcessed = manifest.Files.Count,
                ValidationElapsed = watch.Elapsed,
                TotalElapsed = watch.Elapsed
            };
        }
        catch (OperationCanceledException)
        {
            watch.Stop();
            return new BackupOperationResult
            {
                Canceled = true,
                Message = "Backup validation canceled.",
                ValidationElapsed = watch.Elapsed,
                TotalElapsed = watch.Elapsed
            };
        }
        catch (InvalidDataException)
        {
            return ValidationFailure("The selected file is not a valid ZIP backup.", watch);
        }
        catch (Exception ex)
        {
            return ValidationFailure($"Backup validation failed: {ex.Message}", watch);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            DeleteFileBestEffort(stagedDatabase);
        }
    }

    public static string GetDefaultBackupDestination()
    {
        var saved = SettingsService.GetSetting(BackupDestinationSettingKey);
        return !string.IsNullOrWhiteSpace(saved)
            ? saved
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "School ID Backups");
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
        return JsonSerializer.Deserialize<BackupManifest>(stream)
               ?? throw new InvalidDataException("Backup manifest could not be read.");
    }

    private static List<BackupSourceFile> CollectBackupSources(string databaseSnapshot, CancellationToken cancellationToken)
    {
        var files = new List<BackupSourceFile>
        {
            new(databaseSnapshot, Path.GetFileName(DatabaseService.DatabasePath))
        };
        AddDirectorySources(files, AppStorageService.PhotoOriginalDirectory, "Storage/Photos/Original", cancellationToken);
        AddDirectorySources(files, AppStorageService.PhotoProcessedDirectory, "Storage/Photos/Processed", cancellationToken);
        AddDirectorySources(files, AppStorageService.PhotoPreviewDirectory, "Storage/Photos/Previews", cancellationToken);
        AddDirectorySources(files, AppStorageService.PhotoDeletedDirectory, "Storage/Photos/Deleted", cancellationToken);
        AddDirectorySources(files, AppStorageService.SignatureDirectory, "Storage/Signatures", cancellationToken);
        AddDirectorySources(files, AppStorageService.TemplateDirectory, "Templates", cancellationToken);
        AddDirectorySources(files, AppStorageService.TemplateLayoutDirectory, "TemplateLayouts", cancellationToken);
        return files;
    }

    private static void AddDirectorySources(
        ICollection<BackupSourceFile> files,
        string sourceDirectory,
        string zipDirectory,
        CancellationToken cancellationToken)
    {
        if (!Directory.Exists(sourceDirectory))
        {
            return;
        }

        PathSafetyService.EnsureInsideManagedStorage(sourceDirectory);
        foreach (var file in Directory.EnumerateFiles(sourceDirectory, "*", SearchOption.AllDirectories))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var relative = Path.GetRelativePath(sourceDirectory, file).Replace('\\', '/');
            files.Add(new BackupSourceFile(file, $"{zipDirectory}/{relative}"));
        }
    }

    private static void AddFile(
        ZipArchive archive,
        BackupManifest manifest,
        string sourcePath,
        string entryName,
        CancellationToken cancellationToken)
    {
        entryName = PathSafetyService.SafeZipEntryPath(entryName);
        var entry = archive.CreateEntry(entryName, CompressionLevel.Optimal);
        using var sourceStream = File.Open(sourcePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var entryStream = entry.Open();
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[81920];
        int read;
        long size = 0;
        while ((read = sourceStream.Read(buffer, 0, buffer.Length)) > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            entryStream.Write(buffer, 0, read);
            hash.AppendData(buffer, 0, read);
            size += read;
        }

        manifest.Files.Add(new BackupManifestEntry
        {
            Path = entryName,
            SizeBytes = size,
            Sha256 = Convert.ToHexString(hash.GetHashAndReset())
        });
    }

    private static string HashStream(Stream stream, CancellationToken cancellationToken)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[81920];
        int read;
        while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            hash.AppendData(buffer, 0, read);
        }

        return Convert.ToHexString(hash.GetHashAndReset());
    }

    internal static void CopyStream(
        Stream source,
        Stream destination,
        CancellationToken cancellationToken,
        Action<long>? bytesCopied)
    {
        var buffer = new byte[81920];
        int read;
        long total = 0;
        while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            destination.Write(buffer, 0, read);
            total += read;
            bytesCopied?.Invoke(total);
        }
    }

    private static void CreateDatabaseSnapshot(string destinationPath)
    {
        using var source = DatabaseService.CreateConnection();
        source.Open();
        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = destinationPath,
            ForeignKeys = true
        }.ToString();
        using var destination = new SqliteConnection(connectionString);
        destination.Open();
        source.BackupDatabase(destination);
        SqliteConnection.ClearAllPools();
    }

    private static string NextBackupPath(string destinationFolder)
    {
        var stem = $"SchoolID_Backup_{DateTime.Now:yyyy-MM-dd_HHmmss}";
        var path = Path.Combine(destinationFolder, stem + ".zip");
        for (var suffix = 1; File.Exists(path); suffix++)
        {
            path = Path.Combine(destinationFolder, $"{stem}_{suffix}.zip");
        }

        return path;
    }

    private static BackupOperationResult ValidationFailure(string message, Stopwatch watch)
    {
        watch.Stop();
        return new BackupOperationResult
        {
            Message = message,
            ValidationElapsed = watch.Elapsed,
            TotalElapsed = watch.Elapsed
        };
    }

    private static BackupOperationResult BusyResult()
    {
        return BackupOperationResult.Fail("Another backup or restore administrative operation is already running.");
    }

    private static void Report(
        IProgress<AdministrativeOperationProgress>? progress,
        BackupOperationOptions? options,
        string stage,
        string message,
        int processed = 0,
        int total = 0,
        bool canCancel = true)
    {
        options?.StageObserver?.Invoke(stage, processed);
        progress?.Report(new AdministrativeOperationProgress
        {
            Stage = stage,
            Message = message,
            ProcessedFiles = processed,
            TotalFiles = total,
            CanCancel = canCancel
        });
    }

    private static void DeleteFileBestEffort(string? path)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
        }
    }
}

internal sealed record BackupSourceFile(string SourcePath, string EntryName);

internal sealed class BackupOperationOptions
{
    public Action<string, int>? StageObserver { get; init; }
}
