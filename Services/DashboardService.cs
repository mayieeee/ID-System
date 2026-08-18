using System.Diagnostics;
using Microsoft.Data.Sqlite;
using SchoolIdManagementSystem.Models;

namespace SchoolIdManagementSystem.Services;

public static class DashboardService
{
    internal const int RecentSectionLimit = 5;
    internal const int RecentActivityLimit = 5;
    internal static Action<DashboardQueryObservation>? QueryObservedForTests { get; set; }

    private const string RecentSectionsSettingKey = "RecentSections";
    private const string DefaultSchoolYearSettingKey = "DefaultSchoolYear";

    private const string SummarySql =
        """
        WITH ScopedStudents AS (
            SELECT PhotoStatus,
                   Year1, Y1Section,
                   Year2, Y2Section,
                   Year3, Y3Section,
                   Year4, Y4Section
            FROM Students
            WHERE COALESCE(RecordStatus, 'Active') <> 'Archived' COLLATE ORDINAL_NOCASE
              AND TRIM(COALESCE(SchoolYear, '')) = @SchoolYear COLLATE ORDINAL_NOCASE
        ),
        Memberships AS (
            SELECT TRIM(Year1) AS YearLevel, TRIM(Y1Section) AS SectionName
            FROM ScopedStudents
            WHERE TRIM(COALESCE(Y1Section, '')) <> ''
            UNION ALL
            SELECT TRIM(Year2), TRIM(Y2Section)
            FROM ScopedStudents
            WHERE TRIM(COALESCE(Y2Section, '')) <> ''
            UNION ALL
            SELECT TRIM(Year3), TRIM(Y3Section)
            FROM ScopedStudents
            WHERE TRIM(COALESCE(Y3Section, '')) <> ''
            UNION ALL
            SELECT TRIM(Year4), TRIM(Y4Section)
            FROM ScopedStudents
            WHERE TRIM(COALESCE(Y4Section, '')) <> ''
        ),
        PhotoStates AS (
            SELECT CASE
                       WHEN PhotoStatus IS NULL OR TRIM(PhotoStatus) = '' OR PhotoStatus = 'Missing Photo'
                           THEN 'No Photo'
                       ELSE TRIM(PhotoStatus)
                   END AS NormalizedPhotoStatus
            FROM ScopedStudents
        )
        SELECT (SELECT COUNT(*) FROM ScopedStudents) AS TotalStudents,
               (SELECT COUNT(*) FROM PhotoStates WHERE NormalizedPhotoStatus <> 'No Photo' COLLATE ORDINAL_NOCASE) AS StudentsWithPhotos,
               (SELECT COUNT(*) FROM PhotoStates WHERE NormalizedPhotoStatus = 'No Photo' COLLATE ORDINAL_NOCASE) AS StudentsMissingPhotos,
               (SELECT COUNT(*)
                FROM (
                    SELECT YearLevel, SectionName
                    FROM Memberships
                    GROUP BY YearLevel COLLATE ORDINAL_NOCASE, SectionName COLLATE ORDINAL_NOCASE
                )) AS SectionCount;
        """;

    private const string RecentActivitySql =
        """
        WITH RankedActivity AS (
            SELECT TimestampUtc,
                   EventType,
                   Result,
                   Summary,
                   ROW_NUMBER() OVER (
                       PARTITION BY EventType, Result, Summary, SUBSTR(TimestampUtc, 1, 16)
                       ORDER BY TimestampUtc DESC
                   ) AS DuplicateRank
            FROM AuditLogs
            WHERE EventType IN (
                'ExcelImportCompleted',
                'PhotoBatchCompleted',
                'PhotoBatchCancelled',
                'BackupCreated',
                'BackupCanceled',
                'RestoreSucceeded',
                'RestoreFailedRolledBack',
                'TemplateCreated',
                'TemplateEdited',
                'TemplateSetDefault',
                'TemplateArchived',
                'CardsPrinted',
                'SettingsChanged'
            )
        )
        SELECT TimestampUtc, EventType, Result, Summary
        FROM RankedActivity
        WHERE DuplicateRank = 1
        ORDER BY TimestampUtc DESC
        LIMIT @Limit;
        """;

    public static DashboardSnapshot GetDashboard()
    {
        var watch = Stopwatch.StartNew();
        var queryCount = 0;
        var projectionRows = 0;

        using var connection = DatabaseService.CreateConnection();
        connection.Open();

        var settings = LoadSettings(connection);
        queryCount++;
        projectionRows += settings.Count;

        settings.TryGetValue(DefaultSchoolYearSettingKey, out var configuredSchoolYear);
        var schoolYear = string.IsNullOrWhiteSpace(configuredSchoolYear)
            ? null
            : configuredSchoolYear.Trim();

        var summary = LoadSummary(connection, schoolYear ?? string.Empty);
        queryCount++;
        projectionRows++;

        var activities = LoadRecentActivities(connection);
        queryCount++;
        projectionRows += activities.Count;

        var requestedSections = ParseRecentSections(settings.GetValueOrDefault(RecentSectionsSettingKey));
        IReadOnlyList<SectionFolder> recentSections = [];
        if (requestedSections.Count > 0)
        {
            recentSections = StudentService.GetRecentSectionFolders(requestedSections);
            queryCount++;
            projectionRows += recentSections.Count;
        }

        var backupStatus = CreateBackupStatus(settings);
        watch.Stop();

        var snapshot = new DashboardSnapshot
        {
            SchoolYear = schoolYear,
            Summary = summary,
            RecentSections = recentSections,
            RecentActivities = activities,
            BackupStatusMessage = backupStatus.Message,
            IsBackupDue = backupStatus.IsDue,
            QueryCount = queryCount,
            ProjectionRowsMaterialized = projectionRows,
            LoadElapsed = watch.Elapsed
        };

        QueryObservedForTests?.Invoke(new DashboardQueryObservation(
            queryCount,
            projectionRows,
            recentSections.Count,
            activities.Count,
            watch.Elapsed));
        return snapshot;
    }

    public static DashboardSummary GetSummary()
    {
        return GetDashboard().Summary;
    }

    private static Dictionary<string, string?> LoadSettings(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT SettingKey, SettingValue
            FROM Settings
            WHERE SettingKey IN (@SchoolYearKey, @RecentSectionsKey, @LastBackupKey, @BackupReminderKey);
            """;
        command.Parameters.Add(DatabaseService.Parameter("@SchoolYearKey", DefaultSchoolYearSettingKey));
        command.Parameters.Add(DatabaseService.Parameter("@RecentSectionsKey", RecentSectionsSettingKey));
        command.Parameters.Add(DatabaseService.Parameter("@LastBackupKey", BackupService.LastBackupDateSettingKey));
        command.Parameters.Add(DatabaseService.Parameter("@BackupReminderKey", BackupService.BackupReminderDaysSettingKey));

        using var reader = command.ExecuteReader();
        var settings = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        while (reader.Read())
        {
            settings[reader.GetString(0)] = reader.IsDBNull(1) ? null : reader.GetString(1);
        }

        return settings;
    }

    private static DashboardSummary LoadSummary(SqliteConnection connection, string schoolYear)
    {
        using var command = connection.CreateCommand();
        command.CommandText = SummarySql;
        command.Parameters.Add(DatabaseService.Parameter("@SchoolYear", schoolYear));
        using var reader = command.ExecuteReader();
        if (!reader.Read())
        {
            throw new InvalidOperationException("The dashboard summary query returned no result.");
        }

        return new DashboardSummary
        {
            TotalStudents = reader.GetInt32(0),
            StudentsWithPhotos = reader.GetInt32(1),
            StudentsMissingPhotos = reader.GetInt32(2),
            SectionCount = reader.GetInt32(3)
        };
    }

    private static List<DashboardActivity> LoadRecentActivities(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = RecentActivitySql;
        command.Parameters.Add(DatabaseService.Parameter("@Limit", RecentActivityLimit));
        using var reader = command.ExecuteReader();
        var activities = new List<DashboardActivity>();
        while (reader.Read())
        {
            var timestamp = reader.IsDBNull(0) ? null : reader.GetString(0);
            var eventType = reader.IsDBNull(1) ? string.Empty : reader.GetString(1);
            var result = reader.IsDBNull(2) ? string.Empty : reader.GetString(2);
            var summary = reader.IsDBNull(3) ? string.Empty : reader.GetString(3);
            activities.Add(new DashboardActivity(
                ToActivityTitle(eventType, result),
                summary,
                ToTimestampDisplay(timestamp),
                result));
        }

        return activities;
    }

    private static List<SectionFolder> ParseRecentSections(string? stored)
    {
        if (string.IsNullOrWhiteSpace(stored))
        {
            return [];
        }

        return stored
            .Split("||", StringSplitOptions.RemoveEmptyEntries)
            .Select(SectionFolder.FromStorageKey)
            .Where(folder => folder is not null)
            .Cast<SectionFolder>()
            .Take(RecentSectionLimit)
            .ToList();
    }

    private static (string Message, bool IsDue) CreateBackupStatus(IReadOnlyDictionary<string, string?> settings)
    {
        settings.TryGetValue(BackupService.LastBackupDateSettingKey, out var savedDate);
        settings.TryGetValue(BackupService.BackupReminderDaysSettingKey, out var savedReminderDays);
        var reminderDays = int.TryParse(savedReminderDays, out var parsedDays) && parsedDays > 0
            ? parsedDays
            : 7;

        if (!DateTime.TryParse(savedDate, out var lastBackupDate))
        {
            return ("No backup has been recorded yet. Create one from Backup and Restore.", true);
        }

        var daysSinceBackup = Math.Max(0, Math.Floor((DateTime.UtcNow - lastBackupDate.ToUniversalTime()).TotalDays));
        return daysSinceBackup >= reminderDays
            ? ($"Backup is due. The last recorded backup was {daysSinceBackup:N0} day(s) ago.", true)
            : ($"Last backup: {lastBackupDate.ToLocalTime():MMM d, yyyy h:mm tt}.", false);
    }

    private static string ToActivityTitle(string eventType, string result)
    {
        return eventType switch
        {
            "ExcelImportCompleted" => "Student import completed",
            "PhotoBatchCompleted" => "Photo batch completed",
            "PhotoBatchCancelled" => "Photo batch cancelled",
            "BackupCreated" when string.Equals(result, AuditLogService.ResultFailure, StringComparison.OrdinalIgnoreCase) => "Backup failed",
            "BackupCreated" => "Backup created",
            "BackupCanceled" => "Backup cancelled",
            "RestoreSucceeded" => "Backup restored",
            "RestoreFailedRolledBack" => "Restore rolled back safely",
            "TemplateCreated" => "ID template created",
            "TemplateEdited" => "ID template updated",
            "TemplateSetDefault" => "Default template changed",
            "TemplateArchived" => "ID template archived",
            "CardsPrinted" when string.Equals(result, AuditLogService.ResultCancelled, StringComparison.OrdinalIgnoreCase) => "Printing cancelled",
            "CardsPrinted" when string.Equals(result, AuditLogService.ResultFailure, StringComparison.OrdinalIgnoreCase) => "Printing failed",
            "CardsPrinted" => "IDs printed",
            "SettingsChanged" => "Settings updated",
            _ => "System activity"
        };
    }

    private static string ToTimestampDisplay(string? timestamp)
    {
        return DateTime.TryParse(timestamp, out var parsed)
            ? parsed.ToLocalTime().ToString("MMM d, h:mm tt")
            : "Time unavailable";
    }
}

internal sealed record DashboardQueryObservation(
    int QueryCount,
    int RowsMaterialized,
    int RecentSectionRows,
    int RecentActivityRows,
    TimeSpan Elapsed);
