using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;

namespace SchoolIdManagementSystem.Services;

public static class WindowIconService
{
    public static void ApplyIcon(Window window)
    {
        var iconPath = ResolveAsset("app_icon.ico") ?? ResolveAsset("SchoolLogo.png");
        if (string.IsNullOrWhiteSpace(iconPath))
        {
            return;
        }

        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.DecodePixelWidth = 64;
            using var stream = File.Open(iconPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();
            window.Icon = image;
        }
        catch
        {
            // Keep the window usable even if the icon file is missing or invalid.
        }
    }

    private static string? ResolveAsset(string fileName)
    {
        var candidates = new[]
        {
            Path.Combine(Environment.CurrentDirectory, "Assets", fileName),
            Path.Combine(AppContext.BaseDirectory, "Assets", fileName)
        };

        return candidates.FirstOrDefault(File.Exists);
    }
}
