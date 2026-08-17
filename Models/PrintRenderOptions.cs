namespace SchoolIdManagementSystem.Models;

public enum RenderPurpose
{
    Preview,
    Print
}

public sealed record PrintRenderOptions(RenderPurpose Purpose, double Dpi)
{
    public const double PreviewDpi = 96.0;
    public const double FinalPrintDpi = 300.0;

    public static PrintRenderOptions Preview { get; } = new(RenderPurpose.Preview, PreviewDpi);
    public static PrintRenderOptions FinalPrint { get; } = new(RenderPurpose.Print, FinalPrintDpi);
}
