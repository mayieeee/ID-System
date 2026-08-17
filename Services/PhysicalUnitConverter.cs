namespace SchoolIdManagementSystem.Services;

public static class PhysicalUnitConverter
{
    public const double MillimetersPerInch = 25.4;
    public const double DipsPerInch = 96.0;

    public static double MillimetersToInches(double millimeters)
    {
        return millimeters / MillimetersPerInch;
    }

    public static double MillimetersToDips(double millimeters)
    {
        return MillimetersToInches(millimeters) * DipsPerInch;
    }

    public static double InchesToDips(double inches)
    {
        return inches * DipsPerInch;
    }

    public static double DipsToMillimeters(double dips)
    {
        return dips / DipsPerInch * MillimetersPerInch;
    }

    public static double MillimetersToPixelsExact(double millimeters, double dpi)
    {
        if (dpi <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(dpi), "DPI must be greater than zero.");
        }

        return MillimetersToInches(millimeters) * dpi;
    }

    public static int MillimetersToPixels(double millimeters, double dpi)
    {
        return Math.Max(1, (int)Math.Round(
            MillimetersToPixelsExact(millimeters, dpi),
            MidpointRounding.AwayFromZero));
    }

    public static double PixelsToDips(int pixels, double dpi)
    {
        if (dpi <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(dpi), "DPI must be greater than zero.");
        }

        return pixels / dpi * DipsPerInch;
    }
}
