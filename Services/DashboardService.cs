using SchoolIdManagementSystem.Models;

namespace SchoolIdManagementSystem.Services;

public static class DashboardService
{
    public static DashboardSummary GetSummary()
    {
        try
        {
            return new DashboardSummary
            {
                TotalStudents = Count("SELECT COUNT(*) FROM Students WHERE IFNULL(RecordStatus, 'Active') != 'Archived';"),
                ImportedRecords = Count("SELECT IFNULL(SUM(SuccessfulImports), 0) FROM ImportLogs;"),
                PhotosProcessed = Count("SELECT COUNT(*) FROM Students WHERE PhotoProcessedPath IS NOT NULL AND TRIM(PhotoProcessedPath) != '';"),
                PhotosNeedingReview = Count("SELECT COUNT(*) FROM Students WHERE PhotoStatus = 'Needs Manual Fix';"),
                PrintedIds = Count("SELECT COUNT(*) FROM PrintLogs;"),
                RecentImports = Count("SELECT COUNT(*) FROM ImportLogs;")
            };
        }
        catch
        {
            return new DashboardSummary();
        }
    }

    private static int Count(string sql)
    {
        return Convert.ToInt32(DatabaseService.ExecuteScalar(sql) ?? 0);
    }
}
