using System.Printing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Markup;
using System.Windows.Media;
using SchoolIdManagementSystem.Models;

namespace SchoolIdManagementSystem.Services;

public static class DirectPrintService
{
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

    public static bool PrintPages(
        IReadOnlyList<PrintPreviewPage> pages,
        string? printerName,
        PaperSizeOption paperSize,
        string paperOrientation,
        string description)
    {
        if (pages.Count == 0)
        {
            return false;
        }

        var dialog = new PrintDialog();
        if (!string.IsNullOrWhiteSpace(printerName))
        {
            using var server = new LocalPrintServer();
            dialog.PrintQueue = server.GetPrintQueue(printerName);
        }

        dialog.PrintTicket ??= new PrintTicket();
        var firstPage = pages.FirstOrDefault();
        if (firstPage is not null)
        {
            dialog.PrintTicket.PageMediaSize = new PageMediaSize(firstPage.PageWidthDip, firstPage.PageHeightDip);
        }
        dialog.PrintTicket.PageOrientation = string.Equals(paperOrientation, PrintLayoutService.PaperLandscape, StringComparison.OrdinalIgnoreCase)
            ? PageOrientation.Landscape
            : PageOrientation.Portrait;

        if (dialog.ShowDialog() != true)
        {
            return false;
        }

        var document = CreateFixedDocument(pages);
        dialog.PrintDocument(document.DocumentPaginator, description);
        return true;
    }

    public static bool PrintPagesOnDemand(
        int pageCount,
        Func<int, PrintPreviewPage> pageFactory,
        string? printerName,
        string paperOrientation,
        double pageWidthDip,
        double pageHeightDip,
        string description)
    {
        if (pageCount <= 0)
        {
            return false;
        }

        var dialog = new PrintDialog();
        if (!string.IsNullOrWhiteSpace(printerName))
        {
            using var server = new LocalPrintServer();
            dialog.PrintQueue = server.GetPrintQueue(printerName);
        }

        dialog.PrintTicket ??= new PrintTicket();
        dialog.PrintTicket.PageMediaSize = new PageMediaSize(pageWidthDip, pageHeightDip);
        dialog.PrintTicket.PageOrientation = string.Equals(paperOrientation, PrintLayoutService.PaperLandscape, StringComparison.OrdinalIgnoreCase)
            ? PageOrientation.Landscape
            : PageOrientation.Portrait;

        if (dialog.ShowDialog() != true)
        {
            return false;
        }

        var paginator = new OnDemandPagePaginator(pageCount, pageWidthDip, pageHeightDip, pageFactory);
        dialog.PrintDocument(paginator, description);
        return true;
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

    private static FixedDocument CreateFixedDocument(IReadOnlyList<PrintPreviewPage> pages)
    {
        var document = new FixedDocument();
        var firstPage = pages.First();
        document.DocumentPaginator.PageSize = new Size(firstPage.PageWidthDip, firstPage.PageHeightDip);

        foreach (var page in pages)
        {
            var fixedPage = new FixedPage
            {
                Width = page.PageWidthDip,
                Height = page.PageHeightDip,
                Background = Brushes.White
            };

            var image = new Image
            {
                Source = page.Image,
                Width = page.PageWidthDip,
                Height = page.PageHeightDip,
                Stretch = Stretch.Fill
            };

            FixedPage.SetLeft(image, 0);
            FixedPage.SetTop(image, 0);
            fixedPage.Children.Add(image);

            var content = new PageContent();
            ((IAddChild)content).AddChild(fixedPage);
            document.Pages.Add(content);
        }

        return document;
    }

    private sealed class OnDemandPagePaginator : DocumentPaginator
    {
        private readonly int _pageCount;
        private readonly Func<int, PrintPreviewPage> _pageFactory;
        private Size _pageSize;

        public OnDemandPagePaginator(int pageCount, double pageWidthDip, double pageHeightDip, Func<int, PrintPreviewPage> pageFactory)
        {
            _pageCount = pageCount;
            _pageFactory = pageFactory;
            _pageSize = new Size(pageWidthDip, pageHeightDip);
        }

        public override bool IsPageCountValid => true;
        public override int PageCount => _pageCount;
        public override IDocumentPaginatorSource? Source => null;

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

            var page = _pageFactory(pageNumber);
            var fixedPage = new FixedPage
            {
                Width = page.PageWidthDip,
                Height = page.PageHeightDip,
                Background = Brushes.White
            };
            fixedPage.Children.Add(new Image
            {
                Source = page.Image,
                Width = page.PageWidthDip,
                Height = page.PageHeightDip,
                Stretch = Stretch.Fill
            });
            fixedPage.Measure(_pageSize);
            fixedPage.Arrange(new Rect(_pageSize));
            fixedPage.UpdateLayout();
            return new DocumentPage(fixedPage, _pageSize, new Rect(_pageSize), new Rect(_pageSize));
        }
    }
}
