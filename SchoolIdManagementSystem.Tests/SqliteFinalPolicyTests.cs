using System.Diagnostics;
using Microsoft.Data.Sqlite;
using SchoolIdManagementSystem.Models;
using SchoolIdManagementSystem.Services;
using Xunit;
using Xunit.Abstractions;

namespace SchoolIdManagementSystem.Tests;

public sealed class SqliteFinalPolicyTests
{
    private readonly ITestOutputHelper _output;

    public SqliteFinalPolicyTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(3, true)]
    [InlineData(5, true)]
    public async Task CandidateTimeouts_AreMeasuredAgainstOnePointSixSecondContention(
        int timeoutSeconds,
        bool expectSecondWriterToCommit)
    {
        using var fixture = new TestDatabaseFixture();
        using var first = DatabaseService.CreateConnection();
        first.Open();
        using var firstTransaction = first.BeginTransaction();
        Execute(first, firstTransaction, "INSERT INTO Settings (SettingKey, SettingValue) VALUES ('F13_TIMEOUT_A', 'first');");

        var watch = Stopwatch.StartNew();
        var secondTask = Task.Run(() =>
        {
            var builder = new SqliteConnectionStringBuilder(DatabaseService.ConnectionString)
            {
                DefaultTimeout = timeoutSeconds,
                Pooling = false
            };
            try
            {
                using var second = new SqliteConnection(builder.ToString());
                second.Open();
                Execute(second, null, "INSERT INTO Settings (SettingKey, SettingValue) VALUES ('F13_TIMEOUT_B', 'second');");
                return (Committed: true, ErrorCode: 0);
            }
            catch (SqliteException ex)
            {
                return (Committed: false, ErrorCode: ex.SqliteErrorCode);
            }
        });

        await Task.Delay(1_600);
        firstTransaction.Commit();
        var outcome = await secondTask.WaitAsync(TimeSpan.FromSeconds(8));
        watch.Stop();

        Assert.Equal(expectSecondWriterToCommit, outcome.Committed);
        Assert.Equal(expectSecondWriterToCommit ? 0 : 5, outcome.ErrorCode);
        Assert.Equal(expectSecondWriterToCommit ? 2 : 1, CountRows("Settings", "WHERE SettingKey LIKE 'F13_TIMEOUT_%'"));
        AssertHealthy();
        _output.WriteLine(
            "Candidate timeout={0}s; held=1600ms; elapsed={1:F1}ms; committed={2}; SQLiteCode={3}.",
            timeoutSeconds,
            watch.Elapsed.TotalMilliseconds,
            outcome.Committed,
            outcome.ErrorCode);
    }

    [Fact]
    public async Task ConfiguredThreeSecondTimeout_FailsCleanlyWithoutPartialCommit()
    {
        using var fixture = new TestDatabaseFixture();
        using var first = DatabaseService.CreateConnection();
        first.Open();
        using var firstTransaction = first.BeginTransaction();
        Execute(first, firstTransaction, "INSERT INTO Settings (SettingKey, SettingValue) VALUES ('F13_LONG_A', 'uncommitted');");

        var watch = Stopwatch.StartNew();
        var secondTask = Task.Run(() => Record.Exception(() => DatabaseService.ExecuteNonQuery(
            "INSERT INTO Settings (SettingKey, SettingValue) VALUES ('F13_LONG_B', 'must-not-commit');")));
        var exception = await secondTask.WaitAsync(TimeSpan.FromSeconds(8));
        watch.Stop();
        firstTransaction.Rollback();

        var failure = Assert.IsType<InvalidOperationException>(exception);
        var sqlite = Assert.IsType<SqliteException>(failure.InnerException);
        Assert.Equal(5, sqlite.SqliteErrorCode);
        Assert.Contains("database", failure.Message, StringComparison.OrdinalIgnoreCase);
        Assert.InRange(watch.Elapsed.TotalSeconds, 2.5, 6.0);
        Assert.Equal(0, CountRows("Settings", "WHERE SettingKey IN ('F13_LONG_A', 'F13_LONG_B')"));
        AssertHealthy();
        _output.WriteLine(
            "Configured timeout={0}s; elapsed={1:F2}s; SQLiteCode={2}; partial rows=0; clean failure=True.",
            DatabaseService.BusyTimeoutSeconds,
            watch.Elapsed.TotalSeconds,
            sqlite.SqliteErrorCode);
    }

    [Fact]
    public void FreshDatabaseAndExistingWalDatabase_AreSafelyEstablishedAsDelete()
    {
        using var fixture = new TestDatabaseFixture();
        Assert.Equal("delete", JournalMode());
        StudentService.AddStudent(new Student
        {
            Lrn = "960000000001",
            Fullname = "EXISTING POLICY STUDENT",
            SchoolYear = "2026-2027"
        });

        SqliteConnection.ClearAllPools();
        using (var connection = DatabaseService.CreateConnection())
        {
            connection.Open();
            Assert.Equal("wal", ScalarText(connection, "PRAGMA journal_mode=WAL;"));
            Execute(connection, null, "INSERT INTO Settings (SettingKey, SettingValue) VALUES ('F13_WAL_ORIGIN', 'preserve');");
            Assert.True(File.Exists(DatabaseService.DatabasePath + "-wal"));
            Assert.True(File.Exists(DatabaseService.DatabasePath + "-shm"));
        }

        SqliteConnection.ClearAllPools();
        DatabaseService.InitializeDatabase();
        SqliteConnection.ClearAllPools();

        Assert.Equal("delete", JournalMode());
        Assert.NotNull(StudentService.GetStudentByLrn("960000000001"));
        Assert.Equal(1, CountRows("Settings", "WHERE SettingKey = 'F13_WAL_ORIGIN'"));
        Assert.Equal(DatabaseService.LatestSchemaVersion, DatabaseService.GetAppliedSchemaVersion());
        Assert.False(File.Exists(DatabaseService.DatabasePath + "-wal"));
        Assert.False(File.Exists(DatabaseService.DatabasePath + "-shm"));
        AssertHealthy();
        _output.WriteLine("Fresh mode=delete; existing WAL-to-DELETE transition preserved rows/schema, removed sidecars, and passed quick_check.");
    }

    [Fact]
    public void BackupRestoreAndPoolClearing_PreserveFinalDeletePolicy()
    {
        using var fixture = new TestDatabaseFixture();
        StudentService.AddStudent(new Student
        {
            Lrn = "970000000001",
            Fullname = "FINAL POLICY BACKUP STUDENT",
            SchoolYear = "2026-2027"
        });
        var destination = Path.Combine(fixture.Root, "FinalPolicyBackups");
        var backup = BackupService.CreateBackup(destination);
        Assert.True(backup.Success, backup.Message);
        Assert.True(BackupService.ValidateBackup(backup.FilePath!).Success);

        StudentService.ArchiveStudent("970000000001");
        var restore = RestoreService.RestoreBackup(backup.FilePath!);

        Assert.True(restore.Success, restore.Message);
        Assert.Equal("Active", StudentService.GetStudentByLrn("970000000001")!.RecordStatus);
        Assert.Equal("delete", JournalMode());
        using var connection = DatabaseService.CreateConnection();
        Assert.Equal(DatabaseService.BusyTimeoutSeconds, connection.DefaultTimeout);
        AssertHealthy();
        _output.WriteLine("Final DELETE backup/validate/restore=True; pool clear/reopen=True; timeout=3s; quick_check=ok.");
    }

    [Fact]
    public void ValidationConnection_IsReadOnlyUnpooledAndDoesNotMutateJournalPolicy()
    {
        using var fixture = new TestDatabaseFixture();
        using var validation = DatabaseService.CreateValidationConnection(DatabaseService.DatabasePath);
        var builder = new SqliteConnectionStringBuilder(validation.ConnectionString);
        Assert.Equal(SqliteOpenMode.ReadOnly, builder.Mode);
        Assert.False(builder.Pooling);
        Assert.Equal(DatabaseService.BusyTimeoutSeconds, builder.DefaultTimeout);
        validation.Open();

        Assert.Equal("delete", ScalarText(validation, "PRAGMA journal_mode;"));
        Assert.Equal("1", ScalarText(validation, "PRAGMA foreign_keys;"));
        Assert.Equal("ok", ScalarText(validation, "PRAGMA quick_check;"));
        Assert.Throws<SqliteException>(() => Execute(
            validation,
            null,
            "INSERT INTO Settings (SettingKey, SettingValue) VALUES ('F13_READONLY', 'invalid');"));
        Assert.Equal("delete", JournalMode());
    }

    private static string JournalMode()
    {
        using var connection = DatabaseService.CreateConnection();
        connection.Open();
        return ScalarText(connection, "PRAGMA journal_mode;");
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

    private static void AssertHealthy()
    {
        using var connection = DatabaseService.CreateConnection();
        connection.Open();
        Assert.Equal("ok", ScalarText(connection, "PRAGMA quick_check;"));
        Assert.Equal(
            ScalarText(connection, "SELECT COUNT(*) FROM Students;"),
            ScalarText(connection, "SELECT COUNT(DISTINCT Lrn) FROM Students;"));
    }

    private static string ScalarText(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToString(command.ExecuteScalar()) ?? string.Empty;
    }
}
