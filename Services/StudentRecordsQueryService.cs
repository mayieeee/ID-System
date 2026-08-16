using Microsoft.Data.Sqlite;
using SchoolIdManagementSystem.Helpers;
using SchoolIdManagementSystem.Models;

namespace SchoolIdManagementSystem.Services;

public static class StudentRecordsQueryService
{
    internal static Action<StudentRecordsQueryObservation>? QueryObservedForTests { get; set; }

    internal const string SchoolYearSummarySql =
        """
        SELECT TRIM(SchoolYear) AS SchoolYear, COUNT(*) AS TotalStudents
        FROM Students
        WHERE COALESCE(RecordStatus, 'Active') <> 'Archived' COLLATE ORDINAL_NOCASE
          AND TRIM(COALESCE(SchoolYear, '')) <> ''
        GROUP BY TRIM(SchoolYear)
        """;

    internal const string SectionSummarySql =
        """
        WITH Memberships AS (
            SELECT TRIM(Year1) AS YearLevel, TRIM(Y1Section) AS SectionName, Fullname
            FROM Students
            WHERE COALESCE(RecordStatus, 'Active') <> 'Archived' COLLATE ORDINAL_NOCASE
              AND TRIM(COALESCE(SchoolYear, '')) = @SchoolYear COLLATE ORDINAL_NOCASE
              AND TRIM(COALESCE(Y1Section, '')) <> ''
            UNION ALL
            SELECT TRIM(Year2), TRIM(Y2Section), Fullname
            FROM Students
            WHERE COALESCE(RecordStatus, 'Active') <> 'Archived' COLLATE ORDINAL_NOCASE
              AND TRIM(COALESCE(SchoolYear, '')) = @SchoolYear COLLATE ORDINAL_NOCASE
              AND TRIM(COALESCE(Y2Section, '')) <> ''
            UNION ALL
            SELECT TRIM(Year3), TRIM(Y3Section), Fullname
            FROM Students
            WHERE COALESCE(RecordStatus, 'Active') <> 'Archived' COLLATE ORDINAL_NOCASE
              AND TRIM(COALESCE(SchoolYear, '')) = @SchoolYear COLLATE ORDINAL_NOCASE
              AND TRIM(COALESCE(Y3Section, '')) <> ''
            UNION ALL
            SELECT TRIM(Year4), TRIM(Y4Section), Fullname
            FROM Students
            WHERE COALESCE(RecordStatus, 'Active') <> 'Archived' COLLATE ORDINAL_NOCASE
              AND TRIM(COALESCE(SchoolYear, '')) = @SchoolYear COLLATE ORDINAL_NOCASE
              AND TRIM(COALESCE(Y4Section, '')) <> ''
        ),
        Ranked AS (
            SELECT YearLevel,
                   SectionName,
                   COUNT(*) OVER (
                       PARTITION BY YearLevel COLLATE ORDINAL_NOCASE, SectionName COLLATE ORDINAL_NOCASE
                   ) AS TotalStudents,
                   ROW_NUMBER() OVER (
                       PARTITION BY YearLevel COLLATE ORDINAL_NOCASE, SectionName COLLATE ORDINAL_NOCASE
                       ORDER BY student_name_sort_key(Fullname) COLLATE DOTNET_CURRENT,
                                Fullname COLLATE DOTNET_CURRENT
                   ) AS RowNumber
            FROM Memberships
        )
        SELECT YearLevel, SectionName, TotalStudents
        FROM Ranked
        WHERE RowNumber = 1;
        """;

    internal const string SectionStudentsSql =
        """
        SELECT *
        FROM Students
        WHERE COALESCE(RecordStatus, 'Active') <> 'Archived' COLLATE ORDINAL_NOCASE
          AND TRIM(COALESCE(SchoolYear, '')) = @SchoolYear COLLATE ORDINAL_NOCASE
          AND (
                (TRIM(COALESCE(Year1, '')) = @YearLevel COLLATE ORDINAL_NOCASE AND TRIM(COALESCE(Y1Section, '')) = @SectionName COLLATE ORDINAL_NOCASE)
             OR (TRIM(COALESCE(Year2, '')) = @YearLevel COLLATE ORDINAL_NOCASE AND TRIM(COALESCE(Y2Section, '')) = @SectionName COLLATE ORDINAL_NOCASE)
             OR (TRIM(COALESCE(Year3, '')) = @YearLevel COLLATE ORDINAL_NOCASE AND TRIM(COALESCE(Y3Section, '')) = @SectionName COLLATE ORDINAL_NOCASE)
             OR (TRIM(COALESCE(Year4, '')) = @YearLevel COLLATE ORDINAL_NOCASE AND TRIM(COALESCE(Y4Section, '')) = @SectionName COLLATE ORDINAL_NOCASE)
          );
        """;

    public static List<SchoolYearFolder> GetSchoolYearFolders()
    {
        using var connection = CreateRecordsConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = SchoolYearSummarySql;
        using var reader = command.ExecuteReader();
        var folders = new List<SchoolYearFolder>();
        while (reader.Read())
        {
            folders.Add(new SchoolYearFolder(reader.GetString(0), reader.GetInt32(1)));
        }

        folders = folders
            .OrderByDescending(folder => folder.SchoolYear)
            .ToList();
        Observe(StudentRecordsQueryKind.SchoolYears, folders.Count);
        return folders;
    }

    public static List<SectionFolder> GetSectionFolders(string schoolYear)
    {
        if (string.IsNullOrWhiteSpace(schoolYear))
        {
            return [];
        }

        using var connection = CreateRecordsConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = SectionSummarySql;
        command.Parameters.Add(DatabaseService.Parameter("@SchoolYear", schoolYear.Trim()));
        using var reader = command.ExecuteReader();
        var folders = new List<SectionFolder>();
        while (reader.Read())
        {
            folders.Add(new SectionFolder(
                schoolYear.Trim(),
                reader.IsDBNull(0) ? string.Empty : reader.GetString(0),
                reader.GetString(1),
                reader.GetInt32(2)));
        }

        folders = folders
            .OrderBy(folder => folder.YearLevel)
            .ThenBy(folder => folder.SectionName)
            .ToList();
        Observe(StudentRecordsQueryKind.Sections, folders.Count);
        return folders;
    }

    public static List<Student> GetStudentsBySection(string schoolYear, string yearLevel, string sectionName)
    {
        if (string.IsNullOrWhiteSpace(schoolYear) || string.IsNullOrWhiteSpace(sectionName))
        {
            return [];
        }

        var students = StudentService.QueryStudentsForRecords(
                SectionStudentsSql,
                DatabaseService.Parameter("@SchoolYear", schoolYear.Trim()),
                DatabaseService.Parameter("@YearLevel", yearLevel.Trim()),
                DatabaseService.Parameter("@SectionName", sectionName.Trim()))
            .OrderBy(student => StudentNameSorter.SortKey(student.Fullname))
            .ThenBy(student => student.Fullname)
            .ToList();
        Observe(StudentRecordsQueryKind.SectionStudents, students.Count);
        return students;
    }

    public static List<SectionFolder> GetRecentSectionFolders(IReadOnlyList<SectionFolder> requestedSections)
    {
        if (requestedSections.Count == 0)
        {
            return [];
        }

        var requested = requestedSections.Take(5).ToArray();
        var query = BuildRecentSectionsQuery(requested);
        using var connection = CreateRecordsConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = query.Sql;
        command.Parameters.AddRange(query.Parameters);
        using var reader = command.ExecuteReader();
        var folders = new List<SectionFolder>();
        while (reader.Read())
        {
            folders.Add(new SectionFolder(
                reader.GetString(1),
                reader.GetString(2),
                reader.GetString(3),
                reader.GetInt32(4)));
        }

        Observe(StudentRecordsQueryKind.RecentSections, folders.Count);
        return folders;
    }

    private static RecentSectionsQuery BuildRecentSectionsQuery(IReadOnlyList<SectionFolder> requested)
    {
        var values = new List<string>(requested.Count);
        var parameters = new List<SqliteParameter>(requested.Count * 4);
        for (var index = 0; index < requested.Count; index++)
        {
            values.Add($"(@Position{index}, @SchoolYear{index}, @YearLevel{index}, @SectionName{index})");
            parameters.Add(DatabaseService.Parameter($"@Position{index}", index));
            parameters.Add(DatabaseService.Parameter($"@SchoolYear{index}", requested[index].SchoolYear.Trim()));
            parameters.Add(DatabaseService.Parameter($"@YearLevel{index}", requested[index].YearLevel.Trim()));
            parameters.Add(DatabaseService.Parameter($"@SectionName{index}", requested[index].SectionName.Trim()));
        }

        var sql = $"""
            WITH Requested(Position, SchoolYear, YearLevel, SectionName) AS (
                VALUES {string.Join(", ", values)}
            ),
            Memberships AS (
                SELECT Id AS StudentId, Fullname, TRIM(SchoolYear) AS SchoolYear, TRIM(Year1) AS YearLevel, TRIM(Y1Section) AS SectionName
                FROM Students
                WHERE COALESCE(RecordStatus, 'Active') <> 'Archived' COLLATE ORDINAL_NOCASE AND TRIM(COALESCE(Y1Section, '')) <> ''
                UNION ALL
                SELECT Id, Fullname, TRIM(SchoolYear), TRIM(Year2), TRIM(Y2Section)
                FROM Students
                WHERE COALESCE(RecordStatus, 'Active') <> 'Archived' COLLATE ORDINAL_NOCASE AND TRIM(COALESCE(Y2Section, '')) <> ''
                UNION ALL
                SELECT Id, Fullname, TRIM(SchoolYear), TRIM(Year3), TRIM(Y3Section)
                FROM Students
                WHERE COALESCE(RecordStatus, 'Active') <> 'Archived' COLLATE ORDINAL_NOCASE AND TRIM(COALESCE(Y3Section, '')) <> ''
                UNION ALL
                SELECT Id, Fullname, TRIM(SchoolYear), TRIM(Year4), TRIM(Y4Section)
                FROM Students
                WHERE COALESCE(RecordStatus, 'Active') <> 'Archived' COLLATE ORDINAL_NOCASE AND TRIM(COALESCE(Y4Section, '')) <> ''
            ),
            Ranked AS (
                SELECT r.Position,
                       m.SchoolYear,
                       m.YearLevel,
                       m.SectionName,
                       COUNT(*) OVER (PARTITION BY r.Position) AS TotalStudents,
                       ROW_NUMBER() OVER (
                           PARTITION BY r.Position
                           ORDER BY student_name_sort_key(m.Fullname) COLLATE DOTNET_CURRENT,
                                    m.Fullname COLLATE DOTNET_CURRENT
                       ) AS RowNumber
                FROM Requested r
                JOIN Memberships m
                  ON m.SchoolYear = r.SchoolYear COLLATE ORDINAL_NOCASE
                 AND m.YearLevel = r.YearLevel COLLATE ORDINAL_NOCASE
                 AND m.SectionName = r.SectionName COLLATE ORDINAL_NOCASE
            )
            SELECT Position, SchoolYear, YearLevel, SectionName, TotalStudents
            FROM Ranked
            WHERE RowNumber = 1
            ORDER BY Position;
            """;
        return new RecentSectionsQuery(sql, parameters.ToArray());
    }

    internal static IReadOnlyList<string> ExplainSchoolYearPlan()
    {
        return Explain(SchoolYearSummarySql);
    }

    internal static IReadOnlyList<string> ExplainSectionSummaryPlan(string schoolYear)
    {
        return Explain(SectionSummarySql, DatabaseService.Parameter("@SchoolYear", schoolYear.Trim()));
    }

    internal static IReadOnlyList<string> ExplainSectionStudentsPlan(string schoolYear, string yearLevel, string sectionName)
    {
        return Explain(
            SectionStudentsSql,
            DatabaseService.Parameter("@SchoolYear", schoolYear.Trim()),
            DatabaseService.Parameter("@YearLevel", yearLevel.Trim()),
            DatabaseService.Parameter("@SectionName", sectionName.Trim()));
    }

    internal static IReadOnlyList<string> ExplainRecentSectionsPlan(IReadOnlyList<SectionFolder> requestedSections)
    {
        if (requestedSections.Count == 0)
        {
            return [];
        }

        var query = BuildRecentSectionsQuery(requestedSections.Take(5).ToArray());
        return Explain(query.Sql, query.Parameters);
    }

    private static IReadOnlyList<string> Explain(string sql, params SqliteParameter[] parameters)
    {
        using var connection = CreateRecordsConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "EXPLAIN QUERY PLAN " + sql;
        command.Parameters.AddRange(parameters);
        using var reader = command.ExecuteReader();
        var details = new List<string>();
        while (reader.Read())
        {
            details.Add(reader.GetString(3));
        }

        return details;
    }

    private static void Observe(StudentRecordsQueryKind kind, int rowsMaterialized)
    {
        QueryObservedForTests?.Invoke(new StudentRecordsQueryObservation(kind, rowsMaterialized));
    }

    private static SqliteConnection CreateRecordsConnection()
    {
        return DatabaseService.CreateConnection();
    }

    private sealed record RecentSectionsQuery(string Sql, SqliteParameter[] Parameters);
}

internal sealed record StudentRecordsQueryObservation(StudentRecordsQueryKind Kind, int RowsMaterialized);

internal enum StudentRecordsQueryKind
{
    SchoolYears,
    Sections,
    SectionStudents,
    RecentSections
}
