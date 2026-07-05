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
}
