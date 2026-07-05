using System.Windows.Media.Imaging;

namespace SchoolIdManagementSystem.Models;

public sealed class RenderedIdCard
{
    public Student Student { get; init; } = new();
    public BitmapSource? FrontImage { get; init; }
    public BitmapSource? BackImage { get; init; }
    public string? WarningMessage { get; init; }
}
