using System.IO;

namespace SchoolIdManagementSystem.Models;

public sealed class IdTemplate
{
    public int Id { get; set; }
    public string TemplateName { get; set; } = string.Empty;
    public string? TemplateCategory { get; set; }
    public string FrontImagePath { get; set; } = string.Empty;
    public string BackImagePath { get; set; } = string.Empty;
    public string FrontLayoutJsonPath { get; set; } = string.Empty;
    public string BackLayoutJsonPath { get; set; } = string.Empty;
    public int IsDefault { get; set; }
    public int IsActive { get; set; } = 1;
    public string? CreatedAt { get; set; }
    public string? UpdatedAt { get; set; }

    public string ResolvedFrontImagePath => ResolvePath(FrontImagePath);
    public string ResolvedBackImagePath => ResolvePath(BackImagePath);
    public string DefaultLabel => IsDefault == 1 ? "Default" : "Not default";
    public string ActiveLabel => IsActive == 1 ? "Active" : "Inactive";

    private static string ResolvePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || Path.IsPathRooted(path))
        {
            return path;
        }

        var appDataPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "SchoolIDManagement",
            path);
        if (File.Exists(appDataPath))
        {
            return appDataPath;
        }

        var currentPath = Path.Combine(Environment.CurrentDirectory, path);
        if (File.Exists(currentPath))
        {
            return currentPath;
        }

        var outputPath = Path.Combine(AppContext.BaseDirectory, path);
        return File.Exists(outputPath) ? outputPath : appDataPath;
    }
}
