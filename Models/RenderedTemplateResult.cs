using System.Windows.Media.Imaging;

namespace SchoolIdManagementSystem.Models;

public sealed class RenderedTemplateResult
{
    public BitmapSource? FrontImage { get; set; }
    public BitmapSource? BackImage { get; set; }
    public string WarningMessage { get; set; } = string.Empty;
}
