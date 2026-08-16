using System.Diagnostics;
using Microsoft.Data.Sqlite;
using OpenCvSharp;
using SchoolIdManagementSystem.Models;
using SchoolIdManagementSystem.Services;
using SchoolIdManagementSystem.ViewModels;
using Xunit;
using Xunit.Abstractions;

namespace SchoolIdManagementSystem.Tests;

public sealed class StartupPhotoManagementOptimizationTests : IDisposable
{
    private readonly TestDatabaseFixture _fixture = new();
    private readonly ITestOutputHelper _output;

    public StartupPhotoManagementOptimizationTests(ITestOutputHelper output)
    {
        _output = output;
    }

    public void Dispose()
    {
        PhotoLogService.LatestWarningQueryExecutedForTests = null;
        PhotoManagementDataService.QueryExecutedForTests = null;
        _fixture.Dispose();
    }

    [Fact]
    public void DatabaseInitialization_WithNoPhotos_DoesNotRunPreviewMaintenance()
    {
        var previewDirectory = AppStorageService.PhotoPreviewDirectory;
        var before = Directory.Exists(previewDirectory) ? Directory.GetFiles(previewDirectory).Length : 0;

        DatabaseService.InitializeDatabase();

        var after = Directory.Exists(previewDirectory) ? Directory.GetFiles(previewDirectory).Length : 0;
        Assert.Equal(before, after);
    }

    [Fact]
    public void ExistingPreview_IsNotRegeneratedDuringInitialization()
    {
        var original = CreateImage("existing-original.png");
        var preview = CreateImage(Path.Combine(AppStorageService.PhotoPreviewDirectory, "900000000001.jpg"));
        var timestamp = DateTime.UtcNow.AddDays(-5);
        File.SetLastWriteTimeUtc(preview, timestamp);
        AddStudent("900000000001", original, preview);
        var before = StudentService.GetStudentByLrn("900000000001")!;

        DatabaseService.InitializeDatabase();

        var after = StudentService.GetStudentByLrn("900000000001")!;
        Assert.Equal(before.UpdatedAt, after.UpdatedAt);
        Assert.Equal(timestamp, File.GetLastWriteTimeUtc(preview));
    }

    [Fact]
    public async Task MissingPreview_DoesNotBlockInitialization_AndRecoversLazily()
    {
        var original = CreateImage("missing-preview-source.png");
        AddStudent("900000000002", original, null);

        DatabaseService.InitializeDatabase();
        Assert.Null(StudentService.GetStudentByLrn("900000000002")!.PhotoPreviewPath);

        var recovered = await LazyPhotoPreviewService.EnsurePreviewAsync("900000000002", CancellationToken.None);

        Assert.NotNull(recovered);
        Assert.True(File.Exists(recovered));
        Assert.Equal(recovered, StudentService.GetStudentByLrn("900000000002")!.PhotoPreviewPath);
    }

    [Fact]
    public async Task BrokenSource_DoesNotAffectInitializationOrCrashLazyRecovery()
    {
        var missingPath = Path.Combine(_fixture.Root, "does-not-exist.png");
        AddStudent("900000000003", missingPath, null);

        DatabaseService.InitializeDatabase();
        var recovered = await LazyPhotoPreviewService.EnsurePreviewAsync("900000000003", CancellationToken.None);

        Assert.Null(recovered);
        Assert.Null(StudentService.GetStudentByLrn("900000000003")!.PhotoPreviewPath);
    }

    [Fact]
    public async Task LargeMissingPreviewSet_StartupTouchesNone_AndLazyRequestTouchesOne()
    {
        var source = CreateImage("large-missing-source.png");
        SeedStudents(200, source, includeLogs: false, lrnPrefix: "901");
        var stopwatch = Stopwatch.StartNew();

        DatabaseService.InitializeDatabase();

        stopwatch.Stop();
        Assert.Equal(200, CountStudentsWithoutPreview());
        var firstLrn = "901000000000";
        Assert.NotNull(await LazyPhotoPreviewService.EnsurePreviewAsync(firstLrn, CancellationToken.None));
        Assert.Equal(199, CountStudentsWithoutPreview());
        _output.WriteLine("Database initialization with 200 missing previews completed in {0:N0} ms and generated 0 previews.", stopwatch.Elapsed.TotalMilliseconds);
    }

    [Fact]
    public void PhotoManagementLoad_ReturnsCorrectLatestWarningInOneQuery()
    {
        SeedStudents(25, null, includeLogs: true, lrnPrefix: "902");
        var dataQueries = 0;
        var individualWarningQueries = 0;
        PhotoManagementDataService.QueryExecutedForTests = () => dataQueries++;
        PhotoLogService.LatestWarningQueryExecutedForTests = () => individualWarningQueries++;

        var rows = PhotoManagementDataService.LoadRows();

        Assert.Equal(25, rows.Count);
        Assert.All(rows, row => Assert.Equal($"latest-{row.Lrn}", row.LatestWarningMessage));
        Assert.Equal(1, dataQueries);
        Assert.Equal(0, individualWarningQueries);
        Assert.Equal(1, PhotoManagementDataService.QueriesPerLoad);
    }

    [Theory]
    [InlineData(100)]
    [InlineData(500)]
    public void PhotoManagementOpening_PerformanceAndQueryComparison(int studentCount)
    {
        SeedStudents(studentCount, null, includeLogs: true, lrnPrefix: studentCount == 100 ? "903" : "904");
        using var process = Process.GetCurrentProcess();
        var warningQueries = 0;
        PhotoLogService.LatestWarningQueryExecutedForTests = () => warningQueries++;
        process.Refresh();
        var initialWorking = process.WorkingSet64;
        var initialPrivate = process.PrivateMemorySize64;
        var initialHandles = process.HandleCount;
        var oldWatch = Stopwatch.StartNew();

        var oldCards = StudentService.GetAllStudents()
            .Select(student => new { student.Lrn, Warning = PhotoLogService.GetLatestWarningMessage(student.Lrn) })
            .ToList();
        var oldWebcamStudents = StudentService.GetAllStudents();

        oldWatch.Stop();
        process.Refresh();
        var oldWorking = process.WorkingSet64;
        var oldPrivate = process.PrivateMemorySize64;
        var oldHandles = process.HandleCount;
        Assert.Equal(studentCount, warningQueries);
        Assert.Equal(studentCount, oldCards.Count);
        Assert.Equal(studentCount, oldWebcamStudents.Count);

        warningQueries = 0;
        var dataQueries = 0;
        PhotoManagementDataService.QueryExecutedForTests = () => dataQueries++;
        var newWatch = Stopwatch.StartNew();
        var viewModel = new PhotoManagementViewModel(
            null,
            PhotoBatchService.ProcessFolderAsync,
            loadInitialData: true,
            _ => Task.FromResult<IReadOnlyList<int>>([]));
        newWatch.Stop();
        process.Refresh();

        Assert.Equal(studentCount, viewModel.PhotoCards.Count);
        Assert.Equal(studentCount, viewModel.WebcamStudents.Count);
        Assert.Equal(0, warningQueries);
        Assert.Equal(1, dataQueries);
        _output.WriteLine(
            "{0} students — before: {1:N0} ms, {2:N0} latest-warning queries, working {3:N1}->{4:N1} MiB, private {5:N1}->{6:N1} MiB, handles {7}->{8}; " +
            "after: {9:N0} ms, {10:N0} data query, 0 latest-warning queries, working {11:N1} MiB, private {12:N1} MiB, handles {13}.",
            studentCount,
            oldWatch.Elapsed.TotalMilliseconds,
            studentCount,
            initialWorking / 1024d / 1024d,
            oldWorking / 1024d / 1024d,
            initialPrivate / 1024d / 1024d,
            oldPrivate / 1024d / 1024d,
            initialHandles,
            oldHandles,
            newWatch.Elapsed.TotalMilliseconds,
            dataQueries,
            process.WorkingSet64 / 1024d / 1024d,
            process.PrivateMemorySize64 / 1024d / 1024d,
            process.HandleCount);
    }

    [Fact]
    public async Task PhotoManagementConstruction_DoesNotProbeWebcams_AndTabSelectionDoes()
    {
        var detectorCalls = 0;
        var viewModel = new PhotoManagementViewModel(
            null,
            PhotoBatchService.ProcessFolderAsync,
            loadInitialData: true,
            _ =>
            {
                detectorCalls++;
                return Task.FromResult<IReadOnlyList<int>>([2]);
            });

        Assert.Equal(0, detectorCalls);
        Assert.Empty(viewModel.WebcamDevices);
        viewModel.SelectedTabIndex = 1;
        await WaitUntilAsync(() => !viewModel.IsDetectingWebcams && viewModel.WebcamDevices.Count == 1);

        Assert.Equal(1, detectorCalls);
        Assert.Equal(2, viewModel.WebcamDevices[0].Index);
    }

    [Fact]
    public async Task WebcamDetection_IsAsynchronous_HandlesNoCamera_AndCanBeCanceledOnUnload()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cancellationObserved = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var viewModel = new PhotoManagementViewModel(
            null,
            PhotoBatchService.ProcessFolderAsync,
            loadInitialData: false,
            async token =>
            {
                started.TrySetResult();
                try
                {
                    await Task.Delay(Timeout.InfiniteTimeSpan, token);
                }
                catch (OperationCanceledException)
                {
                    cancellationObserved.TrySetResult();
                    throw;
                }

                return Array.Empty<int>();
            });
        var callWatch = Stopwatch.StartNew();

        viewModel.SelectedTabIndex = 1;
        callWatch.Stop();
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.True(callWatch.Elapsed < TimeSpan.FromMilliseconds(250));
        Assert.True(viewModel.IsDetectingWebcams);
        viewModel.OnViewUnloaded();
        await cancellationObserved.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await WaitUntilAsync(() => !viewModel.IsDetectingWebcams);
        Assert.Empty(viewModel.WebcamDevices);
    }

    [Fact]
    public async Task NoCameraDetection_ReturnsCleanNonFatalState()
    {
        var viewModel = new PhotoManagementViewModel(
            null,
            PhotoBatchService.ProcessFolderAsync,
            loadInitialData: false,
            _ => Task.FromResult<IReadOnlyList<int>>([]));

        var devices = await viewModel.DetectWebcamDevicesAsync(forceRefresh: true);

        Assert.Empty(devices);
        Assert.Empty(viewModel.WebcamDevices);
        Assert.Contains("No camera detected", viewModel.StatusMessage);
    }

    [Fact]
    public void Migration4_CreatesPhotoLogIndex_Idempotently_AndPreservesRows()
    {
        PhotoLogService.AddPhotoLog(new PhotoLog { StudentLrn = "905000000001", Status = "Before migration", WarningMessage = "keep" });
        DatabaseService.ExecuteNonQuery("DROP INDEX IF EXISTS IX_PhotoLogs_StudentLrn_Id;");
        DatabaseService.ExecuteNonQuery("DELETE FROM SchemaMigrations WHERE Version = 4;");
        var beforeRows = Convert.ToInt32(DatabaseService.ExecuteScalar("SELECT COUNT(*) FROM PhotoLogs;"));

        DatabaseService.InitializeDatabase();
        DatabaseService.InitializeDatabase();
        DatabaseService.ExecuteNonQuery("DROP INDEX IF EXISTS IX_PhotoLogs_StudentLrn_Id;");
        DatabaseService.InitializeDatabase();

        Assert.Equal(DatabaseService.LatestSchemaVersion, DatabaseService.GetAppliedSchemaVersion());
        Assert.Equal(beforeRows, Convert.ToInt32(DatabaseService.ExecuteScalar("SELECT COUNT(*) FROM PhotoLogs;")));
        Assert.Equal(1, CountIndex("IX_PhotoLogs_StudentLrn_Id"));
        Assert.Equal(1, Convert.ToInt32(DatabaseService.ExecuteScalar("SELECT COUNT(*) FROM SchemaMigrations WHERE Version = 4;")));
    }

    [Fact]
    public void LatestPhotoLog_QueryPlanChangesFromScanToCompositeIndex()
    {
        for (var index = 0; index < 40; index++)
        {
            PhotoLogService.AddPhotoLog(new PhotoLog
            {
                StudentLrn = $"906{index % 4:000000000}",
                Status = "Test",
                WarningMessage = $"warning-{index}"
            });
        }
        DatabaseService.ExecuteNonQuery("DROP INDEX IF EXISTS IX_PhotoLogs_StudentLrn_Id;");
        DatabaseService.ExecuteNonQuery("DELETE FROM SchemaMigrations WHERE Version = 4;");
        var beforePlan = GetLatestWarningQueryPlan("906000000000");

        DatabaseService.InitializeDatabase();
        var afterPlan = GetLatestWarningQueryPlan("906000000000");

        Assert.Contains(beforePlan, detail => detail.Contains("SCAN PhotoLogs", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(afterPlan, detail => detail.Contains("IX_PhotoLogs_StudentLrn_Id", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("warning-36", PhotoLogService.GetLatestWarningMessage("906000000000"));
        _output.WriteLine("Before plan: {0}", string.Join(" | ", beforePlan));
        _output.WriteLine("After plan: {0}", string.Join(" | ", afterPlan));
    }

    [Fact]
    public void RedundantCandidateIndexes_AreDocumentedAndLeftInPlace()
    {
        var studentIndexes = GetIndexes("Students");
        var migrationIndexes = GetIndexes("SchemaMigrations");

        Assert.Contains("IX_Students_Lrn", studentIndexes);
        Assert.Contains(studentIndexes, name => name.StartsWith("sqlite_autoindex_Students", StringComparison.OrdinalIgnoreCase));
        Assert.Contains("IX_SchemaMigrations_Version", migrationIndexes);
        Assert.Equal(1, CountIndex("IX_PhotoLogs_StudentLrn_Id"));
    }

    private void AddStudent(string lrn, string? originalPath, string? previewPath)
    {
        StudentService.AddStudent(new Student
        {
            Lrn = lrn,
            Fullname = $"Student {lrn}",
            SchoolYear = "2026-2027",
            PhotoOriginalPath = originalPath,
            PhotoPreviewPath = previewPath,
            PhotoStatus = originalPath is null ? "No Photo" : "Needs Manual Fix"
        });
    }

    private void SeedStudents(int count, string? originalPath, bool includeLogs, string lrnPrefix)
    {
        using var connection = DatabaseService.CreateConnection();
        connection.Open();
        using var transaction = connection.BeginTransaction();
        using var studentCommand = connection.CreateCommand();
        studentCommand.Transaction = transaction;
        studentCommand.CommandText =
            """
            INSERT INTO Students (Lrn, Fullname, SchoolYear, Year1, Y1Section, TrackCode, PhotoOriginalPath, PhotoStatus, RecordStatus, CreatedAt, UpdatedAt)
            VALUES (@Lrn, @Fullname, '2026-2027', 'Grade 11', @Section, 'STEM', @OriginalPath, @PhotoStatus, 'Active', @Now, @Now);
            """;
        var lrnParameter = studentCommand.Parameters.Add("@Lrn", SqliteType.Text);
        var nameParameter = studentCommand.Parameters.Add("@Fullname", SqliteType.Text);
        var sectionParameter = studentCommand.Parameters.Add("@Section", SqliteType.Text);
        var originalParameter = studentCommand.Parameters.Add("@OriginalPath", SqliteType.Text);
        var statusParameter = studentCommand.Parameters.Add("@PhotoStatus", SqliteType.Text);
        var nowParameter = studentCommand.Parameters.Add("@Now", SqliteType.Text);

        using var logCommand = connection.CreateCommand();
        logCommand.Transaction = transaction;
        logCommand.CommandText = "INSERT INTO PhotoLogs (StudentLrn, Status, WarningMessage) VALUES (@Lrn, 'Test', @Warning);";
        var logLrnParameter = logCommand.Parameters.Add("@Lrn", SqliteType.Text);
        var warningParameter = logCommand.Parameters.Add("@Warning", SqliteType.Text);

        for (var index = 0; index < count; index++)
        {
            var lrn = $"{lrnPrefix}{index:000000000}";
            lrnParameter.Value = lrn;
            nameParameter.Value = $"Student {index:0000}";
            sectionParameter.Value = $"Section {index % 5}";
            originalParameter.Value = originalPath ?? (object)DBNull.Value;
            statusParameter.Value = originalPath is null ? "No Photo" : "Needs Manual Fix";
            nowParameter.Value = "2026-08-15T00:00:00Z";
            studentCommand.ExecuteNonQuery();
            if (!includeLogs)
            {
                continue;
            }

            logLrnParameter.Value = lrn;
            warningParameter.Value = $"older-{lrn}";
            logCommand.ExecuteNonQuery();
            warningParameter.Value = $"latest-{lrn}";
            logCommand.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    private string CreateImage(string relativeOrAbsolutePath)
    {
        var path = Path.IsPathRooted(relativeOrAbsolutePath)
            ? relativeOrAbsolutePath
            : Path.Combine(_fixture.Root, relativeOrAbsolutePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var image = new Mat(160, 120, MatType.CV_8UC3, new Scalar(128, 128, 128));
        Assert.True(Cv2.ImWrite(path, image));
        return path;
    }

    private static int CountStudentsWithoutPreview()
    {
        return Convert.ToInt32(DatabaseService.ExecuteScalar("SELECT COUNT(*) FROM Students WHERE TRIM(COALESCE(PhotoPreviewPath, '')) = '';"));
    }

    private static int CountIndex(string indexName)
    {
        return Convert.ToInt32(DatabaseService.ExecuteScalar(
            "SELECT COUNT(*) FROM sqlite_master WHERE type = 'index' AND name = @Name;",
            DatabaseService.Parameter("@Name", indexName)));
    }

    private static List<string> GetLatestWarningQueryPlan(string lrn)
    {
        using var connection = DatabaseService.CreateConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText =
            """
            EXPLAIN QUERY PLAN
            SELECT WarningMessage
            FROM PhotoLogs
            WHERE StudentLrn = @StudentLrn
              AND WarningMessage IS NOT NULL
              AND TRIM(WarningMessage) <> ''
            ORDER BY Id DESC
            LIMIT 1;
            """;
        command.Parameters.Add(DatabaseService.Parameter("@StudentLrn", lrn));
        using var reader = command.ExecuteReader();
        var details = new List<string>();
        while (reader.Read())
        {
            details.Add(reader.GetString(3));
        }

        return details;
    }

    private static List<string> GetIndexes(string tableName)
    {
        using var connection = DatabaseService.CreateConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = $"PRAGMA index_list('{tableName}');";
        using var reader = command.ExecuteReader();
        var names = new List<string>();
        while (reader.Read())
        {
            names.Add(reader.GetString(1));
        }

        return names;
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var timeout = Stopwatch.StartNew();
        while (!condition())
        {
            if (timeout.Elapsed > TimeSpan.FromSeconds(5))
            {
                throw new TimeoutException("The asynchronous condition did not complete in time.");
            }

            await Task.Delay(20);
        }
    }
}
