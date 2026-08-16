using System.Diagnostics;
using OpenCvSharp;
using SchoolIdManagementSystem.Models;
using SchoolIdManagementSystem.Services;
using SchoolIdManagementSystem.ViewModels;
using Xunit;
using Xunit.Abstractions;

namespace SchoolIdManagementSystem.Tests;

public sealed class PhotoBatchStabilityTests : IDisposable
{
    private readonly TestDatabaseFixture _fixture = new();
    private readonly ITestOutputHelper _output;

    public PhotoBatchStabilityTests(ITestOutputHelper output)
    {
        _output = output;
    }

    public void Dispose() => _fixture.Dispose();

    [Fact]
    public async Task FolderBatch_ProcessesOnlyCurrentMatchedStudents()
    {
        var historicalImage = CreateImage("historical.png");
        var historicalA = AddStudent("810000000001", historicalImage, "Cropped");
        var historicalB = AddStudent("810000000002", historicalImage, "Cropped");
        AddStudent("810000000003");
        AddStudent("810000000004");
        var folder = CreateFolder("current-batch");
        CreateImage(Path.Combine(folder, "810000000003.png"));
        CreateImage(Path.Combine(folder, "810000000004.png"));
        var aLogCount = CountPhotoLogs(historicalA.Lrn);
        var bLogCount = CountPhotoLogs(historicalB.Lrn);
        var aUpdatedAt = historicalA.UpdatedAt;
        var bUpdatedAt = historicalB.UpdatedAt;
        var historicalFileWriteTime = File.GetLastWriteTimeUtc(historicalImage);

        var result = await PhotoBatchService.ProcessFolderAsync(folder, CancellationToken.None);

        Assert.Equal(2, result.Matched);
        Assert.Equal(2, result.Processed);
        Assert.Equal(0, result.CanceledRemaining);
        Assert.Equal(aLogCount, CountPhotoLogs(historicalA.Lrn));
        Assert.Equal(bLogCount, CountPhotoLogs(historicalB.Lrn));
        Assert.Equal(aUpdatedAt, StudentService.GetStudentByLrn(historicalA.Lrn)!.UpdatedAt);
        Assert.Equal(bUpdatedAt, StudentService.GetStudentByLrn(historicalB.Lrn)!.UpdatedAt);
        Assert.Equal(historicalFileWriteTime, File.GetLastWriteTimeUtc(historicalImage));
        Assert.NotNull(StudentService.GetStudentByLrn("810000000003")!.PhotoOriginalPath);
        Assert.NotNull(StudentService.GetStudentByLrn("810000000004")!.PhotoOriginalPath);
        Assert.Equal(0, CountPhotoAuditEvents(historicalA.Lrn));
        Assert.Equal(0, CountPhotoAuditEvents(historicalB.Lrn));
    }

    [Fact]
    public async Task TargetedCrop_NormalizesAndDeduplicatesLrns()
    {
        var student = AddStudent("820000000001", CreateImage("duplicate.png"), "Needs Manual Fix");
        var before = CountPhotoLogs(student.Lrn);

        var result = await SmartCropService.ProcessMatchedPhotosAsync(
            [student.Lrn, $" {student.Lrn} ", student.Lrn, "", "   "],
            CancellationToken.None);

        Assert.Equal(1, result.Summary.TotalProcessed);
        Assert.Single(result.Rows);
        Assert.Equal(before + 1, CountPhotoLogs(student.Lrn));
    }

    [Fact]
    public async Task UnknownFilename_IsUnmatchedAndNeverCroppedOrCreated()
    {
        var folder = CreateFolder("unknown");
        CreateImage(Path.Combine(folder, "829999999999.png"));

        var result = await PhotoBatchService.ProcessFolderAsync(folder, CancellationToken.None);

        Assert.Equal(0, result.Matched);
        Assert.Equal(1, result.MatchSummary.UnmatchedPhotos);
        Assert.Equal(0, result.Processed);
        Assert.Null(StudentService.GetStudentByLrn("829999999999"));
    }

    [Fact]
    public async Task CorruptImage_IsReportedFailedAndValidStudentStillProcesses()
    {
        AddStudent("830000000001");
        AddStudent("830000000002");
        var folder = CreateFolder("corrupt");
        CreateImage(Path.Combine(folder, "830000000001.png"));
        File.WriteAllBytes(Path.Combine(folder, "830000000002.png"), [1, 2, 3, 4, 5]);

        var result = await PhotoBatchService.ProcessFolderAsync(folder, CancellationToken.None);

        Assert.Equal(2, result.Processed);
        Assert.Contains(result.CropRows, row => row.Lrn == "830000000001" && row.Status != "Failed");
        Assert.Contains(result.CropRows, row => row.Lrn == "830000000002" && row.Status == "Failed");
        Assert.True(result.CropSummary.Failed >= 1);
    }

    [Fact]
    public void UnchangedMatchedPhoto_IsSkippedWithoutDatabaseOrLogUpdates()
    {
        var managedPath = Path.Combine(AppStorageService.PhotoOriginalDirectory, "840000000001.png");
        CreateImage(managedPath);
        var student = AddStudent("840000000001", managedPath, "Cropped");
        var sourceFolder = CreateFolder("unchanged");
        File.Copy(managedPath, Path.Combine(sourceFolder, "840000000001.png"));
        var scan = PhotoMatchingService.ScanFolder(sourceFolder);
        var beforeLogs = CountPhotoLogs(student.Lrn);

        var confirmation = PhotoMatchingService.ConfirmMatchesForBatch(scan.Rows, true, CancellationToken.None);

        Assert.Equal(1, confirmation.Summary.SkippedExisting);
        Assert.Empty(confirmation.ProcessLrns);
        Assert.Equal(beforeLogs, CountPhotoLogs(student.Lrn));
        Assert.Equal(student.UpdatedAt, StudentService.GetStudentByLrn(student.Lrn)!.UpdatedAt);
    }

    [Fact]
    public async Task ViewModel_DoubleStart_AllowsOnlyOneExecution()
    {
        var folder = CreateFolder("double-start");
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var executions = 0;
        var viewModel = CreateViewModel(async (_, _, _) =>
        {
            Interlocked.Increment(ref executions);
            started.TrySetResult();
            await release.Task;
            return new PhotoBatchResult();
        }, folder);

        var command = Assert.IsType<SchoolIdManagementSystem.Helpers.AsyncRelayCommand>(viewModel.StartAutoMatchCropCommand);
        var first = command.ExecuteAsync();
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var secondCommandStart = await command.ExecuteAsync();
        var secondProgrammaticStart = await viewModel.StartAutoMatchAndCropAsync();
        release.TrySetResult();
        var firstStarted = await first;

        Assert.True(firstStarted);
        Assert.False(secondCommandStart);
        Assert.Null(secondProgrammaticStart);
        Assert.Equal(1, executions);
        Assert.False(viewModel.IsBatchProcessing);
        Assert.True(viewModel.StartAutoMatchCropCommand.CanExecute(null));
    }

    [Fact]
    public async Task WorkflowGate_RejectsConcurrentServiceOperationAcrossCallers()
    {
        var folder = CreateFolder("workflow-gate");
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var blockingOptions = new PhotoBatchExecutionOptions
        {
            ScanFolder = (_, _) =>
            {
                started.TrySetResult();
                release.Task.GetAwaiter().GetResult();
                return new PhotoMatchScanResult();
            }
        };

        var first = PhotoBatchService.ProcessFolderAsync(folder, CancellationToken.None, null, blockingOptions);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var second = await PhotoBatchService.ProcessFolderAsync(folder, CancellationToken.None);
        release.TrySetResult();
        await first;

        Assert.True(second.WasRejected);
        Assert.Equal("Another Photo Management batch is already running.", second.ToDisplaySummary());
    }

    [Fact]
    public async Task CancelActiveBatch_StopsWorkAndRestoresCommandAvailability()
    {
        var folder = CreateFolder("cancel");
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var viewModel = CreateViewModel(async (_, token, _) =>
        {
            started.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return new PhotoBatchResult();
        }, folder);

        var batch = viewModel.StartAutoMatchAndCropAsync();
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        viewModel.CancelActiveBatch();
        var result = await batch;

        Assert.True(result!.IsCanceled);
        Assert.False(viewModel.IsBatchProcessing);
        Assert.True(viewModel.StartAutoMatchCropCommand.CanExecute(null));
    }

    [Fact]
    public async Task ViewUnload_RequestsCancellationAndBatchFinishes()
    {
        var folder = CreateFolder("unload");
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cancellationObserved = false;
        var viewModel = CreateViewModel(async (_, token, _) =>
        {
            started.TrySetResult();
            try
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, token);
            }
            catch (OperationCanceledException)
            {
                cancellationObserved = true;
                throw;
            }

            return new PhotoBatchResult();
        }, folder);

        var batch = viewModel.StartAutoMatchAndCropAsync();
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        viewModel.OnViewUnloaded();
        await batch.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.True(cancellationObserved);
        Assert.False(viewModel.IsBatchProcessing);
    }

    [Fact]
    public async Task CancellationCompletesCurrentStudent_AndRestartFindsConsistentFiles()
    {
        var first = AddStudent("850000000001", CreateImage("cancel-first.png"), "Needs Manual Fix");
        var second = AddStudent("850000000002", CreateImage("cancel-second.png"), "Needs Manual Fix");
        using var cancellation = new CancellationTokenSource();
        var options = new SmartCropExecutionOptions
        {
            BeforeStudent = (_, index) =>
            {
                if (index == 0)
                {
                    cancellation.Cancel();
                }
            }
        };

        var result = await SmartCropService.ProcessMatchedPhotosAsync(
            [first.Lrn, second.Lrn], cancellation.Token, null, options);
        DatabaseService.InitializeDatabase();

        Assert.True(result.IsCanceled);
        Assert.Equal(1, result.Summary.TotalProcessed);
        Assert.Equal(1, result.Remaining);
        AssertStudentPhotoPathsAreConsistent(first.Lrn);
        AssertStudentPhotoPathsAreConsistent(second.Lrn);
    }

    [Fact]
    public async Task InjectedStudentFailure_IsIsolatedAndPreservesPriorState()
    {
        var failed = AddStudent("860000000001", CreateImage("failure-first.png"), "Cropped");
        var subsequent = AddStudent("860000000002", CreateImage("failure-second.png"), "Needs Manual Fix");
        var failedBefore = StudentService.GetStudentByLrn(failed.Lrn)!;
        var options = new SmartCropExecutionOptions
        {
            BeforeStudent = (student, _) =>
            {
                if (student.Lrn == failed.Lrn)
                {
                    throw new InvalidOperationException("Injected per-student crop failure");
                }
            }
        };

        var result = await SmartCropService.ProcessMatchedPhotosAsync(
            [failed.Lrn, subsequent.Lrn], CancellationToken.None, null, options);
        var failedAfter = StudentService.GetStudentByLrn(failed.Lrn)!;

        Assert.Equal(2, result.Summary.TotalProcessed);
        Assert.Equal(1, result.Summary.Failed);
        Assert.Contains(result.Rows, row => row.Lrn == failed.Lrn && row.Status == "Failed");
        Assert.Contains(result.Rows, row => row.Lrn == subsequent.Lrn && row.Status != "Failed");
        Assert.Equal(failedBefore.PhotoOriginalPath, failedAfter.PhotoOriginalPath);
        Assert.Equal(failedBefore.PhotoProcessedPath, failedAfter.PhotoProcessedPath);
        Assert.Equal(failedBefore.PhotoPreviewPath, failedAfter.PhotoPreviewPath);
        Assert.Equal(failedBefore.PhotoStatus, failedAfter.PhotoStatus);
    }

    [Theory]
    [InlineData(10)]
    [InlineData(100)]
    public async Task BatchPerformanceSample_ScalesWithCurrentBatch(int batchSize)
    {
        var sharedHistoricalImage = CreateImage($"historical-{batchSize}.png");
        for (var index = 0; index < 100; index++)
        {
            AddStudent($"87{batchSize:000}{index:0000000}", sharedHistoricalImage, "Cropped");
        }

        var source = CreateImage($"batch-source-{batchSize}.png");
        var folder = CreateFolder($"performance-{batchSize}");
        for (var index = 0; index < batchSize; index++)
        {
            var lrn = $"88{batchSize:000}{index:0000000}";
            AddStudent(lrn);
            File.Copy(source, Path.Combine(folder, $"{lrn}.png"));
        }

        using var process = Process.GetCurrentProcess();
        process.Refresh();
        var workingBefore = process.WorkingSet64;
        var privateBefore = process.PrivateMemorySize64;
        var handlesBefore = process.HandleCount;
        var stopwatch = Stopwatch.StartNew();

        var result = await PhotoBatchService.ProcessFolderAsync(folder, CancellationToken.None);

        stopwatch.Stop();
        process.Refresh();
        Assert.Equal(batchSize, result.Processed);
        _output.WriteLine(
            "{0}-photo batch with 100 unrelated historical photographed students: {1:N0} ms; " +
            "working set {2:N1}->{3:N1} MiB; private {4:N1}->{5:N1} MiB; handles {6:N0}->{7:N0}.",
            batchSize,
            stopwatch.Elapsed.TotalMilliseconds,
            workingBefore / 1024d / 1024d,
            process.WorkingSet64 / 1024d / 1024d,
            privateBefore / 1024d / 1024d,
            process.PrivateMemorySize64 / 1024d / 1024d,
            handlesBefore,
            process.HandleCount);
    }

    private PhotoManagementViewModel CreateViewModel(
        Func<string, CancellationToken, IProgress<PhotoBatchProgress>?, Task<PhotoBatchResult>> processor,
        string folder)
    {
        var viewModel = new PhotoManagementViewModel(null, processor, loadInitialData: false);
        viewModel.SetSelectedFolderForTests(folder);
        return viewModel;
    }

    private Student AddStudent(string lrn, string? originalPath = null, string status = "No Photo")
    {
        var student = new Student
        {
            Lrn = lrn,
            Fullname = $"Student {lrn}",
            SchoolYear = "2026-2027",
            PhotoOriginalPath = originalPath,
            PhotoStatus = status,
            RecordStatus = "Active"
        };
        StudentService.AddStudent(student);
        return StudentService.GetStudentByLrn(lrn)!;
    }

    private string CreateImage(string relativeOrAbsolutePath)
    {
        var path = Path.IsPathRooted(relativeOrAbsolutePath)
            ? relativeOrAbsolutePath
            : Path.Combine(CreateFolder("images"), relativeOrAbsolutePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var image = new Mat(160, 120, MatType.CV_8UC3, new Scalar(128, 128, 128));
        Assert.True(Cv2.ImWrite(path, image));
        return path;
    }

    private string CreateFolder(string name)
    {
        var folder = Path.Combine(_fixture.Root, name);
        Directory.CreateDirectory(folder);
        return folder;
    }

    private static int CountPhotoLogs(string lrn)
    {
        return Convert.ToInt32(DatabaseService.ExecuteScalar(
            "SELECT COUNT(*) FROM PhotoLogs WHERE StudentLrn = @Lrn;",
            DatabaseService.Parameter("@Lrn", lrn)));
    }

    private static int CountPhotoAuditEvents(string lrn)
    {
        return Convert.ToInt32(DatabaseService.ExecuteScalar(
            "SELECT COUNT(*) FROM AuditLogs WHERE EntityId = @Lrn AND Category = 'Photo';",
            DatabaseService.Parameter("@Lrn", lrn)));
    }

    private static void AssertStudentPhotoPathsAreConsistent(string lrn)
    {
        var student = StudentService.GetStudentByLrn(lrn)!;
        foreach (var path in new[] { student.PhotoOriginalPath, student.PhotoProcessedPath, student.PhotoPreviewPath })
        {
            if (!string.IsNullOrWhiteSpace(path))
            {
                Assert.True(File.Exists(path), $"Database path does not exist: {path}");
            }
        }
    }
}
