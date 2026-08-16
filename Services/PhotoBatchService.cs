using SchoolIdManagementSystem.Models;

namespace SchoolIdManagementSystem.Services;

public static class PhotoBatchService
{
    private static readonly SemaphoreSlim WorkflowGate = new(1, 1);

    public static Task<PhotoBatchResult> ProcessFolderAsync(
        string folderPath,
        CancellationToken cancellationToken,
        IProgress<PhotoBatchProgress>? progress = null)
    {
        return ProcessFolderAsync(folderPath, cancellationToken, progress, new PhotoBatchExecutionOptions());
    }

    internal static async Task<PhotoBatchResult> ProcessFolderAsync(
        string folderPath,
        CancellationToken cancellationToken,
        IProgress<PhotoBatchProgress>? progress,
        PhotoBatchExecutionOptions options)
    {
        if (!await WorkflowGate.WaitAsync(0))
        {
            return new PhotoBatchResult { WasRejected = true };
        }

        try
        {
            return await ProcessFolderCoreAsync(folderPath, cancellationToken, progress, options);
        }
        finally
        {
            WorkflowGate.Release();
        }
    }

    private static async Task<PhotoBatchResult> ProcessFolderCoreAsync(
        string folderPath,
        CancellationToken cancellationToken,
        IProgress<PhotoBatchProgress>? progress,
        PhotoBatchExecutionOptions options)
    {
        var correlationId = AuditLogService.NewCorrelationId();
        progress?.Report(new PhotoBatchProgress { Stage = "Scanning selected folder" });
        PhotoMatchScanResult scanResult;
        try
        {
            scanResult = await Task.Run(() => options.ScanFolder(folderPath, cancellationToken));
        }
        catch (OperationCanceledException)
        {
            var canceledScan = new PhotoBatchResult { IsCanceled = true };
            RecordCompletion(canceledScan, correlationId);
            return canceledScan;
        }

        if (cancellationToken.IsCancellationRequested)
        {
            var canceledBeforeCopy = CreateResult(scanResult, new PhotoMatchConfirmationResult(), new SmartCropBatchResult(), true, scanResult.Summary.MatchedPhotos);
            RecordCompletion(canceledBeforeCopy, correlationId);
            return canceledBeforeCopy;
        }

        var confirmation = await Task.Run(() => options.ConfirmMatches(scanResult.Rows, true, cancellationToken, progress));
        if (confirmation.IsCanceled)
        {
            var remaining = confirmation.Remaining + confirmation.ProcessLrns.Count;
            var canceledDuringCopy = CreateResult(scanResult, confirmation, new SmartCropBatchResult(), true, remaining);
            RecordCompletion(canceledDuringCopy, correlationId);
            return canceledDuringCopy;
        }

        var cropResult = await options.ProcessCrops(confirmation.ProcessLrns, cancellationToken, progress);
        var result = CreateResult(scanResult, confirmation, cropResult, cropResult.IsCanceled, cropResult.Remaining);
        RecordCompletion(result, correlationId);
        return result;
    }

    private static PhotoBatchResult CreateResult(
        PhotoMatchScanResult scanResult,
        PhotoMatchConfirmationResult confirmation,
        SmartCropBatchResult cropResult,
        bool isCanceled,
        int canceledRemaining)
    {
        scanResult.Summary.CopiedPhotos = confirmation.Summary.CopiedPhotos;
        scanResult.Summary.SkippedExisting = confirmation.Summary.SkippedExisting;
        scanResult.Summary.Errors += confirmation.Summary.Errors;
        return new PhotoBatchResult
        {
            MatchSummary = scanResult.Summary,
            CropSummary = cropResult.Summary,
            MatchRows = scanResult.Rows,
            CropRows = cropResult.Rows,
            IsCanceled = isCanceled,
            CanceledRemaining = Math.Max(0, canceledRemaining)
        };
    }

    private static void RecordCompletion(PhotoBatchResult result, string correlationId)
    {
        AuditLogService.Record(
            result.IsCanceled ? "PhotoBatchCancelled" : "PhotoBatchCompleted",
            "Photo",
            result.IsCanceled ? AuditLogService.ResultCancelled : result.Failed > 0 ? AuditLogService.ResultFailure : AuditLogService.ResultSuccess,
            result.ToDisplaySummary(),
            "PhotoBatch",
            null,
            correlationId);
    }
}

internal sealed class PhotoBatchExecutionOptions
{
    public Func<string, CancellationToken, PhotoMatchScanResult> ScanFolder { get; init; } = PhotoMatchingService.ScanFolder;
    public Func<IEnumerable<PhotoMatchRow>, bool, CancellationToken, IProgress<PhotoBatchProgress>?, PhotoMatchConfirmationResult> ConfirmMatches { get; init; } =
        PhotoMatchingService.ConfirmMatchesForBatch;
    public Func<IReadOnlyCollection<string>, CancellationToken, IProgress<PhotoBatchProgress>?, Task<SmartCropBatchResult>> ProcessCrops { get; init; } =
        SmartCropService.ProcessMatchedPhotosAsync;
}
