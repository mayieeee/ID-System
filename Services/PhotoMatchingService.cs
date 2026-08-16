using System.IO;
using System.Security.Cryptography;
using Microsoft.Data.Sqlite;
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
        return ScanFolder(folderPath, CancellationToken.None);
    }

    public static PhotoMatchScanResult ScanFolder(string folderPath, CancellationToken cancellationToken)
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

        var imageFiles = new List<string>();
        foreach (var path in Directory.EnumerateFiles(folderPath))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (SupportedExtensions.Contains(Path.GetExtension(path)))
            {
                imageFiles.Add(path);
            }
        }
        imageFiles.Sort((left, right) => StringComparer.OrdinalIgnoreCase.Compare(Path.GetFileName(left), Path.GetFileName(right)));

        result.Summary.TotalPhotosFound = imageFiles.Count;

        var duplicateLrns = imageFiles
            .Select(path => Path.GetFileNameWithoutExtension(path).Trim())
            .Where(lrn => !string.IsNullOrWhiteSpace(lrn))
            .GroupBy(lrn => lrn, StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var candidateLrns = imageFiles
            .Select(path => Path.GetFileNameWithoutExtension(path).Trim())
            .Where(lrn => !string.IsNullOrWhiteSpace(lrn) && !duplicateLrns.Contains(lrn))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var studentsByLrn = StudentService.GetStudentsByLrns(candidateLrns)
            .ToDictionary(student => student.Lrn, StringComparer.OrdinalIgnoreCase);

        foreach (var filePath in imageFiles)
        {
            cancellationToken.ThrowIfCancellationRequested();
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

            if (!studentsByLrn.TryGetValue(lrn, out var student))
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
        var matchedStudentsWithoutPhotos = matchedLrns.Count(lrn =>
            studentsByLrn.TryGetValue(lrn, out var student) && string.IsNullOrWhiteSpace(student.PhotoOriginalPath));
        result.Summary.MissingPhotos = Math.Max(0, StudentService.CountActiveStudentsWithoutOriginalPhoto() - matchedStudentsWithoutPhotos);

        return result;
    }

    public static PhotoMatchSummary ConfirmMatches(IEnumerable<PhotoMatchRow> rows, bool replaceExistingPhotos)
    {
        return ConfirmMatchesForBatch(rows, replaceExistingPhotos, CancellationToken.None).Summary;
    }

    public static PhotoMatchConfirmationResult ConfirmMatchesForBatch(
        IEnumerable<PhotoMatchRow> rows,
        bool replaceExistingPhotos,
        CancellationToken cancellationToken,
        IProgress<PhotoBatchProgress>? progress = null)
    {
        AppStorageService.EnsureStorageFolders();
        var summary = new PhotoMatchSummary();
        var processLrns = new List<string>();
        var candidates = rows
            .Where(row => row.CanProcess && !string.IsNullOrWhiteSpace(row.Lrn))
            .GroupBy(row => row.Lrn.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .ToList();
        var studentsByLrn = StudentService.GetStudentsByLrns(candidates.Select(row => row.Lrn).ToArray())
            .ToDictionary(student => student.Lrn, StringComparer.OrdinalIgnoreCase);

        for (var index = 0; index < candidates.Count; index++)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return new PhotoMatchConfirmationResult
                {
                    Summary = summary,
                    ProcessLrns = processLrns,
                    IsCanceled = true,
                    Remaining = candidates.Count - index
                };
            }

            var row = candidates[index];
            progress?.Report(new PhotoBatchProgress
            {
                Stage = "Copying matched photo",
                Current = index + 1,
                Total = candidates.Count,
                StudentLrn = row.Lrn
            });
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
                if (!studentsByLrn.TryGetValue(row.Lrn.Trim(), out var student))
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

                if (File.Exists(storedPath) && FilesHaveSameContent(sourcePath, storedPath))
                {
                    row.StoredPath = storedPath;
                    row.Status = PhotoMatchStatus.SkippedUnchanged;
                    row.Message = "Skipped because the selected photo is unchanged.";
                    summary.SkippedExisting++;
                    continue;
                }

                CopyAndAttachPhotoSafely(sourcePath, storedPath, student, replaceExistingPhotos);
                row.StoredPath = storedPath;
                row.Status = PhotoMatchStatus.Copied;
                row.Message = "Copied to managed storage and attached to student.";
                summary.CopiedPhotos++;
                summary.MatchedPhotos++;
                processLrns.Add(row.Lrn.Trim());
                try
                {
                    PhotoLogService.AddPhotoLog(new PhotoLog
                    {
                        StudentLrn = row.Lrn,
                        OriginalFileName = row.FileName,
                        OriginalPath = storedPath,
                        Status = "Original Photo Matched",
                        WarningMessage = null
                    });
                }
                catch (Exception ex)
                {
                    row.Message += " The photo was attached, but its matching log could not be written.";
                    DiagnosticLogService.Warning(nameof(PhotoMatchingService), nameof(ConfirmMatchesForBatch), "A matched photo was attached, but its photo log could not be written.", null, ex);
                    throw;
                }
            }
            catch (SqliteException)
            {
                throw;
            }
            catch (Exception ex)
            {
                row.Status = PhotoMatchStatus.Error;
                row.Message = ex.Message;
                summary.Errors++;
            }
        }

        return new PhotoMatchConfirmationResult
        {
            Summary = summary,
            ProcessLrns = processLrns
        };
    }

    private static void CopyAndAttachPhotoSafely(string sourcePath, string storedPath, Student student, bool replaceExistingPhotos)
    {
        var incomingPath = storedPath + $".incoming_{Guid.NewGuid():N}";
        var backupPath = storedPath + $".previous_{Guid.NewGuid():N}";
        var destinationExisted = File.Exists(storedPath);
        try
        {
            File.Copy(sourcePath, incomingPath, overwrite: false);
            if (destinationExisted)
            {
                if (!replaceExistingPhotos)
                {
                    throw new IOException("A managed photo already exists for this student.");
                }

                File.Replace(incomingPath, storedPath, backupPath, ignoreMetadataErrors: true);
            }
            else
            {
                File.Move(incomingPath, storedPath);
            }

            try
            {
                if (string.IsNullOrWhiteSpace(student.PhotoOriginalPath))
                {
                    StudentService.UpdateStudentOriginalPhoto(student.Lrn, storedPath, "Needs Manual Fix");
                }
                else
                {
                    StudentService.ReplaceStudentOriginalPhoto(student.Lrn, storedPath, "Needs Manual Fix");
                }
            }
            catch
            {
                if (destinationExisted && File.Exists(backupPath))
                {
                    File.Replace(backupPath, storedPath, null, ignoreMetadataErrors: true);
                }
                else if (!destinationExisted && File.Exists(storedPath))
                {
                    File.Delete(storedPath);
                }

                throw;
            }
        }
        finally
        {
            TryDelete(incomingPath);
            TryDelete(backupPath);
        }
    }

    private static bool FilesHaveSameContent(string leftPath, string rightPath)
    {
        if (string.Equals(Path.GetFullPath(leftPath), Path.GetFullPath(rightPath), StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var leftInfo = new FileInfo(leftPath);
        var rightInfo = new FileInfo(rightPath);
        if (!leftInfo.Exists || !rightInfo.Exists || leftInfo.Length != rightInfo.Length)
        {
            return false;
        }

        using var left = File.OpenRead(leftPath);
        using var right = File.OpenRead(rightPath);
        return CryptographicOperations.FixedTimeEquals(SHA256.HashData(left), SHA256.HashData(right));
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // Temporary file cleanup is best effort. The database never points at these paths.
        }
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
