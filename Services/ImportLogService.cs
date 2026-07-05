using SchoolIdManagementSystem.Models;

namespace SchoolIdManagementSystem.Services;

public static class ImportLogService
{
    public static void AddImportLog(ImportLog log)
    {
        DatabaseService.ExecuteNonQuery(
            """
            INSERT INTO ImportLogs (
                FileName, SchoolYear, TotalRows, SuccessfulImports,
                Duplicates, Errors, ImportedAt
            )
            VALUES (
                @FileName, @SchoolYear, @TotalRows, @SuccessfulImports,
                @Duplicates, @Errors, @ImportedAt
            );
            """,
            DatabaseService.Parameter("@FileName", log.FileName),
            DatabaseService.Parameter("@SchoolYear", log.SchoolYear),
            DatabaseService.Parameter("@TotalRows", log.TotalRows),
            DatabaseService.Parameter("@SuccessfulImports", log.SuccessfulImports),
            DatabaseService.Parameter("@Duplicates", log.Duplicates),
            DatabaseService.Parameter("@Errors", log.Errors),
            DatabaseService.Parameter("@ImportedAt", log.ImportedAt ?? DateTime.UtcNow.ToString("O")));
    }
}
