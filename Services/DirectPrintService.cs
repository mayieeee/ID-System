using System.Printing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using SchoolIdManagementSystem.Models;

namespace SchoolIdManagementSystem.Services;

public static class DirectPrintService
{
    internal const double PrinterGeometryToleranceMillimeters = 0.5;

    public static List<string> GetInstalledPrinters()
    {
        try
        {
            using var server = new LocalPrintServer();
            return server.GetPrintQueues()
                .Select(queue => queue.FullName)
                .OrderBy(name => name)
                .ToList();
        }
        catch
        {
            return [];
        }
    }

    public static PrintSubmissionResult PrintPagesOnDemand(
        IReadOnlyList<PrintPreviewPage> pages,
        Func<int, DocumentPage> pageFactory,
        string? printerName,
        string description)
    {
        if (pages.Count == 0)
        {
            return PrintSubmissionResult.NotSubmitted("The print job has no pages.");
        }

        var firstLayout = pages[0].PhysicalLayout
            ?? throw new InvalidOperationException("The print job is missing its physical page layout.");
        var dialog = new PrintDialog();
        if (!string.IsNullOrWhiteSpace(printerName))
        {
            using var server = new LocalPrintServer();
            dialog.PrintQueue = server.GetPrintQueue(printerName);
        }

        dialog.PrintTicket ??= new PrintTicket();
        ApplyExactPageTicket(dialog.PrintTicket, firstLayout);

        var dialogResult = dialog.ShowDialog();
        if (dialogResult == true)
        {
            ApplyExactPageTicket(dialog.PrintTicket, firstLayout);
        }

        return ExecutePrintRequest(
            pages,
            pageFactory,
            dialogResult,
            dialogResult == true ? TryReadCapabilities(dialog.PrintQueue, dialog.PrintTicket) : null,
            paginator => dialog.PrintDocument(paginator, description));
    }

    internal static PrintSubmissionResult ExecutePrintRequest(
        IReadOnlyList<PrintPreviewPage> pages,
        Func<int, DocumentPage> pageFactory,
        bool? dialogResult,
        PrinterCapabilitySnapshot? capabilities,
        Action<DocumentPaginator> submit)
    {
        if (dialogResult != true)
        {
            return PrintSubmissionResult.CancelledByOperator();
        }

        if (pages.Count == 0)
        {
            return PrintSubmissionResult.NotSubmitted("The print job has no pages.");
        }

        var firstLayout = pages[0].PhysicalLayout
            ?? throw new InvalidOperationException("The print job is missing its physical page layout.");
        var warning = string.Empty;
        foreach (var layout in pages
                     .Select(page => page.PhysicalLayout
                         ?? throw new InvalidOperationException("The print job is missing a physical page layout."))
                     .Distinct())
        {
            var compatibility = EvaluatePrinterCompatibility(layout, capabilities);
            if (!compatibility.IsCompatible)
            {
                throw new InvalidOperationException(compatibility.Message);
            }

            if (!compatibility.CapabilitiesKnown)
            {
                warning = compatibility.Message;
            }
        }

        var paginator = new OnDemandPrintPaginator(
            pages.Count,
            firstLayout.PageWidthDip,
            firstLayout.PageHeightDip,
            pageFactory);
        submit(paginator);
        return PrintSubmissionResult.SubmittedWithWarning(warning);
    }

    public static string? GetDefaultPrinter()
    {
        try
        {
            using var server = new LocalPrintServer();
            return server.DefaultPrintQueue?.FullName;
        }
        catch
        {
            return null;
        }
    }

    internal static PrinterCompatibilityResult EvaluatePrinterCompatibility(
        PhysicalPageLayout layout,
        PrinterCapabilitySnapshot? capabilities)
    {
        if (capabilities is null)
        {
            return PrinterCompatibilityResult.Unknown(
                "Printer capabilities could not be read. The application will keep exact 85 mm × 55 mm card geometry, but the printer driver may still apply scaling.");
        }

        if (capabilities.MediaSizes.Count > 0 &&
            !capabilities.MediaSizes.Any(media => PageSizeMatches(layout, media)))
        {
            return PrinterCompatibilityResult.Incompatible(
                $"The selected printer does not report support for {layout.PaperName} at " +
                $"{layout.PageWidthMillimeters:0.##} mm × {layout.PageHeightMillimeters:0.##} mm. " +
                "Choose a supported paper size or orientation. Cards were not scaled or sent.");
        }

        var imageable = capabilities.ImageableArea;
        if (imageable is null)
        {
            return PrinterCompatibilityResult.Unknown(
                "The printer did not report its non-printable margins. Exact card geometry is preserved, but verify the calibration sheet because the driver may clip or scale output.");
        }

        var originX = PhysicalUnitConverter.DipsToMillimeters(imageable.OriginXDip);
        var originY = PhysicalUnitConverter.DipsToMillimeters(imageable.OriginYDip);
        var right = originX + PhysicalUnitConverter.DipsToMillimeters(imageable.ExtentWidthDip);
        var bottom = originY + PhysicalUnitConverter.DipsToMillimeters(imageable.ExtentHeightDip);
        var tolerance = PrinterGeometryToleranceMillimeters;
        var outside = layout.Cards.FirstOrDefault(card =>
            card.Bounds.XMillimeters < originX - tolerance ||
            card.Bounds.YMillimeters < originY - tolerance ||
            card.Bounds.RightMillimeters > right + tolerance ||
            card.Bounds.BottomMillimeters > bottom + tolerance);
        if (outside is not null)
        {
            return PrinterCompatibilityResult.Incompatible(
                "The selected printer's imageable area cannot contain this layout at the exact 85 mm × 55 mm card size. " +
                "Choose another paper orientation, reduce IDs per page or spacing, or use a printer with smaller hard margins. Cards were not scaled or sent.");
        }

        return PrinterCompatibilityResult.Compatible();
    }

    private static void ApplyExactPageTicket(PrintTicket ticket, PhysicalPageLayout layout)
    {
        var landscape = string.Equals(
            layout.PaperOrientation,
            PrintLayoutService.PaperLandscape,
            StringComparison.OrdinalIgnoreCase);
        var mediaWidthDip = landscape ? layout.PageHeightDip : layout.PageWidthDip;
        var mediaHeightDip = landscape ? layout.PageWidthDip : layout.PageHeightDip;
        ticket.PageMediaSize = new PageMediaSize(mediaWidthDip, mediaHeightDip);
        ticket.PageOrientation = landscape
            ? PageOrientation.Landscape
            : PageOrientation.Portrait;
        ticket.PageScalingFactor = 100;
        ticket.OutputQuality = OutputQuality.High;
    }

    private static PrinterCapabilitySnapshot? TryReadCapabilities(PrintQueue? queue, PrintTicket? ticket)
    {
        if (queue is null)
        {
            return null;
        }

        try
        {
            var capabilities = queue.GetPrintCapabilities(ticket);
            var media = capabilities.PageMediaSizeCapability
                .Where(size => size.Width.HasValue && size.Height.HasValue)
                .Select(size => new PrinterMediaSize(size.Width!.Value, size.Height!.Value))
                .ToArray();
            var area = capabilities.PageImageableArea is null
                ? null
                : new PrinterImageableArea(
                    capabilities.PageImageableArea.OriginWidth,
                    capabilities.PageImageableArea.OriginHeight,
                    capabilities.PageImageableArea.ExtentWidth,
                    capabilities.PageImageableArea.ExtentHeight);
            return new PrinterCapabilitySnapshot(media, area);
        }
        catch
        {
            return null;
        }
    }

    private static bool PageSizeMatches(PhysicalPageLayout layout, PrinterMediaSize media)
    {
        var mediaWidth = PhysicalUnitConverter.DipsToMillimeters(media.WidthDip);
        var mediaHeight = PhysicalUnitConverter.DipsToMillimeters(media.HeightDip);
        var tolerance = PrinterGeometryToleranceMillimeters;
        var direct = Math.Abs(mediaWidth - layout.PageWidthMillimeters) <= tolerance &&
                     Math.Abs(mediaHeight - layout.PageHeightMillimeters) <= tolerance;
        var landscapeMedia = string.Equals(
                                 layout.PaperOrientation,
                                 PrintLayoutService.PaperLandscape,
                                 StringComparison.OrdinalIgnoreCase) &&
                             Math.Abs(mediaWidth - layout.PageHeightMillimeters) <= tolerance &&
                             Math.Abs(mediaHeight - layout.PageWidthMillimeters) <= tolerance;
        return direct || landscapeMedia;
    }
}

internal sealed class OnDemandPrintPaginator : DocumentPaginator
{
    private readonly int _pageCount;
    private readonly Func<int, DocumentPage> _pageFactory;
    private Size _pageSize;
    private int _activePageRenders;
    private int _peakConcurrentPageRenders;

    public OnDemandPrintPaginator(
        int pageCount,
        double pageWidthDip,
        double pageHeightDip,
        Func<int, DocumentPage> pageFactory)
    {
        _pageCount = pageCount;
        _pageFactory = pageFactory;
        _pageSize = new Size(pageWidthDip, pageHeightDip);
    }

    public override bool IsPageCountValid => true;
    public override int PageCount => _pageCount;
    public override IDocumentPaginatorSource? Source => null;
    public int RetainedPageCount => 0;
    public int PeakConcurrentPageRenders => Volatile.Read(ref _peakConcurrentPageRenders);

    public override Size PageSize
    {
        get => _pageSize;
        set => _pageSize = value;
    }

    public override DocumentPage GetPage(int pageNumber)
    {
        if (pageNumber < 0 || pageNumber >= _pageCount)
        {
            return DocumentPage.Missing;
        }

        var active = Interlocked.Increment(ref _activePageRenders);
        UpdatePeak(active);
        try
        {
            return _pageFactory(pageNumber);
        }
        finally
        {
            Interlocked.Decrement(ref _activePageRenders);
        }
    }

    private void UpdatePeak(int active)
    {
        while (true)
        {
            var peak = Volatile.Read(ref _peakConcurrentPageRenders);
            if (active <= peak || Interlocked.CompareExchange(ref _peakConcurrentPageRenders, active, peak) == peak)
            {
                return;
            }
        }
    }
}
