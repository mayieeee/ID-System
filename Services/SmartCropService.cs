using System.IO;
using OpenCvSharp;
using SchoolIdManagementSystem.Models;

namespace SchoolIdManagementSystem.Services;

public static class SmartCropService
{
    private const int OutputWidth = 600;
    private const int OutputHeight = 800;
    private const double OutputRatio = 0.75;

    public static Task<SmartCropBatchResult> ProcessMatchedPhotosAsync(
        IReadOnlyCollection<string> studentLrns,
        CancellationToken cancellationToken,
        IProgress<PhotoBatchProgress>? progress = null)
    {
        return ProcessMatchedPhotosAsync(studentLrns, cancellationToken, progress, new SmartCropExecutionOptions());
    }

    internal static Task<SmartCropBatchResult> ProcessMatchedPhotosAsync(
        IReadOnlyCollection<string> studentLrns,
        CancellationToken cancellationToken,
        IProgress<PhotoBatchProgress>? progress,
        SmartCropExecutionOptions options)
    {
        return Task.Run(() => ProcessMatchedPhotos(studentLrns, cancellationToken, progress, options));
    }

    private static SmartCropBatchResult ProcessMatchedPhotos(
        IReadOnlyCollection<string> studentLrns,
        CancellationToken cancellationToken,
        IProgress<PhotoBatchProgress>? progress,
        SmartCropExecutionOptions options)
    {
        AppStorageService.EnsureStorageFolders();

        var summary = new SmartCropSummary();
        var rows = new List<SmartCropResultRow>();
        var normalizedLrns = studentLrns
            .Where(lrn => !string.IsNullOrWhiteSpace(lrn))
            .Select(lrn => lrn.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var studentsByLrn = StudentService.GetStudentsByLrns(normalizedLrns)
            .Where(student => !string.Equals(student.RecordStatus, "Archived", StringComparison.OrdinalIgnoreCase))
            .ToDictionary(student => student.Lrn, StringComparer.OrdinalIgnoreCase);
        var cascadePath = ResolveCascadePath();

        if (!File.Exists(cascadePath))
        {
            rows.Add(new SmartCropResultRow
            {
                Status = "Needs Manual Fix",
                WarningMessage = "Face detection model is missing. Expected Assets/Cascades/haarcascade_frontalface_default.xml."
            });
            summary.Failed = normalizedLrns.Count;
            return new SmartCropBatchResult { Summary = summary, Rows = rows };
        }

        using var classifier = new CascadeClassifier(cascadePath);
        if (classifier.Empty())
        {
            rows.Add(new SmartCropResultRow
            {
                Status = "Needs Manual Fix",
                WarningMessage = "Face detection model could not be loaded."
            });
            summary.Failed = normalizedLrns.Count;
            return new SmartCropBatchResult { Summary = summary, Rows = rows };
        }

        for (var index = 0; index < normalizedLrns.Count; index++)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return new SmartCropBatchResult
                {
                    Summary = summary,
                    Rows = rows,
                    IsCanceled = true,
                    Remaining = normalizedLrns.Count - index
                };
            }

            var lrn = normalizedLrns[index];
            progress?.Report(new PhotoBatchProgress
            {
                Stage = "Auto-cropping photo",
                Current = index + 1,
                Total = normalizedLrns.Count,
                StudentLrn = lrn
            });

            SmartCropResultRow row;
            if (!studentsByLrn.TryGetValue(lrn, out var student))
            {
                row = new SmartCropResultRow
                {
                    Lrn = lrn,
                    Status = "Failed",
                    WarningMessage = "Student record was not found or is archived."
                };
            }
            else
            {
                try
                {
                    options.BeforeStudent?.Invoke(student, index);
                    row = ProcessStudent(student, classifier);
                }
                catch (Exception ex)
                {
                    row = new SmartCropResultRow
                    {
                        Lrn = student.Lrn,
                        StudentName = student.Fullname,
                        OriginalPath = student.PhotoOriginalPath,
                        ProcessedPath = student.PhotoProcessedPath,
                        PreviewPath = student.PhotoPreviewPath,
                        Status = "Failed",
                        WarningMessage = ex.Message
                    };
                    PhotoLogService.AddPhotoLog(new PhotoLog
                    {
                        StudentLrn = student.Lrn,
                        OriginalFileName = Path.GetFileName(student.PhotoOriginalPath),
                        OriginalPath = student.PhotoOriginalPath,
                        ProcessedPath = student.PhotoProcessedPath,
                        Status = "Failed",
                        WarningMessage = ex.Message
                    });
                    AuditLogService.Record("StudentPhotoCropFailed", "Photo", AuditLogService.ResultFailure, "Student photo processing failed; the batch continued with the next student.", "Student", student.Lrn);
                }
            }

            rows.Add(row);
            summary.TotalProcessed++;

            switch (row.Status)
            {
                case "Cropped":
                    summary.AutoCropped++;
                    break;
                case "Needs Manual Fix":
                    summary.NeedsReview++;
                    break;
                case "Manual":
                    summary.ManualCropNeeded++;
                    break;
                case "Failed":
                    summary.Failed++;
                    break;
                default:
                    summary.NeedsReview++;
                    break;
            }
        }

        return new SmartCropBatchResult { Summary = summary, Rows = rows };
    }

    public static SmartCropResultRow ProcessStudentPhoto(string lrn)
    {
        AppStorageService.EnsureStorageFolders();
        var student = StudentService.GetStudentByLrn(lrn);
        if (student is null)
        {
            return new SmartCropResultRow
            {
                Lrn = lrn,
                Status = "Needs Manual Fix",
                WarningMessage = "Student record was not found."
            };
        }

        var cascadePath = ResolveCascadePath();
        if (!File.Exists(cascadePath))
        {
            return UpdateStatus(student, new SmartCropResultRow
            {
                Lrn = student.Lrn,
                StudentName = student.Fullname,
                OriginalPath = student.PhotoOriginalPath
            }, "Needs Manual Fix", "Face detection model is missing.", null);
        }

        using var classifier = new CascadeClassifier(cascadePath);
        if (classifier.Empty())
        {
            return UpdateStatus(student, new SmartCropResultRow
            {
                Lrn = student.Lrn,
                StudentName = student.Fullname,
                OriginalPath = student.PhotoOriginalPath
            }, "Needs Manual Fix", "Face detection model could not be loaded.", null);
        }

        return ProcessStudent(student, classifier);
    }

    private static SmartCropResultRow ProcessStudent(Student student, CascadeClassifier classifier)
    {
        var row = new SmartCropResultRow
        {
            Lrn = student.Lrn,
            StudentName = student.Fullname,
            OriginalPath = student.PhotoOriginalPath
        };

        try
        {
            if (string.IsNullOrWhiteSpace(student.PhotoOriginalPath) || !File.Exists(student.PhotoOriginalPath))
            {
                return UpdateStatus(student, row, "Failed", "Original photo file is missing.", null);
            }

            using var source = Cv2.ImRead(student.PhotoOriginalPath, ImreadModes.Color);
            if (source.Empty())
            {
                return UpdateStatus(student, row, "Failed", "Photo file could not be opened.", null);
            }

            using var gray = new Mat();
            Cv2.CvtColor(source, gray, ColorConversionCodes.BGR2GRAY);
            Cv2.EqualizeHist(gray, gray);

            var faces = classifier.DetectMultiScale(
                gray,
                scaleFactor: 1.08,
                minNeighbors: 5,
                flags: HaarDetectionTypes.ScaleImage,
                minSize: new Size(40, 40));

            if (faces.Length == 0)
            {
                return UpdateStatus(student, row, "Needs Manual Fix", "No face detected.", null);
            }

            if (faces.Length > 1)
            {
                return UpdateStatus(student, row, "Needs Manual Fix", "Multiple faces detected.", null);
            }

            var cropRect = CreateHeadAndShouldersCrop(faces[0], source.Width, source.Height);
            if (cropRect.Width <= 0 || cropRect.Height <= 0)
            {
                return UpdateStatus(student, row, "Needs Manual Fix", "Could not calculate a valid crop area.", null);
            }

            var warning = AnalyzeCropQuality(gray, cropRect);
            using var cropped = new Mat(source, cropRect);
            using var output = new Mat();
            Cv2.Resize(cropped, output, new Size(OutputWidth, OutputHeight), 0, 0, InterpolationFlags.Cubic);

            var processedPath = Path.Combine(AppStorageService.PhotoProcessedDirectory, $"{SanitizeFileName(student.Lrn)}.jpg");
            Cv2.ImWrite(processedPath, output, [new ImageEncodingParam(ImwriteFlags.JpegQuality, 95)]);

            row.ProcessedPath = processedPath;
            var status = string.IsNullOrWhiteSpace(warning) ? "Cropped" : "Needs Manual Fix";
            return UpdateStatus(student, row, status, warning, processedPath);
        }
        catch (Exception ex)
        {
            return UpdateStatus(student, row, "Failed", ex.Message, null);
        }
    }

    private static Rect CreateHeadAndShouldersCrop(Rect face, int imageWidth, int imageHeight)
    {
        var cropHeight = face.Height * 3.2;
        var cropWidth = cropHeight * OutputRatio;

        if (cropWidth > imageWidth)
        {
            cropWidth = imageWidth;
            cropHeight = cropWidth / OutputRatio;
        }

        if (cropHeight > imageHeight)
        {
            cropHeight = imageHeight;
            cropWidth = cropHeight * OutputRatio;
        }

        var centerX = face.X + face.Width / 2.0;
        var top = face.Y - face.Height * 0.55;
        var left = centerX - cropWidth / 2.0;

        left = Math.Clamp(left, 0, Math.Max(0, imageWidth - cropWidth));
        top = Math.Clamp(top, 0, Math.Max(0, imageHeight - cropHeight));

        return new Rect(
            (int)Math.Round(left),
            (int)Math.Round(top),
            Math.Min((int)Math.Round(cropWidth), imageWidth),
            Math.Min((int)Math.Round(cropHeight), imageHeight));
    }

    private static string? AnalyzeCropQuality(Mat grayImage, Rect cropRect)
    {
        if (cropRect.Width < OutputWidth || cropRect.Height < OutputHeight)
        {
            return "Low resolution crop may appear blurry.";
        }

        using var cropGray = new Mat(grayImage, cropRect);
        var mean = Cv2.Mean(cropGray).Val0;
        if (mean < 45)
        {
            return "Photo may be too dark.";
        }

        if (mean > 220)
        {
            return "Photo may be too bright.";
        }

        using var laplacian = new Mat();
        Cv2.Laplacian(cropGray, laplacian, MatType.CV_64F);
        Cv2.MeanStdDev(laplacian, out _, out var stddev);
        var variance = stddev.Val0 * stddev.Val0;
        return variance < 60 ? "Photo may be blurry." : null;
    }

    private static SmartCropResultRow UpdateStatus(Student student, SmartCropResultRow row, string status, string? warning, string? processedPath)
    {
        if (!string.IsNullOrWhiteSpace(processedPath))
        {
            StudentService.UpdateStudentProcessedPhoto(student.Lrn, processedPath, status);
        }
        else
        {
            StudentService.UpdateStudentPhotoStatus(student.Lrn, status);
        }

        PhotoLogService.AddPhotoLog(new PhotoLog
        {
            StudentLrn = student.Lrn,
            OriginalFileName = Path.GetFileName(student.PhotoOriginalPath),
            OriginalPath = student.PhotoOriginalPath,
            ProcessedPath = processedPath,
            Status = status,
            WarningMessage = warning
        });

        row.Status = status;
        row.WarningMessage = warning ?? "Processed successfully.";
        row.ProcessedPath = processedPath;
        return row;
    }

    private static string ResolveCascadePath()
    {
        var outputPath = Path.Combine(AppContext.BaseDirectory, "Assets", "Cascades", "haarcascade_frontalface_default.xml");
        if (File.Exists(outputPath))
        {
            return outputPath;
        }

        return Path.Combine(Environment.CurrentDirectory, "Assets", "Cascades", "haarcascade_frontalface_default.xml");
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

internal sealed class SmartCropExecutionOptions
{
    public Action<Student, int>? BeforeStudent { get; init; }
}
