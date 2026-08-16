using System.Diagnostics;
using ClosedXML.Excel;
using SchoolIdManagementSystem.Models;
using SchoolIdManagementSystem.Services;
using SchoolIdManagementSystem.ViewModels;
using Xunit;
using Xunit.Abstractions;

namespace SchoolIdManagementSystem.Tests;

public sealed class ExcelImportStabilityTests : IDisposable
{
    private readonly ITestOutputHelper _output;

    public ExcelImportStabilityTests(ITestOutputHelper output)
    {
        _output = output;
    }

    public void Dispose()
    {
        StudentImportService.ExistingLrnQueryExecutedForTests = null;
    }

    [Fact]
    public async Task ValidNewStudents_ArePreviewedWithoutDatabaseWrites()
    {
        using var fixture = new TestDatabaseFixture();
        var workbook = CreateWorkbook(fixture.Root, "new.xlsx",
            Row("100000000001", "ALPHA, ANA"),
            Row("100000000002", "BRAVO, BEN"));
        var studentsBefore = CountRows("Students");
        var auditBefore = CountRows("AuditLogs");
        var importLogsBefore = CountRows("ImportLogs");

        var preview = await ExcelImportService.PreviewFilesAsync(
            [workbook], "2026-2027", CancellationToken.None);

        Assert.Equal(2, preview.Rows.Count);
        Assert.All(preview.Rows, row => Assert.Equal("New", row.Status));
        Assert.Equal(studentsBefore, CountRows("Students"));
        Assert.Equal(auditBefore, CountRows("AuditLogs"));
        Assert.Equal(importLogsBefore, CountRows("ImportLogs"));
    }

    [Fact]
    public async Task ExistingChangedStudent_IsClassifiedWithoutChangingCurrentValues()
    {
        using var fixture = new TestDatabaseFixture();
        StudentService.AddStudent(Student("100000000010", "ORIGINAL NAME", "2026-2027"));
        var workbook = CreateWorkbook(fixture.Root, "changed.xlsx", Row("100000000010", "UPDATED NAME"));
        var updatedAtBefore = StudentService.GetStudentByLrn("100000000010")!.UpdatedAt;

        var preview = await ExcelImportService.PreviewFilesAsync(
            [workbook], "2026-2027", CancellationToken.None);

        Assert.Single(preview.Rows);
        Assert.Equal("Update", preview.Rows[0].Status);
        Assert.Equal("ORIGINAL NAME", StudentService.GetStudentByLrn("100000000010")!.Fullname);
        Assert.Equal(updatedAtBefore, StudentService.GetStudentByLrn("100000000010")!.UpdatedAt);
    }

    [Fact]
    public async Task ExistingIdenticalStudent_IsUnchangedAndAvoidsUpdateExecution()
    {
        using var fixture = new TestDatabaseFixture();
        var existing = Student("100000000020", "SAME, STUDENT", "2026-2027");
        existing.Address = "Same Address";
        existing.Sex = "F";
        existing.BirthDate = "2008-01-02";
        existing.TrackCode = "STEM";
        existing.Guardian = "Guardian";
        existing.Year1 = "Grade 11";
        existing.Y1Section = "A";
        StudentService.AddStudent(existing);
        var workbook = CreateWorkbook(fixture.Root, "same.xlsx",
            Row("100000000020", "SAME, STUDENT", "Same Address", "F", "2008-01-02", "STEM", "Grade 11", "A"));
        var updatedAtBefore = StudentService.GetStudentByLrn(existing.Lrn)!.UpdatedAt;
        var preview = await ExcelImportService.PreviewFilesAsync(
            [workbook], "2026-2027", CancellationToken.None);

        Assert.Equal("Unchanged", Assert.Single(preview.Rows).Status);
        var result = await ExcelImportService.SavePreviewRowsAsync(
            preview.Rows, preview.Errors, "2026-2027", DuplicateImportAction.Update, CancellationToken.None);

        Assert.Equal(1, result.UnchangedRecords);
        Assert.Equal(0, result.UpdateExecutions);
        Assert.Equal(updatedAtBefore, StudentService.GetStudentByLrn(existing.Lrn)!.UpdatedAt);
    }

    [Fact]
    public async Task DuplicateLrnsInWorkbook_AreAllReportedAndExcludedDeterministically()
    {
        using var fixture = new TestDatabaseFixture();
        var workbook = CreateWorkbook(fixture.Root, "duplicates.xlsx",
            Row("100000000030", "FIRST VERSION"),
            Row("100000000030", "SECOND VERSION"));

        var preview = await ExcelImportService.PreviewFilesAsync(
            [workbook], "2026-2027", CancellationToken.None);

        Assert.Empty(preview.Rows);
        Assert.Equal(2, preview.Errors.Count);
        Assert.All(preview.Errors, error => Assert.Contains("row 2", error.Message));
        Assert.All(preview.Errors, error => Assert.Contains("row 3", error.Message));
        var result = await ExcelImportService.SavePreviewRowsAsync(
            preview.Rows, preview.Errors, "2026-2027", DuplicateImportAction.Update, CancellationToken.None);
        Assert.Equal(0, result.SuccessfulImports);
        Assert.Equal(0, CountRows("Students"));
    }

    [Fact]
    public async Task InvalidRows_DoNotPreventValidRowsFromBeingPreviewed()
    {
        using var fixture = new TestDatabaseFixture();
        var workbook = CreateWorkbook(fixture.Root, "invalid.xlsx",
            Row(string.Empty, "MISSING LRN"),
            Row("100000000041", string.Empty),
            Row("100000000042", "BAD DATE", birthDate: "not-a-date"),
            Row("100000000043", "VALID STUDENT", birthDate: "2008-03-04"));

        var preview = await ExcelImportService.PreviewFilesAsync(
            [workbook], "2026-2027", CancellationToken.None);

        Assert.Single(preview.Rows);
        Assert.Equal("100000000043", preview.Rows[0].Lrn);
        Assert.Equal(3, preview.Errors.Count);
    }

    [Fact]
    public async Task SuccessfulImport_IsAtomic_PreservesPhotoState_AndCommitsLogs()
    {
        using var fixture = new TestDatabaseFixture();
        var existing = Student("100000000050", "OLD NAME", "2025-2026");
        existing.PhotoOriginalPath = "managed-original.jpg";
        existing.PhotoProcessedPath = "managed-processed.jpg";
        existing.PhotoPreviewPath = "managed-preview.jpg";
        existing.SignaturePath = "managed-signature.png";
        existing.PhotoStatus = "Cropped";
        StudentService.AddStudent(existing);
        var workbook = CreateWorkbook(fixture.Root, "atomic.xlsx",
            Row("100000000050", "NEW NAME"),
            Row("100000000051", "NEW STUDENT"));
        var preview = await ExcelImportService.PreviewFilesAsync(
            [workbook], "2026-2027", CancellationToken.None);

        var result = await ExcelImportService.SavePreviewRowsAsync(
            preview.Rows, preview.Errors, "2026-2027", DuplicateImportAction.Update, CancellationToken.None);

        Assert.Equal(2, result.SuccessfulImports);
        Assert.Equal(1, result.NewRecords);
        Assert.Equal(1, result.UpdatedRecords);
        Assert.Equal(1, result.ConnectionsUsed);
        Assert.Equal(1, result.TransactionsUsed);
        Assert.Equal(1, result.InsertExecutions);
        Assert.Equal(1, result.UpdateExecutions);
        Assert.Equal(2, CountRows("Students"));
        Assert.Equal(1, CountRows("ImportLogs"));
        var updated = StudentService.GetStudentByLrn(existing.Lrn)!;
        Assert.Equal("NEW NAME", updated.Fullname);
        Assert.Equal(existing.PhotoOriginalPath, updated.PhotoOriginalPath);
        Assert.Equal(existing.PhotoProcessedPath, updated.PhotoProcessedPath);
        Assert.Equal(existing.PhotoPreviewPath, updated.PhotoPreviewPath);
        Assert.Equal(existing.SignaturePath, updated.SignaturePath);
        Assert.Equal(existing.PhotoStatus, updated.PhotoStatus);
    }

    [Fact]
    public void FailureMidTransaction_RollsBackStudentsImportLogsAndTransactionAudits()
    {
        using var fixture = new TestDatabaseFixture();
        var rows = Enumerable.Range(1, 5)
            .Select(index => PreviewRow($"1000000001{index:00}", $"STUDENT {index}"))
            .ToArray();
        var auditsBefore = CountRows("AuditLogs");

        Assert.Throws<InjectedImportException>(() => ExcelImportService.SavePreviewRows(
            rows,
            [],
            "2026-2027",
            DuplicateImportAction.Update,
            CancellationToken.None,
            null,
            new StudentImportOptions
            {
                AfterPlannedRow = completed =>
                {
                    if (completed == 3)
                    {
                        throw new InjectedImportException();
                    }
                }
            }));

        Assert.Equal(0, CountRows("Students"));
        Assert.Equal(0, CountRows("ImportLogs"));
        Assert.Equal(auditsBefore, CountRows("AuditLogs"));
    }

    [Fact]
    public void CancelBeforeTransaction_LeavesEveryDatabaseTableUnchanged()
    {
        using var fixture = new TestDatabaseFixture();
        var rows = Enumerable.Range(1, 500)
            .Select(index => PreviewRow($"200000{index:000000}", $"STUDENT {index}"))
            .ToArray();
        using var cancellation = new CancellationTokenSource();
        var studentsBefore = CountRows("Students");
        var importLogsBefore = CountRows("ImportLogs");
        var auditsBefore = CountRows("AuditLogs");

        Assert.Throws<OperationCanceledException>(() => ExcelImportService.SavePreviewRows(
            rows,
            [],
            "2026-2027",
            DuplicateImportAction.Update,
            cancellation.Token,
            null,
            new StudentImportOptions { BeforeTransaction = cancellation.Cancel }));

        Assert.Equal(studentsBefore, CountRows("Students"));
        Assert.Equal(importLogsBefore, CountRows("ImportLogs"));
        Assert.Equal(auditsBefore, CountRows("AuditLogs"));
    }

    [Fact]
    public void DuplicateRowsThatBypassPreview_StillCannotCreatePartialRecords()
    {
        using var fixture = new TestDatabaseFixture();
        var rows = new[]
        {
            PreviewRow("100000000070", "FIRST"),
            PreviewRow("100000000070", "SECOND")
        };

        Assert.ThrowsAny<Exception>(() => ExcelImportService.SavePreviewRows(
            rows, [], "2026-2027", DuplicateImportAction.Update));
        Assert.Equal(0, CountRows("Students"));
        Assert.Equal(0, CountRows("ImportLogs"));
    }

    [Fact]
    public async Task RestartConsistency_ImportedStudentsRemainDiscoverable()
    {
        using var fixture = new TestDatabaseFixture();
        var workbook = CreateWorkbook(fixture.Root, "restart.xlsx", Row("100000000080", "PERSISTED STUDENT"));
        var preview = await ExcelImportService.PreviewFilesAsync(
            [workbook], "2026-2027", CancellationToken.None);
        await ExcelImportService.SavePreviewRowsAsync(
            preview.Rows, preview.Errors, "2026-2027", DuplicateImportAction.Update, CancellationToken.None);

        DatabaseService.InitializeDatabase();

        var student = StudentService.GetStudentByLrn("100000000080");
        Assert.NotNull(student);
        Assert.Equal("PERSISTED STUDENT", student.Fullname);
        Assert.Equal("2026-2027", student.SchoolYear);
    }

    [Theory]
    [InlineData(100)]
    [InlineData(2000)]
    [InlineData(5000)]
    public async Task GeneratedFixture_UsesChunkedQueriesAndReportsPerformance(int rowCount)
    {
        using var fixture = new TestDatabaseFixture();
        var workbook = CreateWorkbook(
            fixture.Root,
            $"performance-{rowCount}.xlsx",
            Enumerable.Range(1, rowCount)
                .Select(index => Row($"9{index:00000000000}", $"STUDENT {index}"))
                .ToArray());
        var process = Process.GetCurrentProcess();
        process.Refresh();
        var workingSetBefore = process.WorkingSet64;
        var privateBefore = process.PrivateMemorySize64;
        var handlesBefore = process.HandleCount;
        var observedQueries = 0;
        StudentImportService.ExistingLrnQueryExecutedForTests = () => observedQueries++;

        var preview = await ExcelImportService.PreviewFilesAsync(
            [workbook], "2026-2027", CancellationToken.None);
        var save = await ExcelImportService.SavePreviewRowsAsync(
            preview.Rows, preview.Errors, "2026-2027", DuplicateImportAction.Update, CancellationToken.None);

        process.Refresh();
        var expectedQueriesPerLookup = (int)Math.Ceiling(rowCount / (double)StudentImportService.LrnLookupChunkSize);
        Assert.Equal(expectedQueriesPerLookup, preview.ExistingLrnQueries);
        Assert.Equal(expectedQueriesPerLookup, save.ExistingLrnQueries);
        Assert.Equal(expectedQueriesPerLookup * 2, observedQueries);
        Assert.Equal(rowCount, save.NewRecords);
        Assert.Equal(rowCount, CountRows("Students"));
        _output.WriteLine(
            "Rows={0}; PreviewParseMs={1:F1}; LookupMs={2:F1}; PreviewTotalMs={3:F1}; " +
            "SavePrepareMs={4:F1}; TransactionMs={5:F1}; SaveTotalMs={6:F1}; TotalImportMs={7:F1}; " +
            "QueriesPreview={8}; QueriesSave={9}; WorkingSetMiB={10:F1}->{11:F1}; PrivateMiB={12:F1}->{13:F1}; Handles={14}->{15}",
            rowCount,
            preview.ParsingElapsed.TotalMilliseconds,
            preview.ExistingLrnLookupElapsed.TotalMilliseconds,
            preview.TotalElapsed.TotalMilliseconds,
            save.PreparationElapsed.TotalMilliseconds,
            save.TransactionElapsed.TotalMilliseconds,
            save.TotalElapsed.TotalMilliseconds,
            preview.TotalElapsed.TotalMilliseconds + save.TotalElapsed.TotalMilliseconds,
            preview.ExistingLrnQueries,
            save.ExistingLrnQueries,
            ToMib(workingSetBefore),
            ToMib(process.WorkingSet64),
            ToMib(privateBefore),
            ToMib(process.PrivateMemorySize64),
            handlesBefore,
            process.HandleCount);
    }

    [Fact]
    public async Task LargePreview_IsAsynchronous_ReportsProgress_AndCanBeCanceled()
    {
        using var fixture = new TestDatabaseFixture();
        var workbook = CreateWorkbook(
            fixture.Root,
            "cancel.xlsx",
            Enumerable.Range(1, 5000)
                .Select(index => Row($"8{index:00000000000}", $"STUDENT {index}"))
                .ToArray());
        using var cancellation = new CancellationTokenSource();
        var auditsBefore = CountRows("AuditLogs");
        var progressReports = 0;
        var progress = new InlineProgress<ImportOperationProgress>(update =>
        {
            progressReports++;
            if (update.Processed >= 100)
            {
                cancellation.Cancel();
            }
        });

        var previewTask = ExcelImportService.PreviewFilesAsync(
            [workbook], "2026-2027", cancellation.Token, progress);
        Assert.False(previewTask.IsCompleted);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => previewTask);
        Assert.True(progressReports > 0);
        Assert.Equal(0, CountRows("Students"));
        Assert.Equal(0, CountRows("ImportLogs"));
        Assert.Equal(auditsBefore, CountRows("AuditLogs"));
    }

    [Fact]
    public async Task ViewModel_GuardsReentry_AndUnloadCancelsActivePreview()
    {
        using var fixture = new TestDatabaseFixture();
        var workbook = CreateWorkbook(
            fixture.Root,
            "view-model-cancel.xlsx",
            Enumerable.Range(1, 5000)
                .Select(index => Row($"7{index:00000000000}", $"STUDENT {index}"))
                .ToArray());
        var viewModel = new ImportExcelViewModel();

        var activePreview = viewModel.LoadPreviewAsync([workbook]);
        Assert.True(viewModel.IsImportBusy);
        var rejectedPreview = await viewModel.LoadPreviewAsync([workbook]);
        Assert.Null(rejectedPreview);

        viewModel.OnViewUnloaded();
        var result = await activePreview;

        Assert.Null(result);
        Assert.False(viewModel.IsImportBusy);
        Assert.Contains("canceled", viewModel.SummaryText, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, CountRows("Students"));
    }

    private static string CreateWorkbook(string root, string fileName, params WorkbookRow[] rows)
    {
        var path = Path.Combine(root, fileName);
        using var workbook = new XLWorkbook();
        var worksheet = workbook.Worksheets.Add("Students");
        var headers = new[]
        {
            "ID No. / LRN", "Fullname", "Address", "Sex", "Birth Date", "Track Code", "Guardian",
            "Year1", "Y1 Section", "Year2", "Y2 Section", "Year3", "Y3 Section", "Year4", "Y4 Section"
        };
        for (var column = 0; column < headers.Length; column++)
        {
            worksheet.Cell(1, column + 1).Value = headers[column];
        }

        for (var index = 0; index < rows.Length; index++)
        {
            var row = rows[index];
            var values = new[]
            {
                row.Lrn, row.Fullname, row.Address, row.Sex, row.BirthDate, row.TrackCode, row.Guardian,
                row.Year1, row.Y1Section, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty,
                string.Empty
            };
            for (var column = 0; column < values.Length; column++)
            {
                worksheet.Cell(index + 2, column + 1).Value = values[column];
            }
        }

        workbook.SaveAs(path);
        return path;
    }

    private static WorkbookRow Row(
        string lrn,
        string fullname,
        string address = "Address",
        string sex = "F",
        string birthDate = "2008-01-01",
        string trackCode = "STEM",
        string year1 = "Grade 11",
        string y1Section = "A")
    {
        return new WorkbookRow(lrn, fullname, address, sex, birthDate, trackCode, "Guardian", year1, y1Section);
    }

    private static Student Student(string lrn, string fullname, string schoolYear)
    {
        return new Student
        {
            Lrn = lrn,
            Fullname = fullname,
            SchoolYear = schoolYear,
            PhotoStatus = "No Photo",
            RecordStatus = "Active"
        };
    }

    private static ExcelStudentPreviewRow PreviewRow(string lrn, string fullname)
    {
        return new ExcelStudentPreviewRow
        {
            SourceFileName = "direct.xlsx",
            RowNumber = 2,
            Lrn = lrn,
            Fullname = fullname,
            Status = "New"
        };
    }

    private static int CountRows(string tableName)
    {
        using var connection = DatabaseService.CreateConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = $"SELECT COUNT(*) FROM {tableName};";
        return Convert.ToInt32(command.ExecuteScalar());
    }

    private static double ToMib(long bytes) => bytes / 1024d / 1024d;

    private sealed record WorkbookRow(
        string Lrn,
        string Fullname,
        string Address,
        string Sex,
        string BirthDate,
        string TrackCode,
        string Guardian,
        string Year1,
        string Y1Section);

    private sealed class InlineProgress<T>(Action<T> report) : IProgress<T>
    {
        public void Report(T value) => report(value);
    }

    private sealed class InjectedImportException : Exception;
}
