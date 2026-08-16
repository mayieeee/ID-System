using System.Diagnostics;
using System.IO;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using SchoolIdManagementSystem.Models;

namespace SchoolIdManagementSystem.Services;

public static class StorageManagerService
{
    public static Task<List<StorageLocationInfo>> GetStorageLocationsAsync()
    {
        return Task.Run(() =>
        {
            AppStorageService.EnsureStorageFolders();
            var backupFolder = BackupService.GetDefaultBackupDestination();
            Directory.CreateDirectory(backupFolder);

            return new List<StorageLocationInfo>
            {
                CreateFileLocation("Database", DatabaseService.DatabasePath),
                CreateFolderLocation("Original Photos", AppStorageService.PhotoOriginalDirectory),
                CreateFolderLocation("Processed Photos", AppStorageService.PhotoProcessedDirectory),
                CreateFolderLocation("Preview Photos", AppStorageService.PhotoPreviewDirectory),
                CreateFolderLocation("Deleted Photos", AppStorageService.PhotoDeletedDirectory),
                CreateFolderLocation("Signatures", AppStorageService.SignatureDirectory),
                CreateFolderLocation("Templates", AppStorageService.TemplateDirectory),
                CreateFolderLocation("Template Layouts", AppStorageService.TemplateLayoutDirectory),
                CreateFolderLocation("Backups", backupFolder)
            };
        });
    }

    public static Task<List<BackupFileInfo>> GetBackupFilesAsync()
    {
        return Task.Run(() =>
        {
            var backupFolder = BackupService.GetDefaultBackupDestination();
            if (!Directory.Exists(backupFolder))
            {
                return new List<BackupFileInfo>();
            }

            return Directory.EnumerateFiles(backupFolder, "*.zip", SearchOption.TopDirectoryOnly)
                .Select(path => new FileInfo(path))
                .OrderByDescending(file => file.CreationTime)
                .Select(file => new BackupFileInfo
                {
                    FileName = file.Name,
                    FullPath = file.FullName,
                    CreatedAt = file.CreationTime,
                    SizeBytes = file.Length
                })
                .ToList();
        });
    }

    public static Task<List<string>> GetSchoolYearsAsync()
    {
        return Task.Run(() => StudentService.GetSchoolYearFolders()
            .Select(folder => folder.SchoolYear)
            .OrderByDescending(year => year)
            .ToList());
    }

    public static Task<SchoolYearPurgeSummary?> GetPurgeSummaryAsync(string? schoolYear)
    {
        if (string.IsNullOrWhiteSpace(schoolYear))
        {
            return Task.FromResult<SchoolYearPurgeSummary?>(null);
        }

        return Task.Run<SchoolYearPurgeSummary?>(() =>
        {
            var students = GetStudentsForSchoolYear(schoolYear.Trim());
            var summary = new SchoolYearPurgeSummary
            {
                SchoolYear = schoolYear.Trim(),
                StudentCount = students.Count
            };

            foreach (var student in students)
            {
                AddFile(summary, student.PhotoOriginalPath, "original");
                AddFile(summary, student.PhotoProcessedPath, "processed");
                AddFile(summary, student.PhotoPreviewPath, "preview");
                AddFile(summary, student.SignaturePath, "signature");
            }

            return summary;
        });
    }

    public static Task<int> EmptyDeletedPhotosAsync()
    {
        return Task.Run(() =>
        {
            var deleted = DeleteFilesInside(AppStorageService.PhotoDeletedDirectory, "*.jpg", "*.jpeg", "*.png");
            AuditLogService.Record("DeletedPhotoFolderEmptied", "Storage", AuditLogService.ResultSuccess, $"Deleted-photo folder emptied. {deleted:N0} file(s) removed.");
            return deleted;
        });
    }

    public static Task<int> ClearPreviewCacheAsync()
    {
        return Task.Run(() =>
        {
            var deleted = DeleteFilesInside(AppStorageService.PhotoPreviewDirectory, "*.jpg", "*.jpeg", "*.png");
            DatabaseService.ExecuteNonQuery(
                """
                UPDATE Students
                SET PhotoPreviewPath = NULL
                WHERE PhotoPreviewPath IS NOT NULL;
                """);
            AuditLogService.Record("PreviewCacheCleared", "Storage", AuditLogService.ResultSuccess, $"Preview cache cleared. {deleted:N0} file(s) removed.");
            return deleted;
        });
    }

    public static Task<bool> DeleteBackupAsync(BackupFileInfo? backup)
    {
        return Task.Run(() =>
        {
            if (backup is null || string.IsNullOrWhiteSpace(backup.FullPath) || !File.Exists(backup.FullPath))
            {
                return false;
            }

            File.Delete(backup.FullPath);
            return true;
        });
    }

    public static Task<int> DeleteBackupsOlderThanAsync(int days)
    {
        return Task.Run(() =>
        {
            var backupFolder = BackupService.GetDefaultBackupDestination();
            if (!Directory.Exists(backupFolder))
            {
                return 0;
            }

            var cutoff = DateTime.Now.AddDays(-Math.Max(1, days));
            var deleted = 0;
            foreach (var file in Directory.EnumerateFiles(backupFolder, "*.zip", SearchOption.TopDirectoryOnly)
                         .Select(path => new FileInfo(path))
                         .Where(file => file.CreationTime < cutoff))
            {
                file.Delete();
                deleted++;
            }

            return deleted;
        });
    }

    public static Task<SchoolYearPurgeResult> PurgeSchoolYearAsync(string schoolYear)
    {
        return Task.Run(() => PurgeSchoolYear(schoolYear, new PurgeExecutionOptions()));
    }

    internal static SchoolYearPurgeResult PurgeSchoolYear(string schoolYear, PurgeExecutionOptions options)
    {
        if (string.IsNullOrWhiteSpace(schoolYear))
        {
            return new SchoolYearPurgeResult
            {
                Message = "Select a school year before purging.",
                Errors = 1
            };
        }

        var normalizedSchoolYear = schoolYear.Trim();
        var students = GetStudentsForSchoolYear(normalizedSchoolYear);
        var correlationId = AuditLogService.NewCorrelationId();
        AuditLogService.Record("SchoolYearPurgeAttempted", "Storage", AuditLogService.ResultSuccess, $"School-year purge requested for {normalizedSchoolYear}.", entityType: "SchoolYear", entityId: normalizedSchoolYear, correlationId: correlationId);

        var safetyBackupFolder = Path.Combine(DatabaseService.DatabaseDirectory, "PurgeSafetyBackups");
        var safetyBackup = options.CreateBackup(safetyBackupFolder);
        if (!safetyBackup.Success || string.IsNullOrWhiteSpace(safetyBackup.FilePath))
        {
            AuditLogService.Record("SchoolYearPurgeFailed", "Storage", AuditLogService.ResultFailure, "Purge cancelled because the mandatory safety backup could not be created.", entityType: "SchoolYear", entityId: normalizedSchoolYear, correlationId: correlationId);
            return new SchoolYearPurgeResult
            {
                Message = "Purge cancelled because the mandatory safety backup could not be created.",
                Errors = 1
            };
        }

        var backupValidation = options.ValidateBackup(safetyBackup.FilePath);
        if (!backupValidation.Success)
        {
            AuditLogService.Record("SchoolYearPurgeFailed", "Storage", AuditLogService.ResultFailure, "Purge cancelled because the mandatory safety backup failed verification.", entityType: "SchoolYear", entityId: normalizedSchoolYear, correlationId: correlationId);
            return new SchoolYearPurgeResult
            {
                Message = "Purge cancelled because the mandatory safety backup failed verification.",
                SafetyBackupPath = safetyBackup.FilePath,
                Errors = 1
            };
        }

        AppStorageService.EnsureStorageFolders();
        var operationId = $"{DateTime.UtcNow:yyyyMMddHHmmss}_{correlationId}";
        var recoveryDirectory = Path.Combine(DatabaseService.DatabaseDirectory, "PurgeRecovery");
        Directory.CreateDirectory(recoveryDirectory);
        var manifestPath = Path.Combine(recoveryDirectory, $"purge_{operationId}.json");
        var deletedHoldingDirectory = Path.Combine(AppStorageService.PhotoDeletedDirectory, $"Purge_{SanitizeFileName(normalizedSchoolYear)}_{correlationId}");
        var manifest = new PurgeRecoveryManifest
        {
            OperationId = operationId,
            SchoolYear = normalizedSchoolYear,
            CreatedAtUtc = DateTime.UtcNow.ToString("O"),
            SafetyBackupPath = safetyBackup.FilePath,
            StudentsAffected = students.Count
        };

        try
        {
            manifest.FileOperations = CreatePurgeFileOperations(students, deletedHoldingDirectory);
            WritePurgeManifest(manifestPath, manifest);
        }
        catch (Exception ex)
        {
            manifest.Status = "PreparationFailed";
            manifest.Errors.Add(ex.Message);
            TryWritePurgeManifest(manifestPath, manifest);
            return new SchoolYearPurgeResult
            {
                Message = "Purge cancelled while validating linked files. The database was not changed.",
                SafetyBackupPath = safetyBackup.FilePath,
                RecoveryManifestPath = File.Exists(manifestPath) ? manifestPath : null,
                Errors = 1
            };
        }

        var movedOperations = new List<PurgeFileOperation>();
        var databaseCommitted = false;
        try
        {
            Directory.CreateDirectory(deletedHoldingDirectory);
            foreach (var operation in manifest.FileOperations.Where(operation => operation.Status == "Pending"))
            {
                options.FailureInjector?.Invoke(PurgeFailurePoint.BeforeFileMove);
                Directory.CreateDirectory(Path.GetDirectoryName(operation.DestinationPath)!);
                options.MoveFile(operation.SourcePath, operation.DestinationPath, false);
                operation.Status = "Moved";
                movedOperations.Add(operation);
                WritePurgeManifest(manifestPath, manifest);
            }

            manifest.Status = "FilesPrepared";
            WritePurgeManifest(manifestPath, manifest);
            options.FailureInjector?.Invoke(PurgeFailurePoint.BeforeDatabaseTransaction);

            using (var connection = DatabaseService.CreateConnection())
            {
                connection.Open();
                using var transaction = connection.BeginTransaction();
                DeleteRelatedPurgeRows(connection, transaction, normalizedSchoolYear);
                options.FailureInjector?.Invoke(PurgeFailurePoint.AfterRelatedRowsDeleted);
                var studentsRemoved = DeletePurgeStudents(connection, transaction, normalizedSchoolYear);
                options.FailureInjector?.Invoke(PurgeFailurePoint.AfterStudentRowsDeleted);
                transaction.Commit();
                databaseCommitted = true;

                manifest.DatabaseCommitted = true;
                manifest.Status = "DatabaseCommitted";
                TryWritePurgeManifest(manifestPath, manifest);

                var vacuumSucceeded = true;
                try
                {
                    options.FailureInjector?.Invoke(PurgeFailurePoint.BeforeVacuum);
                    DatabaseService.ExecuteNonQuery("VACUUM;");
                }
                catch (Exception ex)
                {
                    vacuumSucceeded = false;
                    manifest.Errors.Add($"Optional database maintenance failed: {ex.Message}");
                    DiagnosticLogService.Warning(nameof(StorageManagerService), nameof(PurgeSchoolYear), "Purge committed, but optional VACUUM failed.", correlationId, ex);
                }

                manifest.Status = vacuumSucceeded ? "Completed" : "CompletedWithMaintenanceWarning";
                TryWritePurgeManifest(manifestPath, manifest);
                AuditLogService.Record("SchoolYearPurgeCompleted", "Storage", AuditLogService.ResultSuccess, $"School-year purge completed. {studentsRemoved:N0} student record(s) removed and {movedOperations.Count:N0} linked file(s) moved after a verified safety backup.", entityType: "SchoolYear", entityId: normalizedSchoolYear, correlationId: correlationId);

                return new SchoolYearPurgeResult
                {
                    Success = true,
                    Message = vacuumSucceeded
                        ? "School-year purge completed successfully."
                        : "School-year purge completed, but optional database maintenance could not run.",
                    StudentsRemoved = studentsRemoved,
                    FilesMoved = movedOperations.Count,
                    FilesSkipped = manifest.FileOperations.Count(operation => operation.Status.StartsWith("Skipped", StringComparison.Ordinal)),
                    Errors = vacuumSucceeded ? 0 : 1,
                    SafetyBackupPath = safetyBackup.FilePath,
                    RecoveryManifestPath = manifestPath,
                    DatabaseCommitted = true,
                    VacuumSucceeded = vacuumSucceeded
                };
            }
        }
        catch (Exception ex)
        {
            manifest.Errors.Add(ex.Message);
            if (!databaseCommitted)
            {
                RollBackPurgeFileMoves(movedOperations, options, manifest);
                manifest.Status = manifest.FileOperations.Any(operation => operation.Status == "RollbackFailed")
                    ? "FailedRollbackIncomplete"
                    : "FailedRolledBack";
            }
            else
            {
                manifest.Status = "CommittedWithReportingError";
            }

            TryWritePurgeManifest(manifestPath, manifest);
            AuditLogService.Record("SchoolYearPurgeFailed", "Storage", AuditLogService.ResultFailure, databaseCommitted
                ? "Purge database commit completed, but post-commit reporting failed. Recovery manifest and safety backup were retained."
                : "Purge failed before database commit. Student records were unchanged and prepared file moves were rolled back when possible.", entityType: "SchoolYear", entityId: normalizedSchoolYear, correlationId: correlationId);

            return new SchoolYearPurgeResult
            {
                Success = databaseCommitted,
                Message = databaseCommitted
                    ? "The purge committed, but final reporting encountered an error. Review the recovery manifest."
                    : "Purge failed before database commit. Student records were not deleted.",
                StudentsRemoved = databaseCommitted ? students.Count : 0,
                FilesMoved = databaseCommitted ? movedOperations.Count : manifest.FileOperations.Count(operation => operation.Status == "RollbackFailed"),
                FilesSkipped = manifest.FileOperations.Count(operation => operation.Status.StartsWith("Skipped", StringComparison.Ordinal)),
                Errors = manifest.Errors.Count + manifest.FileOperations.Count(operation => operation.Status == "RollbackFailed"),
                SafetyBackupPath = safetyBackup.FilePath,
                RecoveryManifestPath = manifestPath,
                DatabaseCommitted = databaseCommitted,
                VacuumSucceeded = false
            };
        }
    }

    public static bool HasRecentBackup()
    {
        var lastBackup = SettingsService.GetSetting(BackupService.LastBackupDateSettingKey);
        return DateTime.TryParse(lastBackup, out var parsed) &&
               parsed.ToUniversalTime() >= DateTime.UtcNow.AddDays(-7);
    }

    public static void OpenFolder(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        Directory.CreateDirectory(path);
        Process.Start(new ProcessStartInfo
        {
            FileName = path,
            UseShellExecute = true
        });
    }

    private static StorageLocationInfo CreateFileLocation(string name, string path)
    {
        return new StorageLocationInfo
        {
            Name = name,
            Path = path,
            SizeBytes = File.Exists(path) ? new FileInfo(path).Length : 0
        };
    }

    private static StorageLocationInfo CreateFolderLocation(string name, string path)
    {
        Directory.CreateDirectory(path);
        return new StorageLocationInfo
        {
            Name = name,
            Path = path,
            SizeBytes = GetDirectorySize(path)
        };
    }

    private static long GetDirectorySize(string path)
    {
        if (!Directory.Exists(path))
        {
            return 0;
        }

        try
        {
            return Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories)
                .Sum(file =>
                {
                    try
                    {
                        return new FileInfo(file).Length;
                    }
                    catch
                    {
                        return 0L;
                    }
                });
        }
        catch
        {
            return 0;
        }
    }

    private static int DeleteFilesInside(string folder, params string[] patterns)
    {
        Directory.CreateDirectory(folder);
        var deleted = 0;
        foreach (var pattern in patterns)
        {
            foreach (var file in Directory.EnumerateFiles(folder, pattern, SearchOption.AllDirectories))
            {
                File.Delete(file);
                deleted++;
            }
        }

        return deleted;
    }

    private static List<Student> GetStudentsForSchoolYear(string schoolYear)
    {
        using var connection = DatabaseService.CreateConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT * FROM Students
            WHERE TRIM(COALESCE(SchoolYear, '')) = @SchoolYear
            ORDER BY Fullname;
            """;
        command.Parameters.Add(DatabaseService.Parameter("@SchoolYear", schoolYear.Trim()));

        using var reader = command.ExecuteReader();
        var students = new List<Student>();
        while (reader.Read())
        {
            students.Add(ReadStudent(reader));
        }

        return students;
    }

    private static void AddFile(SchoolYearPurgeSummary summary, string? path, string kind)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return;
        }

        var size = new FileInfo(path).Length;
        switch (kind)
        {
            case "original":
                summary.OriginalPhotoCount++;
                summary.OriginalPhotoSizeBytes += size;
                break;
            case "processed":
                summary.ProcessedPhotoCount++;
                summary.ProcessedPhotoSizeBytes += size;
                break;
            case "preview":
                summary.PreviewPhotoCount++;
                summary.PreviewPhotoSizeBytes += size;
                break;
            case "signature":
                summary.SignatureCount++;
                summary.SignatureSizeBytes += size;
                break;
        }
    }

    private static List<PurgeFileOperation> CreatePurgeFileOperations(IReadOnlyList<Student> students, string destinationDirectory)
    {
        var operations = new List<PurgeFileOperation>();
        var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var sequence = 0;

        foreach (var student in students)
        {
            AddPurgeFileOperation(operations, seenPaths, student.Lrn, "original", student.PhotoOriginalPath, destinationDirectory, ref sequence);
            AddPurgeFileOperation(operations, seenPaths, student.Lrn, "processed", student.PhotoProcessedPath, destinationDirectory, ref sequence);
            AddPurgeFileOperation(operations, seenPaths, student.Lrn, "preview", student.PhotoPreviewPath, destinationDirectory, ref sequence);
            AddPurgeFileOperation(operations, seenPaths, student.Lrn, "signature", student.SignaturePath, destinationDirectory, ref sequence);
        }

        return operations;
    }

    private static void AddPurgeFileOperation(
        ICollection<PurgeFileOperation> operations,
        ISet<string> seenPaths,
        string lrn,
        string kind,
        string? path,
        string destinationDirectory,
        ref int sequence)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        var sourcePath = PathSafetyService.ResolveManagedPath(path);
        if (!seenPaths.Add(sourcePath))
        {
            operations.Add(new PurgeFileOperation
            {
                StudentLrn = lrn,
                Kind = kind,
                SourcePath = sourcePath,
                Status = "SkippedDuplicate"
            });
            return;
        }

        if (!File.Exists(sourcePath))
        {
            operations.Add(new PurgeFileOperation
            {
                StudentLrn = lrn,
                Kind = kind,
                SourcePath = sourcePath,
                Status = "SkippedMissing"
            });
            return;
        }

        sequence++;
        var extension = Path.GetExtension(sourcePath);
        if (string.IsNullOrWhiteSpace(extension))
        {
            extension = ".jpg";
        }

        operations.Add(new PurgeFileOperation
        {
            StudentLrn = lrn,
            Kind = kind,
            SourcePath = sourcePath,
            DestinationPath = Path.Combine(destinationDirectory, $"{sequence:0000}_{SanitizeFileName(lrn)}_{kind}{extension}"),
            Status = "Pending"
        });
    }

    private static void DeleteRelatedPurgeRows(SqliteConnection connection, SqliteTransaction transaction, string schoolYear)
    {
        ExecutePurgeCommand(connection, transaction, "DELETE FROM PhotoLogs WHERE StudentLrn IN (SELECT Lrn FROM Students WHERE TRIM(COALESCE(SchoolYear, '')) = @SchoolYear);", schoolYear);
        ExecutePurgeCommand(connection, transaction, "DELETE FROM PrintLogs WHERE StudentLrn IN (SELECT Lrn FROM Students WHERE TRIM(COALESCE(SchoolYear, '')) = @SchoolYear);", schoolYear);
    }

    private static int DeletePurgeStudents(SqliteConnection connection, SqliteTransaction transaction, string schoolYear)
    {
        return ExecutePurgeCommand(connection, transaction, "DELETE FROM Students WHERE TRIM(COALESCE(SchoolYear, '')) = @SchoolYear;", schoolYear);
    }

    private static int ExecutePurgeCommand(SqliteConnection connection, SqliteTransaction transaction, string sql, string schoolYear)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        command.Parameters.Add(DatabaseService.Parameter("@SchoolYear", schoolYear));
        return command.ExecuteNonQuery();
    }

    private static void RollBackPurgeFileMoves(IEnumerable<PurgeFileOperation> movedOperations, PurgeExecutionOptions options, PurgeRecoveryManifest manifest)
    {
        foreach (var operation in movedOperations.Reverse())
        {
            try
            {
                if (File.Exists(operation.DestinationPath))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(operation.SourcePath)!);
                    options.MoveFile(operation.DestinationPath, operation.SourcePath, false);
                }

                operation.Status = "RolledBack";
            }
            catch (Exception ex)
            {
                operation.Status = "RollbackFailed";
                operation.Error = ex.Message;
                manifest.Errors.Add($"Could not restore '{operation.SourcePath}': {ex.Message}");
            }
        }
    }

    private static void WritePurgeManifest(string manifestPath, PurgeRecoveryManifest manifest)
    {
        manifest.UpdatedAtUtc = DateTime.UtcNow.ToString("O");
        var tempPath = manifestPath + ".tmp";
        File.WriteAllText(tempPath, JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(tempPath, manifestPath, overwrite: true);
    }

    private static void TryWritePurgeManifest(string manifestPath, PurgeRecoveryManifest manifest)
    {
        try
        {
            WritePurgeManifest(manifestPath, manifest);
        }
        catch
        {
            // A verified safety backup remains the final recovery source if manifest reporting fails.
        }
    }

    private static Student ReadStudent(SqliteDataReader reader)
    {
        return new Student
        {
            Id = reader.GetInt32(reader.GetOrdinal("Id")),
            Lrn = ReadString(reader, "Lrn") ?? string.Empty,
            Fullname = ReadString(reader, "Fullname") ?? string.Empty,
            PhotoOriginalPath = ReadString(reader, "PhotoOriginalPath"),
            PhotoProcessedPath = ReadString(reader, "PhotoProcessedPath"),
            PhotoPreviewPath = ReadString(reader, "PhotoPreviewPath"),
            SignaturePath = ReadString(reader, "SignaturePath"),
            SchoolYear = ReadString(reader, "SchoolYear")
        };
    }

    private static string? ReadString(SqliteDataReader reader, string columnName)
    {
        var ordinal = reader.GetOrdinal(columnName);
        return reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);
    }

    private static string SanitizeFileName(string value)
    {
        foreach (var invalidChar in Path.GetInvalidFileNameChars())
        {
            value = value.Replace(invalidChar, '_');
        }

        return value;
    }
}

internal enum PurgeFailurePoint
{
    BeforeFileMove,
    BeforeDatabaseTransaction,
    AfterRelatedRowsDeleted,
    AfterStudentRowsDeleted,
    BeforeVacuum
}

internal sealed class PurgeExecutionOptions
{
    public Func<string, BackupOperationResult> CreateBackup { get; init; } = BackupService.CreateBackup;
    public Func<string, BackupOperationResult> ValidateBackup { get; init; } = BackupService.ValidateBackup;
    public Action<string, string, bool> MoveFile { get; init; } = static (source, destination, overwrite) => File.Move(source, destination, overwrite);
    public Action<PurgeFailurePoint>? FailureInjector { get; init; }
}
