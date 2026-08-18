using SchoolIdManagementSystem.Models;

namespace SchoolIdManagementSystem.Services;

public static class NavigationContextService
{
    public static StudentRecordsReturnContext? StudentRecordsContext { get; private set; }
    public static StudentRecordsNavigationContext? PendingStudentRecordsNavigation { get; private set; }

    public static bool HasStudentRecordsContext => StudentRecordsContext is not null;

    public static void SaveStudentRecordsContext(StudentRecordsReturnContext context)
    {
        StudentRecordsContext = context;
    }

    public static StudentRecordsReturnContext? ConsumeStudentRecordsContext()
    {
        var context = StudentRecordsContext;
        StudentRecordsContext = null;
        return context;
    }

    public static void SaveStudentRecordsNavigation(StudentRecordsNavigationContext context)
    {
        PendingStudentRecordsNavigation = context;
    }

    public static StudentRecordsNavigationContext? ConsumeStudentRecordsNavigation()
    {
        var context = PendingStudentRecordsNavigation;
        PendingStudentRecordsNavigation = null;
        return context;
    }
}
