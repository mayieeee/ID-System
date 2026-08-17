namespace SchoolIdManagementSystem.Models;

public sealed record PrintSubmissionResult(
    bool Submitted,
    bool Cancelled,
    string Message)
{
    public static PrintSubmissionResult NotSubmitted(string message) => new(false, false, message);
    public static PrintSubmissionResult CancelledByOperator() => new(false, true, "Printing was cancelled before a job was submitted.");
    public static PrintSubmissionResult SubmittedWithWarning(string warning) => new(true, false, warning);
}

internal sealed record PrinterMediaSize(double WidthDip, double HeightDip);

internal sealed record PrinterImageableArea(
    double OriginXDip,
    double OriginYDip,
    double ExtentWidthDip,
    double ExtentHeightDip);

internal sealed record PrinterCapabilitySnapshot(
    IReadOnlyList<PrinterMediaSize> MediaSizes,
    PrinterImageableArea? ImageableArea);

internal sealed record PrinterCompatibilityResult(
    bool IsCompatible,
    bool CapabilitiesKnown,
    string Message)
{
    public static PrinterCompatibilityResult Compatible() => new(true, true, string.Empty);
    public static PrinterCompatibilityResult Unknown(string message) => new(true, false, message);
    public static PrinterCompatibilityResult Incompatible(string message) => new(false, true, message);
}
