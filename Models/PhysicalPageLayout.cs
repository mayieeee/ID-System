using System.Windows;
using SchoolIdManagementSystem.Services;

namespace SchoolIdManagementSystem.Models;

public sealed record PhysicalRectangle(
    double XMillimeters,
    double YMillimeters,
    double WidthMillimeters,
    double HeightMillimeters)
{
    public double RightMillimeters => XMillimeters + WidthMillimeters;
    public double BottomMillimeters => YMillimeters + HeightMillimeters;

    public Rect ToDipRect()
    {
        return new Rect(
            PhysicalUnitConverter.MillimetersToDips(XMillimeters),
            PhysicalUnitConverter.MillimetersToDips(YMillimeters),
            PhysicalUnitConverter.MillimetersToDips(WidthMillimeters),
            PhysicalUnitConverter.MillimetersToDips(HeightMillimeters));
    }
}

public sealed record PhysicalCardPlacement(
    int SlotIndex,
    int StudentOffset,
    PhysicalRectangle Bounds);

public sealed class PhysicalPageLayout
{
    public string PaperName { get; init; } = string.Empty;
    public string PaperOrientation { get; init; } = string.Empty;
    public string SideLabel { get; init; } = string.Empty;
    public double PageWidthMillimeters { get; init; }
    public double PageHeightMillimeters { get; init; }
    public double CardWidthMillimeters { get; init; }
    public double CardHeightMillimeters { get; init; }
    public double MarginMillimeters { get; init; }
    public double HorizontalGapMillimeters { get; init; }
    public double VerticalGapMillimeters { get; init; }
    public int Columns { get; init; }
    public int Rows { get; init; }
    public int Capacity { get; init; }
    public bool RotateCardsForPrinting { get; init; }
    public IReadOnlyList<PhysicalCardPlacement> Cards { get; init; } = [];

    public double PageWidthDip => PhysicalUnitConverter.MillimetersToDips(PageWidthMillimeters);
    public double PageHeightDip => PhysicalUnitConverter.MillimetersToDips(PageHeightMillimeters);
}
