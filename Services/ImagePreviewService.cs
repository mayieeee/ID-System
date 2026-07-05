using System.IO;
using OpenCvSharp;

namespace SchoolIdManagementSystem.Services;

public static class ImagePreviewService
{
    private const int PreviewWidth = 300;
    private const int PreviewHeight = 400;
    private const double PreviewRatio = (double)PreviewWidth / PreviewHeight;

    public static string? GenerateStudentPreview(string lrn, string? processedPhotoPath, string? originalPhotoPath)
    {
        var sourcePath = !string.IsNullOrWhiteSpace(processedPhotoPath) && File.Exists(processedPhotoPath)
            ? processedPhotoPath
            : originalPhotoPath;

        return GeneratePreview(lrn, sourcePath);
    }

    public static string? GeneratePreview(string lrn, string? sourcePath)
    {
        if (string.IsNullOrWhiteSpace(lrn) ||
            string.IsNullOrWhiteSpace(sourcePath) ||
            !File.Exists(sourcePath))
        {
            return null;
        }

        try
        {
            AppStorageService.EnsureStorageFolders();
            using var source = Cv2.ImRead(sourcePath, ImreadModes.Color);
            if (source.Empty())
            {
                return null;
            }

            var cropRect = CreateCenteredCrop(source.Width, source.Height);
            using var cropped = new Mat(source, cropRect);
            using var preview = new Mat();
            Cv2.Resize(cropped, preview, new Size(PreviewWidth, PreviewHeight), 0, 0, InterpolationFlags.Area);

            var outputPath = Path.Combine(AppStorageService.PhotoPreviewDirectory, $"{SanitizeFileName(lrn)}.jpg");
            Cv2.ImWrite(outputPath, preview, [new ImageEncodingParam(ImwriteFlags.JpegQuality, 88)]);
            return outputPath;
        }
        catch
        {
            return null;
        }
    }

    private static Rect CreateCenteredCrop(int imageWidth, int imageHeight)
    {
        var sourceRatio = (double)imageWidth / imageHeight;
        int cropWidth;
        int cropHeight;

        if (sourceRatio > PreviewRatio)
        {
            cropHeight = imageHeight;
            cropWidth = Math.Max(1, (int)Math.Round(cropHeight * PreviewRatio));
        }
        else
        {
            cropWidth = imageWidth;
            cropHeight = Math.Max(1, (int)Math.Round(cropWidth / PreviewRatio));
        }

        var x = Math.Max(0, (imageWidth - cropWidth) / 2);
        var y = Math.Max(0, (imageHeight - cropHeight) / 2);
        return new Rect(x, y, Math.Min(cropWidth, imageWidth), Math.Min(cropHeight, imageHeight));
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
