using System.Diagnostics;
using System.IO;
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

    public static Task<int> PurgeSchoolYearAsync(string schoolYear)
    {
        return Task.Run(() =>
        {
            var students = GetStudentsForSchoolYear(schoolYear);
            var correlationId = AuditLogService.NewCorrelationId();
            AuditLogService.Record("SchoolYearPurgeAttempted", "Storage", AuditLogService.ResultSuccess, $"School-year purge started for {schoolYear}.", entityType: "SchoolYear", entityId: schoolYear, correlationId: correlationId);
            AppStorageService.EnsureStorageFolders();

            foreach (var student in students)
            {
                MoveFileToDeleted(student.PhotoOriginalPath, student.Lrn, "original");
                MoveFileToDeleted(student.PhotoProcessedPath, student.Lrn, "processed");
                MoveFileToDeleted(student.PhotoPreviewPath, student.Lrn, "preview");
                MoveFileToDeleted(student.SignaturePath, student.Lrn, "signature");
            }

            DatabaseService.ExecuteNonQuery(
                """
                DELETE FROM Students
                WHERE TRIM(COALESCE(SchoolYear, '')) = @SchoolYear;
                """,
                DatabaseService.Parameter("@SchoolYear", schoolYear.Trim()));

            DatabaseService.ExecuteNonQuery("VACUUM;");
            AuditLogService.Record("SchoolYearPurgeCompleted", "Storage", AuditLogService.ResultSuccess, $"School-year purge completed. {students.Count:N0} student record(s) removed.", entityType: "SchoolYear", entityId: schoolYear, correlationId: correlationId);
            return students.Count;
        });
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

    private static void MoveFileToDeleted(string? path, string lrn, string kind)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return;
        }

        try
        {
            var extension = Path.GetExtension(path);
            if (string.IsNullOrWhiteSpace(extension))
            {
                extension = ".jpg";
            }

            var timestamp = DateTime.Now.ToString("yyyyMMddHHmmss");
            var destination = Path.Combine(
                AppStorageService.PhotoDeletedDirectory,
                $"{SanitizeFileName(lrn)}_{kind}_{timestamp}{extension}");
            File.Move(path, destination, overwrite: false);
        }
        catch
        {
            // Purge should continue even if a stale/locked file cannot be moved.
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
