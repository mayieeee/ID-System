namespace SchoolIdManagementSystem.Models;

public sealed class ImportOperationProgress
{
    public string Message { get; init; } = string.Empty;
    public int Processed { get; init; }
    public int Total { get; init; }
    public bool CanCancel { get; init; } = true;

    public double Percentage => Total <= 0
        ? 0
        : Math.Clamp((double)Processed / Total * 100, 0, 100);
}
