using System.IO;
using System.Globalization;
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
        var result = new ExcelImportPreviewResult();
        var seenLrns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var files = filePaths.ToList();
        var correlationId = AuditLogService.NewCorrelationId();
        AuditLogService.Record("ExcelImportStarted", "Import", AuditLogService.ResultSuccess, $"Excel import preview started for {files.Count:N0} file(s).", correlationId: correlationId);

        foreach (var filePath in files)
        {
            PreviewFile(filePath, result, seenLrns);
        }

        AuditLogService.Record("ExcelImportPreviewCompleted", "Import", result.Errors.Count == 0 ? AuditLogService.ResultSuccess : AuditLogService.ResultFailure, $"Excel import preview completed with {result.Rows.Count:N0} ready row(s) and {result.Errors.Count:N0} error(s).", correlationId: correlationId);

        return result;
    }

    public static ImportSaveResult SavePreviewRows(
        IEnumerable<ExcelStudentPreviewRow> rows,
        IEnumerable<ImportErrorRow> previewErrors,
        string schoolYear,
        DuplicateImportAction duplicateAction)
    {
        var rowsList = rows.ToList();
        var errorsList = previewErrors.ToList();
        var correlationId = AuditLogService.NewCorrelationId();
        AuditLogService.Record("ExcelImportStarted", "Import", AuditLogService.ResultSuccess, $"Excel import save started for {rowsList.Count:N0} preview row(s).", correlationId: correlationId);
        var result = new ImportSaveResult
        {
            TotalRows = rowsList.Count,
            Errors = errorsList.Count
        };
        var fileResults = rowsList
            .Select(row => row.SourceFileName)
            .Concat(errorsList.Select(error => error.SourceFileName))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToDictionary(fileName => fileName, _ => new ImportSaveResult(), StringComparer.OrdinalIgnoreCase);

        foreach (var fileGroup in rowsList.GroupBy(row => row.SourceFileName))
        {
            fileResults[fileGroup.Key].TotalRows = fileGroup.Count();
        }

        foreach (var errorGroup in errorsList.GroupBy(error => error.SourceFileName))
        {
            fileResults[errorGroup.Key].Errors = errorGroup.Count();
        }

        foreach (var row in rowsList)
        {
            try
            {
                var fileResult = fileResults[row.SourceFileName];
                var existing = StudentService.GetStudentByLrn(row.Lrn);
                if (existing is not null)
                {
                    result.Duplicates++;
                    fileResult.Duplicates++;

                    if (duplicateAction == DuplicateImportAction.Skip)
                    {
                        result.SkippedDuplicates++;
                        fileResult.SkippedDuplicates++;
                        AuditLogService.Record("DuplicateRecordSkipped", "Import", AuditLogService.ResultSuccess, "Duplicate student record skipped during import.", "Student", row.Lrn, correlationId);
                        continue;
                    }

                    var updatedStudent = row.ToStudent(schoolYear);
                    updatedStudent.PhotoOriginalPath = existing.PhotoOriginalPath;
                    updatedStudent.PhotoProcessedPath = existing.PhotoProcessedPath;
                    updatedStudent.PhotoPreviewPath = existing.PhotoPreviewPath;
                    updatedStudent.SignaturePath = existing.SignaturePath;
                    updatedStudent.PhotoStatus = existing.PhotoStatus;
                    updatedStudent.RecordStatus = existing.RecordStatus;
                    updatedStudent.CreatedAt = existing.CreatedAt;

                    StudentService.UpdateStudent(updatedStudent);
                    result.UpdatedRecords++;
                    result.SuccessfulImports++;
                    fileResult.UpdatedRecords++;
                    fileResult.SuccessfulImports++;
                    AuditLogService.Record("DuplicateRecordUpdated", "Import", AuditLogService.ResultSuccess, "Duplicate student record updated during import.", "Student", row.Lrn, correlationId);
                    continue;
                }

                StudentService.AddStudent(row.ToStudent(schoolYear));
                result.NewRecords++;
                result.SuccessfulImports++;
                fileResult.NewRecords++;
                fileResult.SuccessfulImports++;
            }
            catch
            {
                result.Errors++;
                fileResults[row.SourceFileName].Errors++;
            }
        }

        foreach (var fileResult in fileResults)
        {
            ImportLogService.AddImportLog(new ImportLog
            {
                FileName = fileResult.Key,
                SchoolYear = schoolYear,
                TotalRows = fileResult.Value.TotalRows,
                SuccessfulImports = fileResult.Value.SuccessfulImports,
                Duplicates = fileResult.Value.Duplicates,
                Errors = fileResult.Value.Errors,
                ImportedAt = DateTime.UtcNow.ToString("O")
            });
        }

        AuditLogService.Record("ExcelImportCompleted", "Import", result.Errors == 0 ? AuditLogService.ResultSuccess : AuditLogService.ResultFailure, $"Excel import completed: {result.SuccessfulImports:N0} saved, {result.Duplicates:N0} duplicate(s), {result.Errors:N0} error(s).", correlationId: correlationId);

        return result;
    }

    private static void PreviewFile(string filePath, ExcelImportPreviewResult result, HashSet<string> seenLrns)
    {
        var fileName = Path.GetFileName(filePath);

        try
        {
            if (!File.Exists(filePath))
            {
                result.Errors.Add(Error(fileName, 0, "File does not exist."));
                return;
            }

            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

            using var stream = File.Open(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = ExcelReaderFactory.CreateReader(stream);

            if (!reader.Read())
            {
                result.Errors.Add(Error(fileName, 0, "Worksheet is empty."));
                return;
            }

            var headerRowNumber = 1;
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
                rowNumber++;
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

                if (!seenLrns.Add(lrn))
                {
                    result.Errors.Add(Error(fileName, rowNumber, $"Duplicate LRN in selected Excel files: {lrn}."));
                    continue;
                }

                var birthDate = CellText(reader, columns, "BirthDate");
                if (!string.IsNullOrWhiteSpace(birthDate) && !IsValidDateText(birthDate))
                {
                    result.Errors.Add(Error(fileName, rowNumber, $"Invalid Birth Date format: {birthDate}."));
                    continue;
                }

                var exists = StudentService.GetStudentByLrn(lrn) is not null;
                result.Rows.Add(new ExcelStudentPreviewRow
                {
                    SourceFileName = fileName,
                    RowNumber = rowNumber,
                    Lrn = lrn,
                    Fullname = fullname,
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
                    Y4Section = CellText(reader, columns, "Y4Section"),
                    ExistsInDatabase = exists,
                    Status = exists ? "Duplicate in database" : "Ready"
                });
            }
        }
        catch (Exception ex)
        {
            result.Errors.Add(Error(fileName, 0, $"Could not read file: {ex.Message}"));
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
        if (!columns.TryGetValue(key, out var columnIndex))
        {
            return null;
        }

        return CellText(reader.GetValue(columnIndex));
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
