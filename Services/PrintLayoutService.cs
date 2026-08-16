using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SchoolIdManagementSystem.Models;

namespace SchoolIdManagementSystem.Services;

public static class PrintLayoutService
{
    public const double PortraitIdWidthCm = 5.5;
    public const double PortraitIdHeightCm = 8.5;
    public const double LandscapeIdWidthCm = 8.5;
    public const double LandscapeIdHeightCm = 5.5;
    private const double Dpi = 96.0;
    private const double MarginCm = 0.45;
    public const double IdSpacingCm = 0.25;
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
        return cm / 2.54 * Dpi;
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
        var pages = new List<PrintPreviewPage>();

        if (cards.Count == 0)
        {
            return pages;
        }

        if (printType == "Print Front and Back")
        {
            var frontPages = new List<PrintPreviewPage>();
            var backPages = new List<PrintPreviewPage>();
            AddPages(frontPages, cards, idsPerPage, paperSize, paperOrientation, idPlacement, spacingCm, "Front", card => card.FrontImage);
            AddPages(backPages, cards, idsPerPage, paperSize, paperOrientation, idPlacement, spacingCm, "Back", card => card.BackImage);

            for (var index = 0; index < Math.Max(frontPages.Count, backPages.Count); index++)
            {
                if (index < frontPages.Count)
                {
                    pages.Add(frontPages[index]);
                }

                if (index < backPages.Count)
                {
                    pages.Add(backPages[index]);
                }
            }

            RenumberPages(pages);
            return pages;
        }

        if (printType == "Print Front Only")
        {
            AddPages(pages, cards, idsPerPage, paperSize, paperOrientation, idPlacement, spacingCm, "Front", card => card.FrontImage);
        }

        if (printType == "Print Back Only")
        {
            AddPages(pages, cards, idsPerPage, paperSize, paperOrientation, idPlacement, spacingCm, "Back", card => card.BackImage);
        }

        RenumberPages(pages);
        return pages;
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
        var effectivePaperSize = GetEffectivePaperSize(paperSize, paperOrientation);
        return RenderPage(
            cards,
            descriptor.SideLabel,
            string.Equals(descriptor.SideLabel, "Back", StringComparison.OrdinalIgnoreCase)
                ? card => card.BackImage
                : card => card.FrontImage,
            paperSize,
            effectivePaperSize,
            paperOrientation,
            idPlacement,
            spacingCm,
            descriptor.PageNumber,
            descriptor.StudentStartIndex);
    }

    private static void AddPages(
        List<PrintPreviewPage> pages,
        IReadOnlyList<RenderedIdCard> cards,
        int idsPerPage,
        PaperSizeOption paperSize,
        string paperOrientation,
        string idPlacement,
        double spacingCm,
        string sideLabel,
        Func<RenderedIdCard, BitmapSource?> imageSelector)
    {
        var effectivePaperSize = GetEffectivePaperSize(paperSize, paperOrientation);
        var rotateForPrinting = string.Equals(idPlacement, RotateForPrinting, StringComparison.OrdinalIgnoreCase);
        var firstImage = cards.Select(imageSelector).FirstOrDefault(image => image is not null);
        var (idWidthCm, idHeightCm, _) = GetIdSize(firstImage);
        if (rotateForPrinting)
        {
            (idWidthCm, idHeightCm) = (idHeightCm, idWidthCm);
        }

        var capacity = CalculateCapacity(effectivePaperSize, idWidthCm, idHeightCm, spacingCm);
        var safeIdsPerPage = Math.Clamp(idsPerPage, 1, 10);
        if (safeIdsPerPage > capacity)
        {
            throw new InvalidOperationException("The selected layout does not fit on the selected paper size. Try reducing IDs per page, reducing spacing, changing paper orientation, or enabling Rotate 90° for Printing.");
        }

        for (var index = 0; index < cards.Count; index += safeIdsPerPage)
        {
            var chunk = cards.Skip(index).Take(safeIdsPerPage).ToList();
            pages.Add(RenderPage(chunk, sideLabel, imageSelector, paperSize, effectivePaperSize, paperOrientation, idPlacement, spacingCm, pages.Count + 1, index));
        }
    }

    private static PrintPreviewPage RenderPage(
        IReadOnlyList<RenderedIdCard> cards,
        string sideLabel,
        Func<RenderedIdCard, BitmapSource?> imageSelector,
        PaperSizeOption selectedPaperSize,
        PaperSizeOption effectivePaperSize,
        string paperOrientation,
        string idPlacement,
        double spacingCm,
        int pageNumber,
        int studentStartIndex)
    {
        var pageWidthDip = CmToDip(effectivePaperSize.WidthCm);
        var pageHeightDip = CmToDip(effectivePaperSize.HeightCm);
        var width = (int)Math.Round(pageWidthDip);
        var height = (int)Math.Round(pageHeightDip);
        var margin = CmToDip(MarginCm);
        var idSpacing = CmToDip(spacingCm);

        var firstImage = cards.Select(imageSelector).FirstOrDefault(image => image is not null);
        var (idWidthCm, idHeightCm, orientation) = GetIdSize(firstImage);
        var rotateForPrinting = string.Equals(idPlacement, RotateForPrinting, StringComparison.OrdinalIgnoreCase);
        if (rotateForPrinting)
        {
            (idWidthCm, idHeightCm) = (idHeightCm, idWidthCm);
            orientation += " rotated";
        }

        var idWidth = CmToDip(idWidthCm);
        var idHeight = CmToDip(idHeightCm);
        var columns = CalculateColumns(effectivePaperSize, cards.Count, idWidthCm, idHeightCm, spacingCm);
        var rows = Math.Max(1, (int)Math.Ceiling(cards.Count / (double)columns));
        var spacingX = idSpacing;
        var spacingY = idSpacing;

        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            context.DrawRectangle(Brushes.White, null, new Rect(0, 0, pageWidthDip, pageHeightDip));
            DrawPageLabel(context, effectivePaperSize, paperOrientation, sideLabel, pageHeightDip);

            for (var i = 0; i < cards.Count; i++)
            {
                var row = i / columns;
                var column = i % columns;
                var x = margin + column * (idWidth + spacingX);
                var y = margin + row * (idHeight + spacingY);
                var rect = new Rect(x, y, idWidth, idHeight);
                var image = PrepareImageForPlacement(imageSelector(cards[i]), rotateForPrinting);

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
        }

        var bitmap = new RenderTargetBitmap(width, height, Dpi, Dpi, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();

        return new PrintPreviewPage
        {
            PageNumber = pageNumber,
            SideLabel = sideLabel,
            PaperName = selectedPaperSize.Name,
            PageWidthDip = pageWidthDip,
            PageHeightDip = pageHeightDip,
            Image = bitmap,
            DebugInfo = $"{selectedPaperSize.Name} {paperOrientation}: {effectivePaperSize.WidthCm:0.##} x {effectivePaperSize.HeightCm:0.##} cm | ID {orientation}: {idWidthCm:0.##} x {idHeightCm:0.##} cm | ID gap {spacingCm:0.##} cm | Placement: {idPlacement}",
            StudentStartIndex = studentStartIndex,
            StudentCount = cards.Count
        };
    }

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
        var effectivePaperSize = GetEffectivePaperSize(paperSize, paperOrientation);
        var rotateForPrinting = string.Equals(idPlacement, RotateForPrinting, StringComparison.OrdinalIgnoreCase);
        var idWidthCm = isPortrait ? PortraitIdWidthCm : LandscapeIdWidthCm;
        var idHeightCm = isPortrait ? PortraitIdHeightCm : LandscapeIdHeightCm;
        var orientation = isPortrait ? "Portrait" : "Landscape";
        if (rotateForPrinting)
        {
            (idWidthCm, idHeightCm) = (idHeightCm, idWidthCm);
            orientation += " rotated";
        }

        return new PrintPreviewPage
        {
            PageNumber = pageNumber,
            SideLabel = sideLabel,
            PaperName = paperSize.Name,
            PageWidthDip = CmToDip(effectivePaperSize.WidthCm),
            PageHeightDip = CmToDip(effectivePaperSize.HeightCm),
            StudentStartIndex = studentStartIndex,
            StudentCount = studentCount,
            DebugInfo = $"{paperSize.Name} {paperOrientation}: {effectivePaperSize.WidthCm:0.##} x {effectivePaperSize.HeightCm:0.##} cm | ID {orientation}: {idWidthCm:0.##} x {idHeightCm:0.##} cm | ID gap {spacingCm:0.##} cm | Placement: {idPlacement}"
        };
    }

    private static void ValidateCapacity(
        PaperSizeOption paperSize,
        string paperOrientation,
        string idPlacement,
        double spacingCm,
        int idsPerPage,
        bool isPortrait)
    {
        var effectivePaperSize = GetEffectivePaperSize(paperSize, paperOrientation);
        var idWidthCm = isPortrait ? PortraitIdWidthCm : LandscapeIdWidthCm;
        var idHeightCm = isPortrait ? PortraitIdHeightCm : LandscapeIdHeightCm;
        if (string.Equals(idPlacement, RotateForPrinting, StringComparison.OrdinalIgnoreCase))
        {
            (idWidthCm, idHeightCm) = (idHeightCm, idWidthCm);
        }

        if (idsPerPage > CalculateCapacity(effectivePaperSize, idWidthCm, idHeightCm, spacingCm))
        {
            throw new InvalidOperationException("The selected layout does not fit on the selected paper size. Try reducing IDs per page, reducing spacing, changing paper orientation, or enabling Rotate 90° for Printing.");
        }
    }

    private static int CalculateCapacity(PaperSizeOption paperSize, double idWidthCm, double idHeightCm, double spacingCm)
    {
        var columns = Math.Max(1, (int)Math.Floor((paperSize.WidthCm - (MarginCm * 2) + spacingCm) / (idWidthCm + spacingCm)));
        var rows = Math.Max(1, (int)Math.Floor((paperSize.HeightCm - (MarginCm * 2) + spacingCm) / (idHeightCm + spacingCm)));
        return Math.Max(1, columns * rows);
    }

    private static int CalculateColumns(PaperSizeOption paperSize, int count, double idWidthCm, double idHeightCm, double spacingCm)
    {
        var maxColumns = Math.Max(1, (int)Math.Floor((paperSize.WidthCm - (MarginCm * 2) + spacingCm) / (idWidthCm + spacingCm)));
        for (var columns = Math.Min(maxColumns, count); columns >= 1; columns--)
        {
            var rows = (int)Math.Ceiling(count / (double)columns);
            var totalHeight = (MarginCm * 2) + (rows * idHeightCm) + (Math.Max(0, rows - 1) * spacingCm);
            if (totalHeight <= paperSize.HeightCm)
            {
                return columns;
            }
        }

        return 1;
    }

    public static PaperSizeOption GetEffectivePaperSize(PaperSizeOption paperSize, string paperOrientation)
    {
        return string.Equals(paperOrientation, PaperLandscape, StringComparison.OrdinalIgnoreCase)
            ? new PaperSizeOption(paperSize.Name, paperSize.HeightCm, paperSize.WidthCm)
            : paperSize;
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

    private static (double WidthCm, double HeightCm, string Orientation) GetIdSize(BitmapSource? image)
    {
        if (image is not null && image.PixelHeight > image.PixelWidth)
        {
            return (PortraitIdWidthCm, PortraitIdHeightCm, "Portrait");
        }

        return (LandscapeIdWidthCm, LandscapeIdHeightCm, "Landscape");
    }

    private static void DrawPageLabel(DrawingContext context, PaperSizeOption paperSize, string paperOrientation, string sideLabel, double pageHeightDip)
    {
        var text = new FormattedText(
            $"{paperSize.Name} {paperOrientation} ID Print Preview - {sideLabel}",
            CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight,
            new Typeface("Arial"),
            12,
            Brushes.Gray,
            1.25);

        context.DrawText(text, new Point(CmToDip(1), pageHeightDip - CmToDip(0.65)));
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

    private static void RenumberPages(IReadOnlyList<PrintPreviewPage> pages)
    {
        for (var index = 0; index < pages.Count; index++)
        {
            pages[index].PageNumber = index + 1;
        }
    }
}
