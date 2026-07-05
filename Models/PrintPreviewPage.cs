using System.Windows.Media.Imaging;

namespace SchoolIdManagementSystem.Models;

public sealed class PrintPreviewPage
{
    public int PageNumber { get; init; }
    public string SideLabel { get; init; } = string.Empty;
    public string PaperName { get; init; } = "A4";
    public double PageWidthDip { get; init; }
    public double PageHeightDip { get; init; }
    public string DebugInfo { get; init; } = string.Empty;
    public BitmapSource? Image { get; init; }
}
