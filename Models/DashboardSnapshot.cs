namespace SchoolIdManagementSystem.Models;

public sealed class DashboardSnapshot
{
    public string? SchoolYear { get; init; }
    public DashboardSummary Summary { get; init; } = new();
    public IReadOnlyList<SectionFolder> RecentSections { get; init; } = [];
    public IReadOnlyList<DashboardActivity> RecentActivities { get; init; } = [];
    public string BackupStatusMessage { get; init; } = string.Empty;
    public bool IsBackupDue { get; init; }
    public int QueryCount { get; init; }
    public int ProjectionRowsMaterialized { get; init; }
    public TimeSpan LoadElapsed { get; init; }
}
