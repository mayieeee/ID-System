namespace SchoolIdManagementSystem.Models;

public sealed class DashboardModule
{
    public DashboardModule(string key, string title, string description, string icon)
    {
        Key = key;
        Title = title;
        Description = description;
        Icon = icon;
    }

    public string Key { get; }
    public string Title { get; }
    public string Description { get; }
    public string Icon { get; }
}
