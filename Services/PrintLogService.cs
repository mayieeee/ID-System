using SchoolIdManagementSystem.Models;

namespace SchoolIdManagementSystem.Services;

public static class PrintLogService
{
    public static void AddPrintLog(PrintLog log)
    {
        DatabaseService.ExecuteNonQuery(
            """
            INSERT INTO PrintLogs (
                StudentLrn, StudentName, Facilitator, TemplateUsed,
                PrintType, IdsPerPage, PrintedAt
            )
            VALUES (
                @StudentLrn, @StudentName, @Facilitator, @TemplateUsed,
                @PrintType, @IdsPerPage, @PrintedAt
            );
            """,
            DatabaseService.Parameter("@StudentLrn", log.StudentLrn),
            DatabaseService.Parameter("@StudentName", log.StudentName),
            DatabaseService.Parameter("@Facilitator", log.Facilitator),
            DatabaseService.Parameter("@TemplateUsed", log.TemplateUsed),
            DatabaseService.Parameter("@PrintType", log.PrintType),
            DatabaseService.Parameter("@IdsPerPage", log.IdsPerPage),
            DatabaseService.Parameter("@PrintedAt", log.PrintedAt ?? DateTime.UtcNow.ToString("O")));
    }
}
