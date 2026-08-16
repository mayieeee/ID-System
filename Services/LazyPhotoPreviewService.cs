using System.IO;

namespace SchoolIdManagementSystem.Services;

public static class LazyPhotoPreviewService
{
    private static readonly SemaphoreSlim GenerationGate = new(1, 1);

    public static async Task<string?> EnsurePreviewAsync(string studentLrn, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(studentLrn))
        {
            return null;
        }

        await GenerationGate.WaitAsync(cancellationToken);
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var student = StudentService.GetStudentRequiringPreview(studentLrn.Trim());
            if (student is null)
            {
                var current = StudentService.GetStudentByLrn(studentLrn.Trim());
                var currentPreviewPath = current?.PhotoPreviewPath;
                return !string.IsNullOrWhiteSpace(currentPreviewPath) && File.Exists(currentPreviewPath)
                    ? currentPreviewPath
                    : null;
            }

            cancellationToken.ThrowIfCancellationRequested();
            var previewPath = await Task.Run(() => ImagePreviewService.GenerateStudentPreview(
                student.Lrn,
                student.PhotoProcessedPath,
                student.PhotoOriginalPath));
            if (string.IsNullOrWhiteSpace(previewPath))
            {
                return null;
            }

            // Once image generation starts, finish this student's database update before honoring
            // cancellation so the database and generated managed file remain consistent.
            StudentService.UpdateStudentPreviewPath(student.Lrn, previewPath);
            return previewPath;
        }
        finally
        {
            GenerationGate.Release();
        }
    }
}
