using System.Diagnostics;
using Microsoft.Data.Sqlite;
using SchoolIdManagementSystem.Models;

namespace SchoolIdManagementSystem.Services;

internal static class StudentImportService
{
    internal const int LrnLookupChunkSize = 400;
    internal static Action? ExistingLrnQueryExecutedForTests { get; set; }

    internal static StudentImportLookupResult GetExistingStudents(
        IReadOnlyCollection<string> lrns,
        CancellationToken cancellationToken)
    {
        var normalized = lrns
            .Where(lrn => !string.IsNullOrWhiteSpace(lrn))
            .Select(lrn => lrn.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var students = new Dictionary<string, Student>(StringComparer.OrdinalIgnoreCase);
        if (normalized.Length == 0)
        {
            return new StudentImportLookupResult(students, 0);
        }

        using var connection = DatabaseService.CreateConnection();
        connection.Open();
        var queryCount = 0;
        foreach (var chunk in normalized.Chunk(LrnLookupChunkSize))
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var command = connection.CreateCommand();
            var parameterNames = chunk.Select((_, index) => $"@Lrn{index}").ToArray();
            command.CommandText = $"SELECT * FROM Students WHERE Lrn IN ({string.Join(", ", parameterNames)});";
            for (var index = 0; index < chunk.Length; index++)
            {
                command.Parameters.Add(DatabaseService.Parameter(parameterNames[index], chunk[index]));
            }

            ExistingLrnQueryExecutedForTests?.Invoke();
            queryCount++;
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                var student = ReadStudent(reader);
                students[student.Lrn] = student;
            }
        }

        return new StudentImportLookupResult(students, queryCount);
    }

    internal static ImportSaveResult SaveBatch(
        IReadOnlyList<ExcelStudentPreviewRow> rows,
        IReadOnlyList<ImportErrorRow> previewErrors,
        string schoolYear,
        DuplicateImportAction duplicateAction,
        string correlationId,
        CancellationToken cancellationToken,
        IProgress<ImportOperationProgress>? progress,
        StudentImportOptions? options = null)
    {
        var totalWatch = Stopwatch.StartNew();
        var preparationWatch = Stopwatch.StartNew();
        progress?.Report(new ImportOperationProgress
        {
            Message = "Preparing import...",
            Total = rows.Count
        });

        cancellationToken.ThrowIfCancellationRequested();
        var lookup = GetExistingStudents(rows.Select(row => row.Lrn).ToArray(), cancellationToken);
        var plan = new List<StudentImportPlanItem>(rows.Count);
        for (var index = 0; index < rows.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = rows[index];
            lookup.Students.TryGetValue(row.Lrn, out var existing);
            var action = existing is null
                ? StudentImportAction.Insert
                : duplicateAction == DuplicateImportAction.Skip
                    ? StudentImportAction.SkipDuplicate
                    : ImportFieldsEqual(row, existing, schoolYear)
                        ? StudentImportAction.Unchanged
                        : StudentImportAction.Update;
            plan.Add(new StudentImportPlanItem(row, existing, action));

            if ((index + 1) % 100 == 0 || index + 1 == rows.Count)
            {
                progress?.Report(new ImportOperationProgress
                {
                    Message = $"Preparing {index + 1:N0} of {rows.Count:N0} records...",
                    Processed = index + 1,
                    Total = rows.Count
                });
            }
        }

        options?.BeforeTransaction?.Invoke();
        cancellationToken.ThrowIfCancellationRequested();
        preparationWatch.Stop();

        progress?.Report(new ImportOperationProgress
        {
            Message = "Saving student records...",
            Processed = rows.Count,
            Total = rows.Count,
            CanCancel = false
        });

        var result = CreateResult(rows, previewErrors, lookup.QueryCount);
        result.PreparationElapsed = preparationWatch.Elapsed;
        var transactionWatch = Stopwatch.StartNew();

        using var connection = DatabaseService.CreateConnection();
        connection.Open();
        result.ConnectionsUsed = 1;
        using var transaction = connection.BeginTransaction();
        result.TransactionsUsed = 1;
        try
        {
            using var insertCommand = CreateInsertCommand(connection, transaction);
            using var updateCommand = CreateUpdateCommand(connection, transaction);
            using var auditCommand = CreateAuditCommand(connection, transaction);
            using var importLogCommand = CreateImportLogCommand(connection, transaction);

            ExecuteAudit(
                auditCommand,
                "ExcelImportStarted",
                "Import",
                AuditLogService.ResultSuccess,
                $"Excel import save started for {rows.Count:N0} preview row(s).",
                correlationId);
            result.LoggingExecutions++;

            var fileResults = CreateFileResults(rows, previewErrors);
            for (var index = 0; index < plan.Count; index++)
            {
                var item = plan[index];
                var fileResult = fileResults[item.Row.SourceFileName];
                switch (item.Action)
                {
                    case StudentImportAction.Insert:
                        ExecuteInsert(insertCommand, item.Row.ToStudent(schoolYear));
                        result.InsertExecutions++;
                        result.NewRecords++;
                        result.SuccessfulImports++;
                        fileResult.NewRecords++;
                        fileResult.SuccessfulImports++;
                        ExecuteAudit(auditCommand, "StudentCreated", "Student", AuditLogService.ResultSuccess,
                            "Student record created.", correlationId, "Student", item.Row.Lrn);
                        result.LoggingExecutions++;
                        break;

                    case StudentImportAction.Update:
                        ExecuteUpdate(updateCommand, item.Row, schoolYear);
                        result.UpdateExecutions++;
                        result.Duplicates++;
                        result.UpdatedRecords++;
                        result.SuccessfulImports++;
                        fileResult.Duplicates++;
                        fileResult.UpdatedRecords++;
                        fileResult.SuccessfulImports++;
                        ExecuteAudit(auditCommand, "StudentUpdated", "Student", AuditLogService.ResultSuccess,
                            "Student record updated.", correlationId, "Student", item.Row.Lrn);
                        ExecuteAudit(auditCommand, "DuplicateRecordUpdated", "Import", AuditLogService.ResultSuccess,
                            "Duplicate student record updated during import.", correlationId, "Student", item.Row.Lrn);
                        result.LoggingExecutions += 2;
                        break;

                    case StudentImportAction.Unchanged:
                        result.Duplicates++;
                        result.UnchangedRecords++;
                        fileResult.Duplicates++;
                        fileResult.UnchangedRecords++;
                        ExecuteAudit(auditCommand, "DuplicateRecordUnchanged", "Import", AuditLogService.ResultSuccess,
                            "Duplicate student record was unchanged and was not written.", correlationId, "Student", item.Row.Lrn);
                        result.LoggingExecutions++;
                        break;

                    case StudentImportAction.SkipDuplicate:
                        result.Duplicates++;
                        result.SkippedDuplicates++;
                        fileResult.Duplicates++;
                        fileResult.SkippedDuplicates++;
                        ExecuteAudit(auditCommand, "DuplicateRecordSkipped", "Import", AuditLogService.ResultSuccess,
                            "Duplicate student record skipped during import.", correlationId, "Student", item.Row.Lrn);
                        result.LoggingExecutions++;
                        break;
                }

                options?.AfterPlannedRow?.Invoke(index + 1);
            }

            foreach (var fileResult in fileResults)
            {
                ExecuteImportLog(importLogCommand, fileResult.Key, schoolYear, fileResult.Value);
                result.LoggingExecutions++;
            }

            ExecuteAudit(
                auditCommand,
                "ExcelImportCompleted",
                "Import",
                result.Errors == 0 ? AuditLogService.ResultSuccess : AuditLogService.ResultFailure,
                $"Excel import completed: {result.SuccessfulImports:N0} saved, {result.Duplicates:N0} duplicate(s), {result.Errors:N0} error(s).",
                correlationId);
            result.LoggingExecutions++;

            transaction.Commit();
        }
        catch
        {
            transaction.Rollback();
            throw;
        }

        transactionWatch.Stop();
        totalWatch.Stop();
        result.TransactionElapsed = transactionWatch.Elapsed;
        result.TotalElapsed = totalWatch.Elapsed;
        progress?.Report(new ImportOperationProgress
        {
            Message = "Import complete.",
            Processed = rows.Count,
            Total = rows.Count,
            CanCancel = false
        });
        return result;
    }

    internal static bool ImportFieldsEqual(ExcelStudentPreviewRow row, Student existing, string schoolYear)
    {
        return Same(row.Fullname, existing.Fullname) &&
               Same(row.Address, existing.Address) &&
               Same(row.Sex, existing.Sex) &&
               Same(row.BirthDate, existing.BirthDate) &&
               Same(row.TrackCode, existing.TrackCode) &&
               Same(row.Guardian, existing.Guardian) &&
               Same(row.Year1, existing.Year1) &&
               Same(row.Y1Section, existing.Y1Section) &&
               Same(row.Year2, existing.Year2) &&
               Same(row.Y2Section, existing.Y2Section) &&
               Same(row.Year3, existing.Year3) &&
               Same(row.Y3Section, existing.Y3Section) &&
               Same(row.Year4, existing.Year4) &&
               Same(row.Y4Section, existing.Y4Section) &&
               Same(schoolYear, existing.SchoolYear, StringComparison.OrdinalIgnoreCase);
    }

    private static ImportSaveResult CreateResult(
        IReadOnlyList<ExcelStudentPreviewRow> rows,
        IReadOnlyList<ImportErrorRow> previewErrors,
        int queryCount)
    {
        return new ImportSaveResult
        {
            TotalRows = rows.Count,
            Errors = previewErrors.Count,
            ExistingLrnQueries = queryCount
        };
    }

    private static Dictionary<string, ImportSaveResult> CreateFileResults(
        IReadOnlyList<ExcelStudentPreviewRow> rows,
        IReadOnlyList<ImportErrorRow> previewErrors)
    {
        var results = rows.Select(row => row.SourceFileName)
            .Concat(previewErrors.Select(error => error.SourceFileName))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToDictionary(fileName => fileName, _ => new ImportSaveResult(), StringComparer.OrdinalIgnoreCase);

        foreach (var group in rows.GroupBy(row => row.SourceFileName, StringComparer.OrdinalIgnoreCase))
        {
            results[group.Key].TotalRows = group.Count();
        }

        foreach (var group in previewErrors.GroupBy(error => error.SourceFileName, StringComparer.OrdinalIgnoreCase))
        {
            results[group.Key].Errors = group.Count();
        }

        return results;
    }

    private static SqliteCommand CreateInsertCommand(SqliteConnection connection, SqliteTransaction transaction)
    {
        var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            """
            INSERT INTO Students (
                Lrn, Fullname, Address, Sex, BirthDate, TrackCode, Guardian,
                Year1, Y1Section, Year2, Y2Section, Year3, Y3Section, Year4, Y4Section, SchoolYear,
                PhotoOriginalPath, PhotoProcessedPath, PhotoPreviewPath, SignaturePath, PhotoStatus, RecordStatus,
                CreatedAt, UpdatedAt
            ) VALUES (
                @Lrn, @Fullname, @Address, @Sex, @BirthDate, @TrackCode, @Guardian,
                @Year1, @Y1Section, @Year2, @Y2Section, @Year3, @Y3Section, @Year4, @Y4Section, @SchoolYear,
                NULL, NULL, NULL, NULL, 'No Photo', 'Active', @CreatedAt, @UpdatedAt
            );
            """;
        AddImportStudentParameters(command, includeCreatedAt: true);
        command.Prepare();
        return command;
    }

    private static SqliteCommand CreateUpdateCommand(SqliteConnection connection, SqliteTransaction transaction)
    {
        var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            """
            UPDATE Students
            SET Fullname = @Fullname,
                Address = @Address,
                Sex = @Sex,
                BirthDate = @BirthDate,
                TrackCode = @TrackCode,
                Guardian = @Guardian,
                Year1 = @Year1,
                Y1Section = @Y1Section,
                Year2 = @Year2,
                Y2Section = @Y2Section,
                Year3 = @Year3,
                Y3Section = @Y3Section,
                Year4 = @Year4,
                Y4Section = @Y4Section,
                SchoolYear = @SchoolYear,
                UpdatedAt = @UpdatedAt
            WHERE Lrn = @Lrn;
            """;
        AddImportStudentParameters(command, includeCreatedAt: false);
        command.Prepare();
        return command;
    }

    private static void AddImportStudentParameters(SqliteCommand command, bool includeCreatedAt)
    {
        foreach (var name in new[]
                 {
                     "@Lrn", "@Fullname", "@Address", "@Sex", "@BirthDate", "@TrackCode", "@Guardian",
                     "@Year1", "@Y1Section", "@Year2", "@Y2Section", "@Year3", "@Y3Section", "@Year4",
                     "@Y4Section", "@SchoolYear", "@UpdatedAt"
                 })
        {
            command.Parameters.Add(name, SqliteType.Text);
        }

        if (includeCreatedAt)
        {
            command.Parameters.Add("@CreatedAt", SqliteType.Text);
        }
    }

    private static void ExecuteInsert(SqliteCommand command, Student student)
    {
        var now = DateTime.UtcNow.ToString("O");
        SetStudentParameterValues(command, student, now);
        command.Parameters["@CreatedAt"].Value = now;
        command.ExecuteNonQuery();
    }

    private static void ExecuteUpdate(SqliteCommand command, ExcelStudentPreviewRow row, string schoolYear)
    {
        SetStudentParameterValues(command, row.ToStudent(schoolYear), DateTime.UtcNow.ToString("O"));
        command.ExecuteNonQuery();
    }

    private static void SetStudentParameterValues(SqliteCommand command, Student student, string updatedAt)
    {
        Set(command, "@Lrn", student.Lrn);
        Set(command, "@Fullname", student.Fullname);
        Set(command, "@Address", student.Address);
        Set(command, "@Sex", student.Sex);
        Set(command, "@BirthDate", student.BirthDate);
        Set(command, "@TrackCode", student.TrackCode);
        Set(command, "@Guardian", student.Guardian);
        Set(command, "@Year1", student.Year1);
        Set(command, "@Y1Section", student.Y1Section);
        Set(command, "@Year2", student.Year2);
        Set(command, "@Y2Section", student.Y2Section);
        Set(command, "@Year3", student.Year3);
        Set(command, "@Y3Section", student.Y3Section);
        Set(command, "@Year4", student.Year4);
        Set(command, "@Y4Section", student.Y4Section);
        Set(command, "@SchoolYear", student.SchoolYear);
        Set(command, "@UpdatedAt", updatedAt);
    }

    private static SqliteCommand CreateAuditCommand(SqliteConnection connection, SqliteTransaction transaction)
    {
        var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            """
            INSERT INTO AuditLogs (
                TimestampUtc, EventType, Category, Result, EntityType, EntityId, Actor, Summary, CorrelationId
            ) VALUES (
                @TimestampUtc, @EventType, @Category, @Result, @EntityType, @EntityId, @Actor, @Summary, @CorrelationId
            );
            """;
        foreach (var name in new[]
                 {
                     "@TimestampUtc", "@EventType", "@Category", "@Result", "@EntityType", "@EntityId", "@Actor",
                     "@Summary", "@CorrelationId"
                 })
        {
            command.Parameters.Add(name, SqliteType.Text);
        }

        command.Prepare();
        return command;
    }

    private static void ExecuteAudit(
        SqliteCommand command,
        string eventType,
        string category,
        string result,
        string summary,
        string correlationId,
        string? entityType = null,
        string? entityId = null)
    {
        Set(command, "@TimestampUtc", DateTime.UtcNow.ToString("O"));
        Set(command, "@EventType", eventType);
        Set(command, "@Category", category);
        Set(command, "@Result", result);
        Set(command, "@EntityType", entityType);
        Set(command, "@EntityId", entityId);
        Set(command, "@Actor", AuditLogService.CurrentActor);
        Set(command, "@Summary", summary.Length <= 600 ? summary : summary[..600]);
        Set(command, "@CorrelationId", correlationId);
        command.ExecuteNonQuery();
    }

    private static SqliteCommand CreateImportLogCommand(SqliteConnection connection, SqliteTransaction transaction)
    {
        var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            """
            INSERT INTO ImportLogs (
                FileName, SchoolYear, TotalRows, SuccessfulImports, Duplicates, Errors, ImportedAt
            ) VALUES (
                @FileName, @SchoolYear, @TotalRows, @SuccessfulImports, @Duplicates, @Errors, @ImportedAt
            );
            """;
        command.Parameters.Add("@FileName", SqliteType.Text);
        command.Parameters.Add("@SchoolYear", SqliteType.Text);
        command.Parameters.Add("@TotalRows", SqliteType.Integer);
        command.Parameters.Add("@SuccessfulImports", SqliteType.Integer);
        command.Parameters.Add("@Duplicates", SqliteType.Integer);
        command.Parameters.Add("@Errors", SqliteType.Integer);
        command.Parameters.Add("@ImportedAt", SqliteType.Text);
        command.Prepare();
        return command;
    }

    private static void ExecuteImportLog(SqliteCommand command, string fileName, string schoolYear, ImportSaveResult result)
    {
        Set(command, "@FileName", fileName);
        Set(command, "@SchoolYear", schoolYear);
        Set(command, "@TotalRows", result.TotalRows);
        Set(command, "@SuccessfulImports", result.SuccessfulImports);
        Set(command, "@Duplicates", result.Duplicates);
        Set(command, "@Errors", result.Errors);
        Set(command, "@ImportedAt", DateTime.UtcNow.ToString("O"));
        command.ExecuteNonQuery();
    }

    private static void Set(SqliteCommand command, string parameterName, object? value)
    {
        command.Parameters[parameterName].Value = value ?? DBNull.Value;
    }

    private static bool Same(string? left, string? right, StringComparison comparison = StringComparison.Ordinal)
    {
        return string.Equals(left?.Trim() ?? string.Empty, right?.Trim() ?? string.Empty, comparison);
    }

    private static Student ReadStudent(SqliteDataReader reader)
    {
        return new Student
        {
            Id = reader.GetInt32(reader.GetOrdinal("Id")),
            Lrn = ReadString(reader, "Lrn") ?? string.Empty,
            Fullname = ReadString(reader, "Fullname") ?? string.Empty,
            Address = ReadString(reader, "Address"),
            Sex = ReadString(reader, "Sex"),
            BirthDate = ReadString(reader, "BirthDate"),
            TrackCode = ReadString(reader, "TrackCode"),
            Guardian = ReadString(reader, "Guardian"),
            Year1 = ReadString(reader, "Year1"),
            Y1Section = ReadString(reader, "Y1Section"),
            Year2 = ReadString(reader, "Year2"),
            Y2Section = ReadString(reader, "Y2Section"),
            Year3 = ReadString(reader, "Year3"),
            Y3Section = ReadString(reader, "Y3Section"),
            Year4 = ReadString(reader, "Year4"),
            Y4Section = ReadString(reader, "Y4Section"),
            SchoolYear = ReadString(reader, "SchoolYear"),
            PhotoOriginalPath = ReadString(reader, "PhotoOriginalPath"),
            PhotoProcessedPath = ReadString(reader, "PhotoProcessedPath"),
            PhotoPreviewPath = ReadString(reader, "PhotoPreviewPath"),
            SignaturePath = ReadString(reader, "SignaturePath"),
            PhotoStatus = ReadString(reader, "PhotoStatus") ?? "No Photo",
            RecordStatus = ReadString(reader, "RecordStatus") ?? "Active",
            CreatedAt = ReadString(reader, "CreatedAt"),
            UpdatedAt = ReadString(reader, "UpdatedAt")
        };
    }

    private static string? ReadString(SqliteDataReader reader, string columnName)
    {
        var ordinal = reader.GetOrdinal(columnName);
        return reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);
    }
}

internal sealed record StudentImportLookupResult(
    IReadOnlyDictionary<string, Student> Students,
    int QueryCount);

internal sealed class StudentImportOptions
{
    public Action? BeforeTransaction { get; init; }
    public Action<int>? AfterPlannedRow { get; init; }
}

internal sealed record StudentImportPlanItem(
    ExcelStudentPreviewRow Row,
    Student? ExistingStudent,
    StudentImportAction Action);

internal enum StudentImportAction
{
    Insert,
    Update,
    Unchanged,
    SkipDuplicate
}
