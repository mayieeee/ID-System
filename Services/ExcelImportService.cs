using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using ExcelDataReader;
using SchoolIdManagementSystem.Models;

namespace SchoolIdManagementSystem.Services;

public static class ExcelImportService
{
    private static readonly Dictionary<string, string[]> ColumnAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Fullname"] = ["Fullname", "Full Name", "Name"],
        ["Lrn"] = ["ID No. / LRN", "ID No.", "ID No", "LRN", "Student ID"],
        ["Address"] = ["Address"],
        ["Sex"] = ["Sex", "Gender"],
        ["BirthDate"] = ["Birth Date", "BirthDate", "Birthday", "Date of Birth"],
        ["TrackCode"] = ["Track Code", "TrackCode", "Track"],
        ["Guardian"] = ["Guardian", "Parent", "Parent/Guardian"],
        ["Year1"] = ["Year1", "Year 1"],
        ["Y1Section"] = ["Y1 Section", "Y1Section", "Year1 Section", "Year 1 Section"],
        ["Year2"] = ["Year2", "Year 2"],
        ["Y2Section"] = ["Y2 Section", "Y2Section", "Year2 Section", "Year 2 Section"],
        ["Year3"] = ["Year3", "Year 3"],
        ["Y3Section"] = ["Y3 Section", "Y3Section", "Year3 Section", "Year 3 Section"],
        ["Year4"] = ["Year4", "Year 4"],
        ["Y4Section"] = ["Y4 Section", "Y4Section", "Year4 Section", "Year 4 Section"]
    };

    public static ExcelImportPreviewResult PreviewFiles(IEnumerable<string> filePaths)
    {
        return PreviewFiles(filePaths.ToArray(), null, CancellationToken.None, null);
    }

    public static Task<ExcelImportPreviewResult> PreviewFilesAsync(
        IEnumerable<string> filePaths,
        string? schoolYear,
        CancellationToken cancellationToken,
        IProgress<ImportOperationProgress>? progress = null)
    {
        var files = filePaths.ToArray();
        return Task.Run(() => PreviewFiles(files, schoolYear, cancellationToken, progress), cancellationToken);
    }

    public static ImportSaveResult SavePreviewRows(
        IEnumerable<ExcelStudentPreviewRow> rows,
        IEnumerable<ImportErrorRow> previewErrors,
        string schoolYear,
        DuplicateImportAction duplicateAction)
    {
        return SavePreviewRows(rows.ToArray(), previewErrors.ToArray(), schoolYear, duplicateAction,
            CancellationToken.None, null, null);
    }

    public static Task<ImportSaveResult> SavePreviewRowsAsync(
        IEnumerable<ExcelStudentPreviewRow> rows,
        IEnumerable<ImportErrorRow> previewErrors,
        string schoolYear,
        DuplicateImportAction duplicateAction,
        CancellationToken cancellationToken,
        IProgress<ImportOperationProgress>? progress = null)
    {
        var rowSnapshot = rows.ToArray();
        var errorSnapshot = previewErrors.ToArray();
        return Task.Run(
            () => SavePreviewRows(rowSnapshot, errorSnapshot, schoolYear, duplicateAction,
                cancellationToken, progress, null),
            cancellationToken);
    }

    internal static ExcelImportPreviewResult PreviewFiles(
        IReadOnlyList<string> filePaths,
        string? schoolYear,
        CancellationToken cancellationToken,
        IProgress<ImportOperationProgress>? progress)
    {
        var totalWatch = Stopwatch.StartNew();
        var parseWatch = Stopwatch.StartNew();
        var parsedRows = new List<ExcelStudentPreviewRow>();
        var result = new ExcelImportPreviewResult
        {
            ExistingLrnChunkSize = StudentImportService.LrnLookupChunkSize
        };

        progress?.Report(new ImportOperationProgress { Message = "Reading Excel file..." });
        foreach (var filePath in filePaths)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ParseFile(filePath, parsedRows, result, cancellationToken, progress);
        }

        var duplicatedGroups = parsedRows
            .GroupBy(row => row.Lrn, StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Count() > 1)
            .ToArray();
        var duplicateLrns = duplicatedGroups
            .Select(group => group.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var group in duplicatedGroups)
        {
            var locations = string.Join(", ", group.Select(row => $"{row.SourceFileName} row {row.RowNumber}"));
            foreach (var row in group)
            {
                result.Errors.Add(Error(row.SourceFileName, row.RowNumber,
                    $"Duplicate LRN {row.Lrn} appears at {locations}. All occurrences were excluded."));
            }
        }

        var validRows = parsedRows.Where(row => !duplicateLrns.Contains(row.Lrn)).ToArray();
        parseWatch.Stop();
        result.ParsingElapsed = parseWatch.Elapsed;

        cancellationToken.ThrowIfCancellationRequested();
        progress?.Report(new ImportOperationProgress
        {
            Message = "Checking existing student records...",
            Processed = result.SourceRows,
            Total = result.SourceRows
        });
        var lookupWatch = Stopwatch.StartNew();
        var lookup = StudentImportService.GetExistingStudents(
            validRows.Select(row => row.Lrn).ToArray(), cancellationToken);
        lookupWatch.Stop();
        result.ExistingLrnLookupElapsed = lookupWatch.Elapsed;
        result.ExistingLrnQueries = lookup.QueryCount;

        foreach (var row in validRows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!lookup.Students.TryGetValue(row.Lrn, out var existing))
            {
                row.ExistsInDatabase = false;
                row.Status = "New";
            }
            else
            {
                row.ExistsInDatabase = true;
                row.Status = !string.IsNullOrWhiteSpace(schoolYear) &&
                             StudentImportService.ImportFieldsEqual(row, existing, schoolYear.Trim())
                    ? "Unchanged"
                    : "Update";
            }

            result.Rows.Add(row);
        }

        totalWatch.Stop();
        result.TotalElapsed = totalWatch.Elapsed;
        progress?.Report(new ImportOperationProgress
        {
            Message = $"Preview ready: {result.Rows.Count:N0} valid row(s), {result.Errors.Count:N0} error(s).",
            Processed = result.SourceRows,
            Total = result.SourceRows
        });
        DiagnosticLogService.Info(nameof(ExcelImportService), nameof(PreviewFiles),
            $"Excel preview completed with {result.Rows.Count:N0} valid row(s), {result.Errors.Count:N0} error(s), and {result.ExistingLrnQueries:N0} existing-LRN query(s).");
        return result;
    }

    internal static ImportSaveResult SavePreviewRows(
        IReadOnlyList<ExcelStudentPreviewRow> rows,
        IReadOnlyList<ImportErrorRow> previewErrors,
        string schoolYear,
        DuplicateImportAction duplicateAction,
        CancellationToken cancellationToken,
        IProgress<ImportOperationProgress>? progress,
        StudentImportOptions? options)
    {
        if (string.IsNullOrWhiteSpace(schoolYear))
        {
            throw new ArgumentException("School year is required.", nameof(schoolYear));
        }

        var correlationId = AuditLogService.NewCorrelationId();
        try
        {
            return StudentImportService.SaveBatch(rows, previewErrors, schoolYear.Trim(), duplicateAction,
                correlationId, cancellationToken, progress, options);
        }
        catch (OperationCanceledException)
        {
            DiagnosticLogService.Info(nameof(ExcelImportService), nameof(SavePreviewRows),
                "Excel import was canceled before the database transaction began.", correlationId);
            throw;
        }
        catch (Exception ex)
        {
            DiagnosticLogService.Error(nameof(ExcelImportService), nameof(SavePreviewRows),
                "Excel import failed and its database transaction was rolled back.", correlationId, ex);
            throw;
        }
    }

    private static void ParseFile(
        string filePath,
        ICollection<ExcelStudentPreviewRow> parsedRows,
        ExcelImportPreviewResult result,
        CancellationToken cancellationToken,
        IProgress<ImportOperationProgress>? progress)
    {
        var fileName = Path.GetFileName(filePath);
        if (!File.Exists(filePath))
        {
            result.Errors.Add(Error(fileName, 0, "File does not exist."));
            return;
        }

        try
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            using var stream = File.Open(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = ExcelReaderFactory.CreateReader(stream);

            cancellationToken.ThrowIfCancellationRequested();
            if (!reader.Read())
            {
                result.Errors.Add(Error(fileName, 0, "Worksheet is empty."));
                return;
            }

            const int headerRowNumber = 1;
            var columns = BuildColumnMap(reader);
            if (!columns.ContainsKey("Fullname"))
            {
                result.Errors.Add(Error(fileName, headerRowNumber, "Missing required column: Fullname."));
                return;
            }

            if (!columns.ContainsKey("Lrn"))
            {
                result.Errors.Add(Error(fileName, headerRowNumber, "Missing required column: ID No. / LRN."));
                return;
            }

            var rowNumber = headerRowNumber;
            while (reader.Read())
            {
                cancellationToken.ThrowIfCancellationRequested();
                rowNumber++;
                result.SourceRows++;
                var lrn = CellText(reader, columns, "Lrn");
                var fullname = CellText(reader, columns, "Fullname");

                if (string.IsNullOrWhiteSpace(lrn) && string.IsNullOrWhiteSpace(fullname))
                {
                    continue;
                }

                if (string.IsNullOrWhiteSpace(lrn))
                {
                    result.Errors.Add(Error(fileName, rowNumber, "Missing ID No. / LRN."));
                    continue;
                }

                if (string.IsNullOrWhiteSpace(fullname))
                {
                    result.Errors.Add(Error(fileName, rowNumber, "Missing Fullname."));
                    continue;
                }

                var birthDate = CellText(reader, columns, "BirthDate");
                if (!string.IsNullOrWhiteSpace(birthDate) && !IsValidDateText(birthDate))
                {
                    result.Errors.Add(Error(fileName, rowNumber, $"Invalid Birth Date format: {birthDate}."));
                    continue;
                }

                parsedRows.Add(new ExcelStudentPreviewRow
                {
                    SourceFileName = fileName,
                    RowNumber = rowNumber,
                    Lrn = lrn.Trim(),
                    Fullname = fullname.Trim(),
                    Address = CellText(reader, columns, "Address"),
                    Sex = CellText(reader, columns, "Sex"),
                    BirthDate = birthDate,
                    TrackCode = CellText(reader, columns, "TrackCode"),
                    Guardian = CellText(reader, columns, "Guardian"),
                    Year1 = CellText(reader, columns, "Year1"),
                    Y1Section = CellText(reader, columns, "Y1Section"),
                    Year2 = CellText(reader, columns, "Year2"),
                    Y2Section = CellText(reader, columns, "Y2Section"),
                    Year3 = CellText(reader, columns, "Year3"),
                    Y3Section = CellText(reader, columns, "Y3Section"),
                    Year4 = CellText(reader, columns, "Year4"),
                    Y4Section = CellText(reader, columns, "Y4Section")
                });

                if (result.SourceRows % 100 == 0)
                {
                    progress?.Report(new ImportOperationProgress
                    {
                        Message = $"Validating {result.SourceRows:N0} rows...",
                        Processed = result.SourceRows
                    });
                }
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"Could not read Excel file '{fileName}'.", ex);
        }
    }

    private static Dictionary<string, int> BuildColumnMap(IExcelDataReader reader)
    {
        var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < reader.FieldCount; index++)
        {
            var header = NormalizeHeader(CellText(reader.GetValue(index)));
            foreach (var aliasGroup in ColumnAliases)
            {
                if (aliasGroup.Value.Any(alias => NormalizeHeader(alias) == header))
                {
                    map.TryAdd(aliasGroup.Key, index);
                    break;
                }
            }
        }

        return map;
    }

    private static string? CellText(IExcelDataReader reader, Dictionary<string, int> columns, string key)
    {
        return columns.TryGetValue(key, out var columnIndex)
            ? CellText(reader.GetValue(columnIndex))
            : null;
    }

    private static string CellText(object? value)
    {
        return value switch
        {
            null => string.Empty,
            DateTime dateTime => dateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            double number when Math.Abs(number % 1) < 0.0000001 => number.ToString("0", CultureInfo.InvariantCulture),
            double number => number.ToString(CultureInfo.InvariantCulture),
            float number when Math.Abs(number % 1) < 0.0000001 => number.ToString("0", CultureInfo.InvariantCulture),
            float number => number.ToString(CultureInfo.InvariantCulture),
            decimal number => number.ToString(CultureInfo.InvariantCulture),
            _ => value.ToString()?.Trim() ?? string.Empty
        };
    }

    private static string NormalizeHeader(string value)
    {
        return new string(value.Trim().ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
    }

    private static bool IsValidDateText(string value)
    {
        return DateTime.TryParse(value, CultureInfo.CurrentCulture, DateTimeStyles.None, out _) ||
               DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out _);
    }

    private static ImportErrorRow Error(string fileName, int rowNumber, string message)
    {
        return new ImportErrorRow
        {
            SourceFileName = fileName,
            RowNumber = rowNumber,
            Message = message
        };
    }
}
