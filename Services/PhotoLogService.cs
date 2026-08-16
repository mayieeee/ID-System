using SchoolIdManagementSystem.Models;

namespace SchoolIdManagementSystem.Services;

public static class PhotoLogService
{
    internal static Action? LatestWarningQueryExecutedForTests { get; set; }

    public static void AddPhotoLog(PhotoLog log)
    {
        DatabaseService.ExecuteNonQuery(
            """
            INSERT INTO PhotoLogs (
                StudentLrn, OriginalFileName, OriginalPath, ProcessedPath,
                Status, WarningMessage, ApprovedAt
            )
            VALUES (
                @StudentLrn, @OriginalFileName, @OriginalPath, @ProcessedPath,
                @Status, @WarningMessage, @ApprovedAt
            );
            """,
            DatabaseService.Parameter("@StudentLrn", log.StudentLrn),
            DatabaseService.Parameter("@OriginalFileName", log.OriginalFileName),
            DatabaseService.Parameter("@OriginalPath", log.OriginalPath),
            DatabaseService.Parameter("@ProcessedPath", log.ProcessedPath),
            DatabaseService.Parameter("@Status", log.Status),
            DatabaseService.Parameter("@WarningMessage", log.WarningMessage),
            DatabaseService.Parameter("@ApprovedAt", log.ApprovedAt));
    }

    public static string? GetLatestWarningMessage(string lrn)
    {
        LatestWarningQueryExecutedForTests?.Invoke();
        using var connection = DatabaseService.CreateConnection();
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT WarningMessage
            FROM PhotoLogs
            WHERE StudentLrn = @StudentLrn
              AND WarningMessage IS NOT NULL
              AND TRIM(WarningMessage) <> ''
            ORDER BY Id DESC
            LIMIT 1;
            """;
        command.Parameters.Add(DatabaseService.Parameter("@StudentLrn", lrn));

        var value = command.ExecuteScalar();
        return value is null || value == DBNull.Value ? null : value.ToString();
    }
}
