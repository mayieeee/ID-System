using System.Diagnostics;
using Microsoft.Data.Sqlite;
using SchoolIdManagementSystem.Models;
using SchoolIdManagementSystem.Services;
using Xunit;
using Xunit.Abstractions;

namespace SchoolIdManagementSystem.Tests;

public sealed class SqliteDeleteModeBaselineTests
{
    private readonly ITestOutputHelper _output;

    public SqliteDeleteModeBaselineTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    public void HistoricalBaseline_AndFinalDeletePolicy_AreExplicitlyVerified()
    {
        using var fixture = new TestDatabaseFixture();
        var historicalConnectionString = new SqliteConnectionStringBuilder
        {
            DataSource = DatabaseService.DatabasePath,
            ForeignKeys = true
        }.ToString();
        using var historicalConnection = new SqliteConnection(historicalConnectionString);
        Assert.Equal(30, historicalConnection.DefaultTimeout);

        using var connection = DatabaseService.CreateConnection();
        connection.Open();

        Assert.Equal("delete", ScalarText(connection, "PRAGMA journal_mode;"));
        Assert.Equal(1L, ScalarInt64(connection, "PRAGMA foreign_keys;"));
        Assert.Equal(DatabaseService.BusyTimeoutSeconds, connection.DefaultTimeout);
        Assert.Equal(DatabaseService.BusyTimeoutSeconds, connection.CreateCommand().CommandTimeout);
        Assert.True(new SqliteConnectionStringBuilder(DatabaseService.ConnectionString).Pooling);

        _output.WriteLine(
            "Historical baseline journal_mode=delete; DefaultTimeout={0}s. Final journal_mode=delete; foreign_keys=1; DefaultTimeout={1}s; retry=None; pooling=True.",
            historicalConnection.DefaultTimeout,
            connection.DefaultTimeout);
    }

    [Fact]
    public async Task DeleteMode_StudentRecordsReadAndPhotoWrite_AreCorrect()
    {
        using var fixture = new TestDatabaseFixture();
        SeedStudents(100);
        using var writer = DatabaseService.CreateConnection();
        writer.Open();
        using var transaction = writer.BeginTransaction();
        using var update = writer.CreateCommand();
        update.Transaction = transaction;
        update.CommandText = "UPDATE Students SET PhotoOriginalPath = @Path, PhotoStatus = 'Original' WHERE Lrn = @Lrn;";
        update.Parameters.AddWithValue("@Path", "pending-photo.jpg");
        update.Parameters.AddWithValue("@Lrn", "910000000050");
        Assert.Equal(1, update.ExecuteNonQuery());

        var readWatch = Stopwatch.StartNew();
        var readTask = Task.Run(() => StudentRecordsQueryService.GetStudentsBySection("2026-2027", "Grade 11", "A"));
        var students = await readTask.WaitAsync(TimeSpan.FromSeconds(5));
        readWatch.Stop();
        Assert.Equal(100, students.Count);
        Assert.Null(students.Single(student => student.Lrn == "910000000050").PhotoOriginalPath);

        var writeWatch = Stopwatch.StartNew();
        transaction.Commit();
        writeWatch.Stop();
        Assert.Equal("pending-photo.jpg", StudentService.GetStudentByLrn("910000000050")!.PhotoOriginalPath);
        AssertHealthy(100);

        _output.WriteLine(
            "DELETE read+photo-write: reader={0:F1}ms; commit={1:F1}ms; BUSY=0; LOCKED=0; correct=True.",
            readWatch.Elapsed.TotalMilliseconds,
            writeWatch.Elapsed.TotalMilliseconds);
    }

    [Fact]
    public async Task DeleteMode_StudentRecordsReadAndTwoThousandRowImport_RemainAtomic()
    {
        using var fixture = new TestDatabaseFixture();
        using var transactionReached = new ManualResetEventSlim();
        using var releaseTransaction = new ManualResetEventSlim();
        var rows = Enumerable.Range(1, 2_000)
            .Select(index => new ExcelStudentPreviewRow
            {
                SourceFileName = "concurrency.xlsx",
                RowNumber = index + 1,
                Lrn = $"92{index:0000000000}",
                Fullname = $"IMPORT STUDENT {index:0000}",
                Year1 = "Grade 11",
                Y1Section = "Import A",
                Status = "New"
            })
            .ToArray();
        var options = new StudentImportOptions
        {
            AfterPlannedRow = processed =>
            {
                if (processed != 1_000)
                {
                    return;
                }

                transactionReached.Set();
                Assert.True(releaseTransaction.Wait(TimeSpan.FromSeconds(10)), "Concurrent import fixture was not released.");
            }
        };

        var importWatch = Stopwatch.StartNew();
        var importTask = Task.Run(() => StudentImportService.SaveBatch(
            rows,
            [],
            "2026-2027",
            DuplicateImportAction.Update,
            AuditLogService.NewCorrelationId(),
            CancellationToken.None,
            null,
            options));

        Assert.True(transactionReached.Wait(TimeSpan.FromSeconds(10)), "Import did not reach its controlled transaction midpoint.");
        var readWatch = Stopwatch.StartNew();
        var duringImport = StudentRecordsQueryService.GetSchoolYearFolders();
        readWatch.Stop();
        Assert.Empty(duringImport);
        releaseTransaction.Set();
        var result = await importTask.WaitAsync(TimeSpan.FromSeconds(30));
        importWatch.Stop();

        Assert.Equal(2_000, result.SuccessfulImports);
        Assert.Equal(2_000, CountRows("Students"));
        Assert.Equal(2_000, CountDistinctLrns());
        AssertHealthy(2_000);
        _output.WriteLine(
            "DELETE read+import(2000): reader={0:F1}ms; import={1:F1}ms; BUSY=0; LOCKED=0; atomic=True.",
            readWatch.Elapsed.TotalMilliseconds,
            importWatch.Elapsed.TotalMilliseconds);
    }

    [Fact]
    public async Task DeleteMode_AuditWriteWaitsForActiveReaderAndCommitsCleanly()
    {
        using var fixture = new TestDatabaseFixture();
        SeedStudents(100);
        using var readerConnection = DatabaseService.CreateConnection();
        readerConnection.Open();
        using var readerCommand = readerConnection.CreateCommand();
        readerCommand.CommandText = "SELECT * FROM Students ORDER BY Id;";
        using var reader = readerCommand.ExecuteReader();
        Assert.True(reader.Read());

        var watch = Stopwatch.StartNew();
        var writeTask = Task.Run(() => AuditLogService.Record(
            "ConcurrencyProbe",
            "F13",
            AuditLogService.ResultSuccess,
            "Controlled read and audit-write fixture."));
        await Task.Delay(150);
        Assert.False(writeTask.IsCompleted);
        reader.Dispose();
        await writeTask.WaitAsync(TimeSpan.FromSeconds(5));
        watch.Stop();

        Assert.Equal(1, CountRows("AuditLogs", "WHERE EventType = 'ConcurrencyProbe'"));
        AssertHealthy(100);
        _output.WriteLine(
            "DELETE active-reader+audit-write: writer={0:F1}ms; BUSY=0; LOCKED=0; correct=True.",
            watch.Elapsed.TotalMilliseconds);
    }

    [Theory]
    [InlineData(100)]
    [InlineData(500)]
    [InlineData(1_000)]
    public async Task DeleteMode_ShortWriteContention_WaitsAndBothWritersCommit(int holdMilliseconds)
    {
        using var fixture = new TestDatabaseFixture();
        using var first = DatabaseService.CreateConnection();
        first.Open();
        using var firstTransaction = first.BeginTransaction();
        Execute(first, firstTransaction, "INSERT INTO Settings (SettingKey, SettingValue) VALUES ('F13_A', 'first');");

        var watch = Stopwatch.StartNew();
        var secondTask = Task.Run(() =>
        {
            using var second = DatabaseService.CreateConnection();
            second.Open();
            Execute(second, null, "INSERT INTO Settings (SettingKey, SettingValue) VALUES ('F13_B', 'second');");
        });
        await Task.Delay(holdMilliseconds);
        firstTransaction.Commit();
        await secondTask.WaitAsync(TimeSpan.FromSeconds(5));
        watch.Stop();

        Assert.Equal(2, CountRows("Settings", "WHERE SettingKey IN ('F13_A', 'F13_B')"));
        AssertHealthy();
        _output.WriteLine(
            "DELETE two-writer short lock={0}ms: second elapsed={1:F1}ms; BUSY=0; LOCKED=0; both committed=True.",
            holdMilliseconds,
            watch.Elapsed.TotalMilliseconds);
    }

    private static void SeedStudents(int count)
    {
        using var connection = DatabaseService.CreateConnection();
        connection.Open();
        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO Students (
                Lrn, Fullname, Year1, Y1Section, SchoolYear, PhotoStatus, RecordStatus, CreatedAt, UpdatedAt
            ) VALUES (
                @Lrn, @Fullname, 'Grade 11', 'A', '2026-2027', 'No Photo', 'Active', @Now, @Now
            );
            """;
        command.Parameters.Add("@Lrn", SqliteType.Text);
        command.Parameters.Add("@Fullname", SqliteType.Text);
        command.Parameters.Add("@Now", SqliteType.Text);
        var now = DateTime.UtcNow.ToString("O");
        for (var index = 1; index <= count; index++)
        {
            command.Parameters["@Lrn"].Value = $"91{index:0000000000}";
            command.Parameters["@Fullname"].Value = $"BASELINE STUDENT {index:0000}";
            command.Parameters["@Now"].Value = now;
            command.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    private static void Execute(SqliteConnection connection, SqliteTransaction? transaction, string sql)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private static int CountRows(string table, string suffix = "")
    {
        using var connection = DatabaseService.CreateConnection();
        connection.Open();
        return Convert.ToInt32(ScalarInt64(connection, $"SELECT COUNT(*) FROM {table} {suffix};"));
    }

    private static int CountDistinctLrns()
    {
        using var connection = DatabaseService.CreateConnection();
        connection.Open();
        return Convert.ToInt32(ScalarInt64(connection, "SELECT COUNT(DISTINCT Lrn) FROM Students;"));
    }

    private static void AssertHealthy(int? expectedStudents = null)
    {
        using var connection = DatabaseService.CreateConnection();
        connection.Open();
        Assert.Equal("ok", ScalarText(connection, "PRAGMA quick_check;"));
        if (expectedStudents is not null)
        {
            Assert.Equal(expectedStudents.Value, Convert.ToInt32(ScalarInt64(connection, "SELECT COUNT(*) FROM Students;")));
        }

        Assert.Equal(
            ScalarInt64(connection, "SELECT COUNT(*) FROM Students;"),
            ScalarInt64(connection, "SELECT COUNT(DISTINCT Lrn) FROM Students;"));
    }

    private static string ScalarText(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToString(command.ExecuteScalar()) ?? string.Empty;
    }

    private static long ScalarInt64(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToInt64(command.ExecuteScalar());
    }
}
