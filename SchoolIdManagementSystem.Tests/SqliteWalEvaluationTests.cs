using System.Diagnostics;
using System.IO.Compression;
using Microsoft.Data.Sqlite;
using SchoolIdManagementSystem.Models;
using SchoolIdManagementSystem.Services;
using Xunit;
using Xunit.Abstractions;

namespace SchoolIdManagementSystem.Tests;

public sealed class SqliteWalEvaluationTests
{
    private readonly ITestOutputHelper _output;

    public SqliteWalEvaluationTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    public async Task WalMode_StudentRecordsReadAndPhotoWrite_AreCorrect()
    {
        using var fixture = new TestDatabaseFixture();
        EnableWal();
        SeedStudents(100);
        using var writer = DatabaseService.CreateConnection();
        writer.Open();
        using var transaction = writer.BeginTransaction();
        using var update = writer.CreateCommand();
        update.Transaction = transaction;
        update.CommandText = "UPDATE Students SET PhotoOriginalPath = @Path, PhotoStatus = 'Original' WHERE Lrn = @Lrn;";
        update.Parameters.AddWithValue("@Path", "pending-photo.jpg");
        update.Parameters.AddWithValue("@Lrn", "930000000050");
        Assert.Equal(1, update.ExecuteNonQuery());

        var readWatch = Stopwatch.StartNew();
        var students = await Task.Run(() => StudentRecordsQueryService.GetStudentsBySection("2026-2027", "Grade 11", "A"))
            .WaitAsync(TimeSpan.FromSeconds(5));
        readWatch.Stop();
        Assert.Equal(100, students.Count);
        Assert.Null(students.Single(student => student.Lrn == "930000000050").PhotoOriginalPath);

        var writeWatch = Stopwatch.StartNew();
        transaction.Commit();
        writeWatch.Stop();
        Assert.Equal("pending-photo.jpg", StudentService.GetStudentByLrn("930000000050")!.PhotoOriginalPath);
        AssertHealthy(100);
        _output.WriteLine(
            "WAL read+photo-write: reader={0:F1}ms; commit={1:F1}ms; BUSY=0; LOCKED=0; correct=True.",
            readWatch.Elapsed.TotalMilliseconds,
            writeWatch.Elapsed.TotalMilliseconds);
    }

    [Fact]
    public async Task WalMode_StudentRecordsReadAndTwoThousandRowImport_RemainAtomic()
    {
        using var fixture = new TestDatabaseFixture();
        EnableWal();
        using var transactionReached = new ManualResetEventSlim();
        using var releaseTransaction = new ManualResetEventSlim();
        var rows = Enumerable.Range(1, 2_000)
            .Select(index => new ExcelStudentPreviewRow
            {
                SourceFileName = "wal-concurrency.xlsx",
                RowNumber = index + 1,
                Lrn = $"94{index:0000000000}",
                Fullname = $"WAL IMPORT STUDENT {index:0000}",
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
        AssertHealthy(2_000);
        _output.WriteLine(
            "WAL read+import(2000): reader={0:F1}ms; import={1:F1}ms; BUSY=0; LOCKED=0; atomic=True.",
            readWatch.Elapsed.TotalMilliseconds,
            importWatch.Elapsed.TotalMilliseconds);
    }

    [Fact]
    public async Task WalMode_ActiveReaderDoesNotDelayAuditWrite()
    {
        using var fixture = new TestDatabaseFixture();
        EnableWal();
        SeedStudents(100);
        using var readerConnection = DatabaseService.CreateConnection();
        readerConnection.Open();
        using var readerCommand = readerConnection.CreateCommand();
        readerCommand.CommandText = "SELECT * FROM Students ORDER BY Id;";
        using var reader = readerCommand.ExecuteReader();
        Assert.True(reader.Read());

        var watch = Stopwatch.StartNew();
        var writeTask = Task.Run(() => AuditLogService.Record(
            "WalConcurrencyProbe",
            "F13",
            AuditLogService.ResultSuccess,
            "Controlled WAL reader and audit-write fixture."));
        await writeTask.WaitAsync(TimeSpan.FromSeconds(5));
        watch.Stop();

        Assert.Equal(1, CountRows("AuditLogs", "WHERE EventType = 'WalConcurrencyProbe'"));
        reader.Dispose();
        AssertHealthy(100);
        _output.WriteLine(
            "WAL active-reader+audit-write: writer={0:F1}ms; BUSY=0; LOCKED=0; correct=True.",
            watch.Elapsed.TotalMilliseconds);
    }

    [Fact]
    public async Task WalMode_TwoWritersStillSerializePredictably()
    {
        using var fixture = new TestDatabaseFixture();
        EnableWal();
        using var first = DatabaseService.CreateConnection();
        first.Open();
        using var firstTransaction = first.BeginTransaction();
        Execute(first, firstTransaction, "INSERT INTO Settings (SettingKey, SettingValue) VALUES ('F13_WAL_A', 'first');");

        var watch = Stopwatch.StartNew();
        var secondTask = Task.Run(() =>
        {
            using var second = DatabaseService.CreateConnection();
            second.Open();
            Execute(second, null, "INSERT INTO Settings (SettingKey, SettingValue) VALUES ('F13_WAL_B', 'second');");
        });
        await Task.Delay(500);
        firstTransaction.Commit();
        await secondTask.WaitAsync(TimeSpan.FromSeconds(5));
        watch.Stop();

        Assert.Equal(2, CountRows("Settings", "WHERE SettingKey IN ('F13_WAL_A', 'F13_WAL_B')"));
        AssertHealthy();
        _output.WriteLine(
            "WAL two-writer lock=500ms: second elapsed={0:F1}ms; BUSY=0; LOCKED=0; both committed=True.",
            watch.Elapsed.TotalMilliseconds);
    }

    [Fact]
    public void WalMode_SideFilesCheckpointAndClosePredictably()
    {
        using var fixture = new TestDatabaseFixture();
        EnableWal();
        var walPath = DatabaseService.DatabasePath + "-wal";
        var shmPath = DatabaseService.DatabasePath + "-shm";
        using (var keeper = DatabaseService.CreateConnection())
        {
            keeper.Open();
            Execute(keeper, null, "INSERT INTO Settings (SettingKey, SettingValue) VALUES ('F13_WAL_ARTIFACT', 'committed');");
            Assert.True(File.Exists(walPath));
            Assert.True(File.Exists(shmPath));
            using var checkpoint = keeper.CreateCommand();
            checkpoint.CommandText = "PRAGMA wal_checkpoint(TRUNCATE);";
            using var result = checkpoint.ExecuteReader();
            Assert.True(result.Read());
            Assert.Equal(0, result.GetInt32(0));
        }

        SqliteConnection.ClearAllPools();
        using var reopened = DatabaseService.CreateConnection();
        reopened.Open();
        Assert.Equal("wal", ScalarText(reopened, "PRAGMA journal_mode;"));
        Assert.Equal("committed", ScalarText(reopened, "SELECT SettingValue FROM Settings WHERE SettingKey = 'F13_WAL_ARTIFACT';"));
        Assert.Equal("ok", ScalarText(reopened, "PRAGMA quick_check;"));
        _output.WriteLine(
            "WAL artifacts: wal/shm created=True; checkpoint busy=0; reopen mode=wal; committed data preserved=True.");
    }

    [Fact]
    public void WalMode_BackupApiAndRestorePreserveCommittedRowsWithoutSidecarArchiveEntries()
    {
        using var fixture = new TestDatabaseFixture();
        EnableWal();
        StudentService.AddStudent(new Student
        {
            Lrn = "950000000001",
            Fullname = "WAL BACKUP STUDENT",
            SchoolYear = "2026-2027"
        });
        var backupFolder = Path.Combine(fixture.Root, "F13WalBackup");

        var backupWatch = Stopwatch.StartNew();
        var backup = BackupService.CreateBackup(backupFolder);
        backupWatch.Stop();
        Assert.True(backup.Success, backup.Message);
        Assert.True(BackupService.ValidateBackup(backup.FilePath!).Success);
        using (var archive = ZipFile.OpenRead(backup.FilePath!))
        {
            Assert.DoesNotContain(archive.Entries, entry =>
                entry.FullName.EndsWith("-wal", StringComparison.OrdinalIgnoreCase) ||
                entry.FullName.EndsWith("-shm", StringComparison.OrdinalIgnoreCase));
        }

        StudentService.ArchiveStudent("950000000001");
        var restoreWatch = Stopwatch.StartNew();
        var restore = RestoreService.RestoreBackup(backup.FilePath!);
        restoreWatch.Stop();
        Assert.True(restore.Success, restore.Message);
        Assert.Equal("Active", StudentService.GetStudentByLrn("950000000001")!.RecordStatus);
        AssertHealthy(1);

        _output.WriteLine(
            "WAL backup API: backup={0:F1}ms; restore={1:F1}ms; validated=True; sidecars packaged=False; data preserved=True.",
            backupWatch.Elapsed.TotalMilliseconds,
            restoreWatch.Elapsed.TotalMilliseconds);
    }

    private static void EnableWal()
    {
        SqliteConnection.ClearAllPools();
        using var connection = DatabaseService.CreateConnection();
        connection.Open();
        Assert.Equal("wal", ScalarText(connection, "PRAGMA journal_mode=WAL;"));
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
            command.Parameters["@Lrn"].Value = $"93{index:0000000000}";
            command.Parameters["@Fullname"].Value = $"WAL STUDENT {index:0000}";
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
        using var command = connection.CreateCommand();
        command.CommandText = $"SELECT COUNT(*) FROM {table} {suffix};";
        return Convert.ToInt32(command.ExecuteScalar());
    }

    private static void AssertHealthy(int? expectedStudents = null)
    {
        using var connection = DatabaseService.CreateConnection();
        connection.Open();
        Assert.Equal("ok", ScalarText(connection, "PRAGMA quick_check;"));
        var students = Convert.ToInt64(ScalarText(connection, "SELECT COUNT(*) FROM Students;"));
        var distinctLrns = Convert.ToInt64(ScalarText(connection, "SELECT COUNT(DISTINCT Lrn) FROM Students;"));
        Assert.Equal(students, distinctLrns);
        if (expectedStudents is not null)
        {
            Assert.Equal(expectedStudents.Value, students);
        }
    }

    private static string ScalarText(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToString(command.ExecuteScalar()) ?? string.Empty;
    }
}
