using Microsoft.Data.Sqlite;
using SchoolIdManagementSystem.Models;

namespace SchoolIdManagementSystem.Services;

public static class AuditLogService
{
    public const string ResultSuccess = "Success";
    public const string ResultFailure = "Failure";
    public const string ResultCancelled = "Cancelled";

    public static string CurrentActor => string.IsNullOrWhiteSpace(Environment.UserName)
        ? "LocalOperator"
        : Environment.UserName;

    public static string NewCorrelationId() => Guid.NewGuid().ToString("N");

    public static void Record(
        string eventType,
        string category,
        string result,
        string summary,
        string? entityType = null,
        string? entityId = null,
        string? correlationId = null)
    {
        try
        {
            DatabaseService.ExecuteNonQuery(
                """
                INSERT INTO AuditLogs (
                    TimestampUtc, EventType, Category, Result, EntityType, EntityId, Actor, Summary, CorrelationId
                )
                VALUES (
                    @TimestampUtc, @EventType, @Category, @Result, @EntityType, @EntityId, @Actor, @Summary, @CorrelationId
                );
                """,
                DatabaseService.Parameter("@TimestampUtc", DateTime.UtcNow.ToString("O")),
                DatabaseService.Parameter("@EventType", eventType),
                DatabaseService.Parameter("@Category", category),
                DatabaseService.Parameter("@Result", result),
                DatabaseService.Parameter("@EntityType", entityType),
                DatabaseService.Parameter("@EntityId", entityId),
                DatabaseService.Parameter("@Actor", CurrentActor),
                DatabaseService.Parameter("@Summary", Truncate(summary, 600)),
                DatabaseService.Parameter("@CorrelationId", correlationId ?? NewCorrelationId()));
        }
        catch (Exception ex)
        {
            DiagnosticLogService.Warning(nameof(AuditLogService), nameof(Record), "Could not write audit log.", correlationId, ex);
        }
    }

    public static List<AuditLog> Search(DateTime? fromDate, DateTime? toDate, string? eventType, string? result, string? text)
    {
        var filters = new List<string>();
        var parameters = new List<SqliteParameter>();

        if (fromDate is not null)
        {
            filters.Add("TimestampUtc >= @FromDate");
            parameters.Add(DatabaseService.Parameter("@FromDate", fromDate.Value.ToUniversalTime().ToString("O")));
        }

        if (toDate is not null)
        {
            filters.Add("TimestampUtc <= @ToDate");
            parameters.Add(DatabaseService.Parameter("@ToDate", toDate.Value.ToUniversalTime().ToString("O")));
        }

        if (!string.IsNullOrWhiteSpace(eventType))
        {
            filters.Add("EventType LIKE @EventType");
            parameters.Add(DatabaseService.Parameter("@EventType", $"%{eventType.Trim()}%"));
        }

        if (!string.IsNullOrWhiteSpace(result))
        {
            filters.Add("Result = @Result");
            parameters.Add(DatabaseService.Parameter("@Result", result.Trim()));
        }

        if (!string.IsNullOrWhiteSpace(text))
        {
            filters.Add("(Summary LIKE @Text OR EntityId LIKE @Text OR Actor LIKE @Text)");
            parameters.Add(DatabaseService.Parameter("@Text", $"%{text.Trim()}%"));
        }

        var sql = "SELECT * FROM AuditLogs";
        if (filters.Count > 0)
        {
            sql += " WHERE " + string.Join(" AND ", filters);
        }

        sql += " ORDER BY TimestampUtc DESC LIMIT 1000;";

        using var connection = DatabaseService.CreateConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddRange(parameters);

        using var reader = command.ExecuteReader();
        var logs = new List<AuditLog>();
        while (reader.Read())
        {
            logs.Add(new AuditLog
            {
                Id = reader.GetInt32(reader.GetOrdinal("Id")),
                TimestampUtc = ReadString(reader, "TimestampUtc") ?? string.Empty,
                EventType = ReadString(reader, "EventType") ?? string.Empty,
                Category = ReadString(reader, "Category") ?? string.Empty,
                Result = ReadString(reader, "Result") ?? string.Empty,
                EntityType = ReadString(reader, "EntityType"),
                EntityId = ReadString(reader, "EntityId"),
                Actor = ReadString(reader, "Actor") ?? string.Empty,
                Summary = ReadString(reader, "Summary") ?? string.Empty,
                CorrelationId = ReadString(reader, "CorrelationId") ?? string.Empty
            });
        }

        return logs;
    }

    private static string? ReadString(SqliteDataReader reader, string columnName)
    {
        var ordinal = reader.GetOrdinal(columnName);
        return reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);
    }

    private static string Truncate(string value, int maxLength)
    {
        return value.Length <= maxLength ? value : value[..maxLength];
    }
}
