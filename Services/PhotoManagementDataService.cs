using Microsoft.Data.Sqlite;
using SchoolIdManagementSystem.Models;

namespace SchoolIdManagementSystem.Services;

public static class PhotoManagementDataService
{
    public const int QueriesPerLoad = 1;
    internal static Action? QueryExecutedForTests { get; set; }

    public static List<PhotoManagementStudentRow> LoadRows()
    {
        QueryExecutedForTests?.Invoke();
        using var connection = DatabaseService.CreateConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT s.Lrn,
                   s.Fullname,
                   s.TrackCode,
                   s.SchoolYear,
                   s.Year1,
                   s.Y1Section,
                   s.Year2,
                   s.Y2Section,
                   s.PhotoOriginalPath,
                   s.PhotoProcessedPath,
                   s.PhotoPreviewPath,
                   COALESCE(s.PhotoStatus, 'No Photo') AS PhotoStatus,
                   COALESCE(s.RecordStatus, 'Active') AS RecordStatus,
                   (
                       SELECT pl.WarningMessage
                       FROM PhotoLogs pl
                       WHERE pl.StudentLrn = s.Lrn
                         AND pl.WarningMessage IS NOT NULL
                         AND TRIM(pl.WarningMessage) <> ''
                       ORDER BY pl.Id DESC
                       LIMIT 1
                   ) AS LatestWarningMessage
            FROM Students s
            ORDER BY s.Fullname;
            """;

        using var reader = command.ExecuteReader();
        var rows = new List<PhotoManagementStudentRow>();
        while (reader.Read())
        {
            rows.Add(new PhotoManagementStudentRow
            {
                Lrn = ReadString(reader, "Lrn") ?? string.Empty,
                Fullname = ReadString(reader, "Fullname") ?? string.Empty,
                TrackCode = ReadString(reader, "TrackCode"),
                SchoolYear = ReadString(reader, "SchoolYear"),
                Year1 = ReadString(reader, "Year1"),
                Y1Section = ReadString(reader, "Y1Section"),
                Year2 = ReadString(reader, "Year2"),
                Y2Section = ReadString(reader, "Y2Section"),
                PhotoOriginalPath = ReadString(reader, "PhotoOriginalPath"),
                PhotoProcessedPath = ReadString(reader, "PhotoProcessedPath"),
                PhotoPreviewPath = ReadString(reader, "PhotoPreviewPath"),
                PhotoStatus = ReadString(reader, "PhotoStatus") ?? "No Photo",
                RecordStatus = ReadString(reader, "RecordStatus") ?? "Active",
                LatestWarningMessage = ReadString(reader, "LatestWarningMessage")
            });
        }

        return rows;
    }

    private static string? ReadString(SqliteDataReader reader, string columnName)
    {
        var ordinal = reader.GetOrdinal(columnName);
        return reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);
    }
}
