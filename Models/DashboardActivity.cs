namespace SchoolIdManagementSystem.Models;

public sealed class DashboardActivity
{
    public DashboardActivity(string title, string summary, string timestampDisplay, string result)
    {
        Title = title;
        Summary = summary;
        TimestampDisplay = timestampDisplay;
        Result = result;
    }

    public string Title { get; }
    public string Summary { get; }
    public string TimestampDisplay { get; }
    public string Result { get; }
}
