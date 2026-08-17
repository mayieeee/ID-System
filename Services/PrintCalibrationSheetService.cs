using System.Globalization;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using SchoolIdManagementSystem.Models;

namespace SchoolIdManagementSystem.Services;

/// <summary>
/// Produces a test-only, physically dimensioned page for manual printer acceptance.
/// It is intentionally not exposed by the application UI.
/// </summary>
internal static class PrintCalibrationSheetService
{
    internal static DocumentPage Create(PaperSizeOption paperSize, string paperOrientation)
    {
        var layout = PrintLayoutService.CreatePhysicalPageLayout(
            paperSize,
            paperOrientation,
            PrintLayoutService.KeepTemplateOrientation,
            PrintLayoutService.IdSpacingCm,
            cardCount: 1,
            templateIsPortrait: false,
            sideLabel: "Calibration");
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            context.DrawRectangle(Brushes.White, null, new Rect(0, 0, layout.PageWidthDip, layout.PageHeightDip));
            var card = layout.Cards[0].Bounds.ToDipRect();
            context.DrawRectangle(null, new Pen(Brushes.Black, 1), card);
            DrawReferenceBar(context, card.X, card.Y + PhysicalUnitConverter.MillimetersToDips(8), horizontal: true);
            DrawReferenceBar(context, card.X + PhysicalUnitConverter.MillimetersToDips(8), card.Y, horizontal: false);
            DrawLabel(context, "85 mm × 55 mm card outline", new Point(card.X + 45, card.Y + 45));
            DrawLabel(context, "10 mm", new Point(card.X + 5, card.Y + PhysicalUnitConverter.MillimetersToDips(8) + 4));
            DrawLabel(
                context,
                $"{paperSize.Name} {paperOrientation} — print at 100% / Actual size",
                new Point(PhysicalUnitConverter.MillimetersToDips(4.5), layout.PageHeightDip - 32));
        }

        var size = new Size(layout.PageWidthDip, layout.PageHeightDip);
        var bounds = new Rect(size);
        return new DocumentPage(visual, size, bounds, bounds);
    }

    private static void DrawReferenceBar(DrawingContext context, double x, double y, bool horizontal)
    {
        var tenMillimeters = PhysicalUnitConverter.MillimetersToDips(10);
        var end = horizontal ? new Point(x + tenMillimeters, y) : new Point(x, y + tenMillimeters);
        var start = new Point(x, y);
        var pen = new Pen(Brushes.Black, 2);
        context.DrawLine(pen, start, end);
        var tick = PhysicalUnitConverter.MillimetersToDips(1.5);
        if (horizontal)
        {
            context.DrawLine(pen, new Point(x, y - tick), new Point(x, y + tick));
            context.DrawLine(pen, new Point(end.X, y - tick), new Point(end.X, y + tick));
        }
        else
        {
            context.DrawLine(pen, new Point(x - tick, y), new Point(x + tick, y));
            context.DrawLine(pen, new Point(x - tick, end.Y), new Point(x + tick, end.Y));
        }
    }

    private static void DrawLabel(DrawingContext context, string value, Point position)
    {
        var text = new FormattedText(
            value,
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            new Typeface("Arial"),
            9,
            Brushes.Black,
            1.0);
        context.DrawText(text, position);
    }
}
