namespace SchoolIdManagementSystem.Models;

public sealed class AdministrativeOperationProgress
{
    public string Stage { get; init; } = string.Empty;
    public string Message { get; init; } = string.Empty;
    public int ProcessedFiles { get; init; }
    public int TotalFiles { get; init; }
    public bool CanCancel { get; init; } = true;
    public bool IsProtectedCommit { get; init; }

    public double Percentage => TotalFiles <= 0
        ? 0
        : Math.Clamp((double)ProcessedFiles / TotalFiles * 100, 0, 100);
}
