using System.Globalization;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SchoolIdManagementSystem.Models;

namespace SchoolIdManagementSystem.Services;

public static class PrintLayoutService
{
    public const double CardLongEdgeMillimeters = 85.0;
    public const double CardShortEdgeMillimeters = 55.0;
    public const double PortraitIdWidthCm = CardShortEdgeMillimeters / 10.0;
    public const double PortraitIdHeightCm = CardLongEdgeMillimeters / 10.0;
    public const double LandscapeIdWidthCm = CardLongEdgeMillimeters / 10.0;
    public const double LandscapeIdHeightCm = CardShortEdgeMillimeters / 10.0;
    public const double IdSpacingCm = 0.25;
    internal const double LayoutToleranceMillimeters = 0.01;
    private const double MarginMillimeters = 4.5;
    public const string PaperPortrait = "Portrait";
    public const string PaperLandscape = "Landscape";
    public const string KeepTemplateOrientation = "Keep Template Orientation";
    public const string RotateForPrinting = "Rotate 90° for Printing";

    public static IReadOnlyList<PaperSizeOption> PaperSizes { get; } =
    [
        new("A4", 21.0, 29.7),
        new("Short / Letter", 21.59, 27.94),
        new("Long / 8.5 x 13", 21.59, 33.02),
        new("Legal / 8.5 x 14", 21.59, 35.56)
    ];

    public static double CmToDip(double cm)
    {
        return PhysicalUnitConverter.MillimetersToDips(cm * 10.0);
    }

    public static List<PrintPreviewPage> CreatePreviewPages(
        IReadOnlyList<RenderedIdCard> cards,
        string printType,
        int idsPerPage,
        PaperSizeOption paperSize,
        string paperOrientation,
        string idPlacement,
        double spacingCm)
    {
        if (cards.Count == 0)
        {
            return [];
        }

        var frontImage = cards.Select(card => card.FrontImage).FirstOrDefault(image => image is not null);
        var backImage = cards.Select(card => card.BackImage).FirstOrDefault(image => image is not null);
        var descriptors = CreatePreviewPageDescriptors(
            cards.Count,
            printType,
            idsPerPage,
            paperSize,
            paperOrientation,
            idPlacement,
            spacingCm,
            GetIdSize(frontImage).IsPortrait,
            GetIdSize(backImage).IsPortrait);

        return descriptors
            .Select(descriptor => RenderPreviewPage(
                cards.Skip(descriptor.StudentStartIndex).Take(descriptor.StudentCount).ToArray(),
                descriptor,
                paperSize,
                paperOrientation,
                idPlacement,
                spacingCm))
            .ToList();
    }

    public static List<PrintPreviewPage> CreatePreviewPageDescriptors(
        int studentCount,
        string printType,
        int idsPerPage,
        PaperSizeOption paperSize,
        string paperOrientation,
        string idPlacement,
        double spacingCm,
        bool frontIsPortrait,
        bool backIsPortrait)
    {
        var descriptors = new List<PrintPreviewPage>();
        if (studentCount <= 0)
        {
            return descriptors;
        }

        var safeIdsPerPage = Math.Clamp(idsPerPage, 1, 10);
        var includeFront = printType is "Print Front Only" or "Print Front and Back";
        var includeBack = printType is "Print Back Only" or "Print Front and Back";
        if (!includeFront && !includeBack)
        {
            return descriptors;
        }

        if (includeFront)
        {
            ValidateCapacity(paperSize, paperOrientation, idPlacement, spacingCm, safeIdsPerPage, frontIsPortrait);
        }

        if (includeBack)
        {
            ValidateCapacity(paperSize, paperOrientation, idPlacement, spacingCm, safeIdsPerPage, backIsPortrait);
        }

        for (var startIndex = 0; startIndex < studentCount; startIndex += safeIdsPerPage)
        {
            var count = Math.Min(safeIdsPerPage, studentCount - startIndex);
            if (includeFront)
            {
                descriptors.Add(CreateDescriptor(descriptors.Count + 1, "Front", startIndex, count, paperSize, paperOrientation, idPlacement, spacingCm, frontIsPortrait));
            }

            if (includeBack)
            {
                descriptors.Add(CreateDescriptor(descriptors.Count + 1, "Back", startIndex, count, paperSize, paperOrientation, idPlacement, spacingCm, backIsPortrait));
            }
        }

        return descriptors;
    }

    public static PrintPreviewPage RenderPreviewPage(
        IReadOnlyList<RenderedIdCard> cards,
        PrintPreviewPage descriptor,
        PaperSizeOption paperSize,
        string paperOrientation,
        string idPlacement,
        double spacingCm)
    {
        var layout = descriptor.PhysicalLayout ?? CreatePhysicalPageLayout(
            paperSize,
            paperOrientation,
            idPlacement,
            spacingCm,
            cards.Count,
            GetIdSize(SelectImage(cards, descriptor.SideLabel)).IsPortrait,
            descriptor.SideLabel);
        var visual = CreatePageVisual(cards, descriptor.SideLabel, layout, includePreviewLabel: true);
        var width = PhysicalUnitConverter.MillimetersToPixels(layout.PageWidthMillimeters, PrintRenderOptions.PreviewDpi);
        var height = PhysicalUnitConverter.MillimetersToPixels(layout.PageHeightMillimeters, PrintRenderOptions.PreviewDpi);
        var bitmap = new RenderTargetBitmap(width, height, PrintRenderOptions.PreviewDpi, PrintRenderOptions.PreviewDpi, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return CopyDescriptorWithImage(descriptor, layout, bitmap);
    }

    public static DocumentPage RenderPrintPage(
        IReadOnlyList<RenderedIdCard> cards,
        PrintPreviewPage descriptor)
    {
        var layout = descriptor.PhysicalLayout
            ?? throw new InvalidOperationException("The print page is missing its physical layout.");
        var visual = CreatePageVisual(cards, descriptor.SideLabel, layout, includePreviewLabel: false);
        var pageSize = new Size(layout.PageWidthDip, layout.PageHeightDip);
        var pageBounds = new Rect(pageSize);
        return new DocumentPage(visual, pageSize, pageBounds, pageBounds);
    }

    public static PhysicalPageLayout CreatePhysicalPageLayout(
        PaperSizeOption paperSize,
        string paperOrientation,
        string idPlacement,
        double spacingCm,
        int cardCount,
        bool templateIsPortrait,
        string sideLabel = "")
    {
        if (cardCount < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(cardCount));
        }

        var effectivePaperSize = GetEffectivePaperSize(paperSize, paperOrientation);
        var pageWidthMm = effectivePaperSize.WidthCm * 10.0;
        var pageHeightMm = effectivePaperSize.HeightCm * 10.0;
        var spacingMm = spacingCm * 10.0;
        var cardWidthMm = templateIsPortrait ? CardShortEdgeMillimeters : CardLongEdgeMillimeters;
        var cardHeightMm = templateIsPortrait ? CardLongEdgeMillimeters : CardShortEdgeMillimeters;
        var rotateForPrinting = string.Equals(idPlacement, RotateForPrinting, StringComparison.OrdinalIgnoreCase);
        if (rotateForPrinting)
        {
            (cardWidthMm, cardHeightMm) = (cardHeightMm, cardWidthMm);
        }

        var capacity = CalculateCapacity(pageWidthMm, pageHeightMm, cardWidthMm, cardHeightMm, spacingMm);
        if (cardCount > capacity)
        {
            throw new InvalidOperationException(LayoutDoesNotFitMessage);
        }

        var columns = CalculateColumns(pageWidthMm, pageHeightMm, Math.Max(cardCount, 1), cardWidthMm, cardHeightMm, spacingMm);
        var rows = cardCount == 0 ? 0 : (int)Math.Ceiling(cardCount / (double)columns);
        var placements = new List<PhysicalCardPlacement>(cardCount);
        for (var index = 0; index < cardCount; index++)
        {
            var row = index / columns;
            var column = index % columns;
            var bounds = new PhysicalRectangle(
                MarginMillimeters + column * (cardWidthMm + spacingMm),
                MarginMillimeters + row * (cardHeightMm + spacingMm),
                cardWidthMm,
                cardHeightMm);
            if (bounds.RightMillimeters > pageWidthMm + LayoutToleranceMillimeters ||
                bounds.BottomMillimeters > pageHeightMm + LayoutToleranceMillimeters)
            {
                throw new InvalidOperationException(LayoutDoesNotFitMessage);
            }

            placements.Add(new PhysicalCardPlacement(index, index, bounds));
        }

        return new PhysicalPageLayout
        {
            PaperName = paperSize.Name,
            PaperOrientation = paperOrientation,
            SideLabel = sideLabel,
            PageWidthMillimeters = pageWidthMm,
            PageHeightMillimeters = pageHeightMm,
            CardWidthMillimeters = cardWidthMm,
            CardHeightMillimeters = cardHeightMm,
            MarginMillimeters = MarginMillimeters,
            HorizontalGapMillimeters = spacingMm,
            VerticalGapMillimeters = spacingMm,
            Columns = columns,
            Rows = rows,
            Capacity = capacity,
            RotateCardsForPrinting = rotateForPrinting,
            Cards = placements
        };
    }

    public static PaperSizeOption GetEffectivePaperSize(PaperSizeOption paperSize, string paperOrientation)
    {
        return string.Equals(paperOrientation, PaperLandscape, StringComparison.OrdinalIgnoreCase)
            ? new PaperSizeOption(paperSize.Name, paperSize.HeightCm, paperSize.WidthCm)
            : paperSize;
    }

    private const string LayoutDoesNotFitMessage =
        "The selected layout does not fit on the selected paper size at the exact 85 mm × 55 mm card size. Try reducing IDs per page, reducing spacing, changing paper orientation, or changing Rotate 90° for Printing.";

    private static PrintPreviewPage CreateDescriptor(
        int pageNumber,
        string sideLabel,
        int studentStartIndex,
        int studentCount,
        PaperSizeOption paperSize,
        string paperOrientation,
        string idPlacement,
        double spacingCm,
        bool isPortrait)
    {
        var layout = CreatePhysicalPageLayout(paperSize, paperOrientation, idPlacement, spacingCm, studentCount, isPortrait, sideLabel);
        var orientation = isPortrait ? "Portrait" : "Landscape";
        if (layout.RotateCardsForPrinting)
        {
            orientation += " rotated";
        }

        return new PrintPreviewPage
        {
            PageNumber = pageNumber,
            SideLabel = sideLabel,
            PaperName = paperSize.Name,
            PageWidthDip = layout.PageWidthDip,
            PageHeightDip = layout.PageHeightDip,
            StudentStartIndex = studentStartIndex,
            StudentCount = studentCount,
            PhysicalLayout = layout,
            DebugInfo =
                $"{paperSize.Name} {paperOrientation}: {layout.PageWidthMillimeters / 10.0:0.##} x {layout.PageHeightMillimeters / 10.0:0.##} cm | " +
                $"ID {orientation}: {layout.CardWidthMillimeters / 10.0:0.##} x {layout.CardHeightMillimeters / 10.0:0.##} cm | " +
                $"ID gap {spacingCm:0.##} cm | Placement: {idPlacement}"
        };
    }

    private static PrintPreviewPage CopyDescriptorWithImage(PrintPreviewPage descriptor, PhysicalPageLayout layout, BitmapSource image)
    {
        return new PrintPreviewPage
        {
            PageNumber = descriptor.PageNumber,
            SideLabel = descriptor.SideLabel,
            PaperName = descriptor.PaperName,
            PageWidthDip = layout.PageWidthDip,
            PageHeightDip = layout.PageHeightDip,
            DebugInfo = descriptor.DebugInfo,
            StudentStartIndex = descriptor.StudentStartIndex,
            StudentCount = descriptor.StudentCount,
            PhysicalLayout = layout,
            Image = image
        };
    }

    private static DrawingVisual CreatePageVisual(IReadOnlyList<RenderedIdCard> cards, string sideLabel, PhysicalPageLayout layout, bool includePreviewLabel)
    {
        var visual = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
        using var context = visual.RenderOpen();
        context.DrawRectangle(Brushes.White, null, new Rect(0, 0, layout.PageWidthDip, layout.PageHeightDip));
        if (includePreviewLabel)
        {
            DrawPageLabel(context, layout);
        }

        foreach (var placement in layout.Cards)
        {
            var rect = placement.Bounds.ToDipRect();
            var card = placement.StudentOffset < cards.Count ? cards[placement.StudentOffset] : null;
            var image = card is null
                ? null
                : PrepareImageForPlacement(
                    string.Equals(sideLabel, "Back", StringComparison.OrdinalIgnoreCase) ? card.BackImage : card.FrontImage,
                    layout.RotateCardsForPrinting);
            context.DrawRectangle(Brushes.White, new Pen(Brushes.LightGray, 0.75), rect);
            if (image is not null)
            {
                context.DrawImage(image, rect);
            }
            else
            {
                DrawCenteredText(context, "Missing ID Image", rect);
            }
        }

        return visual;
    }

    private static BitmapSource? SelectImage(IReadOnlyList<RenderedIdCard> cards, string sideLabel)
    {
        return string.Equals(sideLabel, "Back", StringComparison.OrdinalIgnoreCase)
            ? cards.Select(card => card.BackImage).FirstOrDefault(image => image is not null)
            : cards.Select(card => card.FrontImage).FirstOrDefault(image => image is not null);
    }

    private static void ValidateCapacity(PaperSizeOption paperSize, string paperOrientation, string idPlacement, double spacingCm, int idsPerPage, bool isPortrait)
    {
        _ = CreatePhysicalPageLayout(paperSize, paperOrientation, idPlacement, spacingCm, idsPerPage, isPortrait);
    }

    private static int CalculateCapacity(double pageWidthMm, double pageHeightMm, double cardWidthMm, double cardHeightMm, double spacingMm)
    {
        var columns = Math.Max(1, (int)Math.Floor((pageWidthMm - MarginMillimeters * 2 + spacingMm) / (cardWidthMm + spacingMm)));
        var rows = Math.Max(1, (int)Math.Floor((pageHeightMm - MarginMillimeters * 2 + spacingMm) / (cardHeightMm + spacingMm)));
        return Math.Max(1, columns * rows);
    }

    private static int CalculateColumns(double pageWidthMm, double pageHeightMm, int count, double cardWidthMm, double cardHeightMm, double spacingMm)
    {
        var maxColumns = Math.Max(1, (int)Math.Floor((pageWidthMm - MarginMillimeters * 2 + spacingMm) / (cardWidthMm + spacingMm)));
        for (var columns = Math.Min(maxColumns, count); columns >= 1; columns--)
        {
            var rows = (int)Math.Ceiling(count / (double)columns);
            var totalHeight = MarginMillimeters * 2 + rows * cardHeightMm + Math.Max(0, rows - 1) * spacingMm;
            if (totalHeight <= pageHeightMm + LayoutToleranceMillimeters)
            {
                return columns;
            }
        }

        return 1;
    }

    private static BitmapSource? PrepareImageForPlacement(BitmapSource? image, bool rotateForPrinting)
    {
        if (image is null || !rotateForPrinting)
        {
            return image;
        }

        var rotated = new TransformedBitmap(image, new RotateTransform(90));
        rotated.Freeze();
        return rotated;
    }

    private static (double WidthCm, double HeightCm, string Orientation, bool IsPortrait) GetIdSize(BitmapSource? image)
    {
        return image is not null && image.PixelHeight > image.PixelWidth
            ? (PortraitIdWidthCm, PortraitIdHeightCm, "Portrait", true)
            : (LandscapeIdWidthCm, LandscapeIdHeightCm, "Landscape", false);
    }

    private static void DrawPageLabel(DrawingContext context, PhysicalPageLayout layout)
    {
        var text = new FormattedText(
            $"{layout.PaperName} {layout.PaperOrientation} ID Print Preview - {layout.SideLabel}",
            CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight,
            new Typeface("Arial"),
            12,
            Brushes.Gray,
            1.25);
        context.DrawText(text, new Point(PhysicalUnitConverter.MillimetersToDips(10), layout.PageHeightDip - PhysicalUnitConverter.MillimetersToDips(6.5)));
    }

    private static void DrawCenteredText(DrawingContext context, string text, Rect rect)
    {
        var formatted = new FormattedText(
            text,
            CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight,
            new Typeface("Arial"),
            14,
            Brushes.Gray,
            1.25)
        {
            TextAlignment = TextAlignment.Center,
            MaxTextWidth = rect.Width
        };
        context.DrawText(formatted, new Point(rect.X, rect.Y + (rect.Height - formatted.Height) / 2));
    }
}
