namespace SchoolIdManagementSystem.Views;

public sealed class PrintLogsView : PlaceholderView
{
    public PrintLogsView()
    {
        Title = "Print Logs";
        Description = "Review print history, print type, selected template, status, and failed print messages.";
        PrimaryCardTitle = "Log Filters";
        PrimaryCardText = "Date, section, student, template, and status filters will help staff find previous print jobs.";
    }
}
