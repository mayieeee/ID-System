using System.IO;
using SchoolIdManagementSystem.Models;

namespace SchoolIdManagementSystem.Services;

public static class PhotoMatchingService
{
    private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg",
        ".jpeg",
        ".png"
    };

    public static PhotoMatchScanResult ScanFolder(string folderPath)
    {
        var result = new PhotoMatchScanResult();

        if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath))
        {
            result.Rows.Add(new PhotoMatchRow
            {
                Status = PhotoMatchStatus.Error,
                Message = "Selected folder does not exist."
            });
            result.Summary.Errors = 1;
            return result;
        }

        var imageFiles = Directory
            .EnumerateFiles(folderPath)
            .Where(path => SupportedExtensions.Contains(Path.GetExtension(path)))
            .OrderBy(Path.GetFileName)
            .ToList();

        result.Summary.TotalPhotosFound = imageFiles.Count;

        var duplicateLrns = imageFiles
            .Select(path => Path.GetFileNameWithoutExtension(path).Trim())
            .Where(lrn => !string.IsNullOrWhiteSpace(lrn))
            .GroupBy(lrn => lrn, StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var filePath in imageFiles)
        {
            var fileName = Path.GetFileName(filePath);
            var lrn = Path.GetFileNameWithoutExtension(filePath).Trim();

            if (duplicateLrns.Contains(lrn))
            {
                result.Summary.Duplicates++;
                result.Rows.Add(new PhotoMatchRow
                {
                    Status = PhotoMatchStatus.Duplicate,
                    Lrn = lrn,
                    FileName = fileName,
                    SourcePath = filePath,
                    Message = "More than one photo file has this LRN filename."
                });
                continue;
            }

            var student = StudentService.GetStudentByLrn(lrn);
            if (student is null)
            {
                result.Summary.UnmatchedPhotos++;
                result.Rows.Add(new PhotoMatchRow
                {
                    Status = PhotoMatchStatus.Unmatched,
                    Lrn = lrn,
                    FileName = fileName,
                    SourcePath = filePath,
                    Message = "No student record found with this LRN."
                });
                continue;
            }

            result.Summary.MatchedPhotos++;
            result.Rows.Add(new PhotoMatchRow
            {
                Status = PhotoMatchStatus.Matched,
                Lrn = lrn,
                StudentName = student.Fullname,
                FileName = fileName,
                SourcePath = filePath,
                CanProcess = true,
                Message = string.IsNullOrWhiteSpace(student.PhotoOriginalPath)
                    ? "Ready to copy and attach to student."
                    : "Student already has an original photo. Enable replace to overwrite."
            });
        }

        var matchedLrns = result.Rows
            .Where(row => row.Status == PhotoMatchStatus.Matched)
            .Select(row => row.Lrn)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var studentsWithoutPhotos = StudentService.GetAllStudents()
            .Where(student => !string.Equals(student.RecordStatus, "Archived", StringComparison.OrdinalIgnoreCase))
            .Where(student => string.IsNullOrWhiteSpace(student.PhotoOriginalPath))
            .Where(student => !matchedLrns.Contains(student.Lrn))
            .OrderBy(student => SchoolIdManagementSystem.Helpers.StudentNameSorter.SortKey(student.Fullname))
            .ThenBy(student => student.Fullname)
            .ToList();

        result.Summary.MissingPhotos = studentsWithoutPhotos.Count;
        foreach (var student in studentsWithoutPhotos)
        {
            result.Rows.Add(new PhotoMatchRow
            {
                Status = PhotoMatchStatus.MissingStudentPhoto,
                Lrn = student.Lrn,
                StudentName = student.Fullname,
                Message = "Student does not have an original photo yet."
            });
        }

        return result;
    }

    public static PhotoMatchSummary ConfirmMatches(IEnumerable<PhotoMatchRow> rows, bool replaceExistingPhotos)
    {
        AppStorageService.EnsureStorageFolders();
        var summary = new PhotoMatchSummary();

        foreach (var row in rows.Where(row => row.CanProcess))
        {
            var sourcePath = row.SourcePath;
            if (string.IsNullOrWhiteSpace(sourcePath))
            {
                row.Status = PhotoMatchStatus.Error;
                row.Message = "Source photo path is missing.";
                summary.Errors++;
                continue;
            }

            summary.TotalPhotosFound++;

            try
            {
                var student = StudentService.GetStudentByLrn(row.Lrn);
                if (student is null)
                {
                    row.Status = PhotoMatchStatus.Unmatched;
                    row.Message = "Student no longer exists in the database.";
                    summary.UnmatchedPhotos++;
                    continue;
                }

                if (!replaceExistingPhotos && !string.IsNullOrWhiteSpace(student.PhotoOriginalPath))
                {
                    row.Status = PhotoMatchStatus.SkippedExisting;
                    row.Message = "Skipped because this student already has a photo.";
                    summary.SkippedExisting++;
                    continue;
                }

                var extension = Path.GetExtension(sourcePath);
                var storedFileName = $"{SanitizeFileName(row.Lrn)}{extension.ToLowerInvariant()}";
                var storedPath = Path.Combine(AppStorageService.PhotoOriginalDirectory, storedFileName);

                if (File.Exists(storedPath) && !replaceExistingPhotos)
                {
                    row.Status = PhotoMatchStatus.SkippedExisting;
                    row.Message = "Skipped because a stored photo already exists.";
                    summary.SkippedExisting++;
                    continue;
                }

                File.Copy(sourcePath, storedPath, overwrite: replaceExistingPhotos);
                StudentService.UpdateStudentOriginalPhoto(row.Lrn, storedPath, "Needs Manual Fix");
                PhotoLogService.AddPhotoLog(new PhotoLog
                {
                    StudentLrn = row.Lrn,
                    OriginalFileName = row.FileName,
                    OriginalPath = storedPath,
                    Status = "Original Photo Matched",
                    WarningMessage = null
                });

                row.StoredPath = storedPath;
                row.Status = PhotoMatchStatus.Copied;
                row.Message = "Copied to managed storage and attached to student.";
                summary.CopiedPhotos++;
                summary.MatchedPhotos++;
            }
            catch (Exception ex)
            {
                row.Status = PhotoMatchStatus.Error;
                row.Message = ex.Message;
                summary.Errors++;
            }
        }

        return summary;
    }

    private static string SanitizeFileName(string value)
    {
        foreach (var invalidChar in Path.GetInvalidFileNameChars())
        {
            value = value.Replace(invalidChar, '_');
        }

        return value;
    }
}
