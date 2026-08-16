namespace SchoolIdManagementSystem.Models;

public sealed class PhotoBatchResult
{
    public PhotoMatchSummary MatchSummary { get; init; } = new();
    public SmartCropSummary CropSummary { get; init; } = new();
    public IReadOnlyList<PhotoMatchRow> MatchRows { get; init; } = [];
    public IReadOnlyList<SmartCropResultRow> CropRows { get; init; } = [];
    public bool IsCanceled { get; init; }
    public bool WasRejected { get; init; }
    public int CanceledRemaining { get; init; }
    public int Matched => MatchSummary.MatchedPhotos;
    public int Processed => CropSummary.TotalProcessed;
    public int Skipped => MatchSummary.SkippedExisting;
    public int Failed => MatchSummary.Errors + CropSummary.Failed;

    public string ToDisplaySummary()
    {
        if (WasRejected)
        {
            return "Another Photo Management batch is already running.";
        }

        var summary = $"Matched: {Matched:N0}; Processed: {Processed:N0}; Skipped: {Skipped:N0}; Failed: {Failed:N0}";
        return IsCanceled ? $"{summary}; Canceled before remaining: {CanceledRemaining:N0}." : $"{summary}.";
    }
}

public sealed class PhotoBatchProgress
{
    public string Stage { get; init; } = string.Empty;
    public int Current { get; init; }
    public int Total { get; init; }
    public string? StudentLrn { get; init; }

    public string ToDisplayText()
    {
        var count = Total > 0 ? $"{Current:N0} of {Total:N0}" : string.Empty;
        var student = string.IsNullOrWhiteSpace(StudentLrn) ? string.Empty : $" Student: {StudentLrn}.";
        return string.Join(" ", new[] { Stage, count }.Where(value => !string.IsNullOrWhiteSpace(value))) + student;
    }
}

public sealed class PhotoMatchConfirmationResult
{
    public PhotoMatchSummary Summary { get; init; } = new();
    public IReadOnlyList<string> ProcessLrns { get; init; } = [];
    public bool IsCanceled { get; init; }
    public int Remaining { get; init; }
}

public sealed class SmartCropBatchResult
{
    public SmartCropSummary Summary { get; init; } = new();
    public IReadOnlyList<SmartCropResultRow> Rows { get; init; } = [];
    public bool IsCanceled { get; init; }
    public int Remaining { get; init; }
}
