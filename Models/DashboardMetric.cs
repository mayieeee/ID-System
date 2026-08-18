namespace SchoolIdManagementSystem.Models;

public sealed class DashboardMetric
{
    public DashboardMetric(string title, string value, string description)
        : this(title, value, description, "Info")
    {
    }

    public DashboardMetric(string title, string value, string description, string tone)
    {
        Title = title;
        Value = value;
        Description = description;
        Tone = tone;
    }

    public string Title { get; }
    public string Value { get; }
    public string Description { get; }
    public string Tone { get; }
}
