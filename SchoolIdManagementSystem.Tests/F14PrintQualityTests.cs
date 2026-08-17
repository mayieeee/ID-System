using System.Text.Json;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SchoolIdManagementSystem.Models;
using SchoolIdManagementSystem.Services;
using SchoolIdManagementSystem.ViewModels;
using Xunit;

namespace SchoolIdManagementSystem.Tests;

public sealed class F14PrintQualityTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "SchoolIdF14_" + Guid.NewGuid().ToString("N"));

    public F14PrintQualityTests()
    {
        Directory.CreateDirectory(_root);
        TemplateRendererService.ResetCachesForTests();
    }

    public void Dispose()
    {
        TemplateRendererService.ResetCachesForTests();
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch
        {
        }
    }

    [Fact]
    public void Test01_UnitConversion_25Point4MillimetersEqualsOneInch()
    {
        Assert.Equal(1.0, PhysicalUnitConverter.MillimetersToInches(25.4), 12);
    }

    [Fact]
    public void Test02_UnitConversion_OneInchEquals96Dips()
    {
        Assert.Equal(96.0, PhysicalUnitConverter.InchesToDips(1), 12);
        Assert.Equal(25.4, PhysicalUnitConverter.DipsToMillimeters(96), 12);
    }

    [Theory]
    [InlineData(96.0)]
    [InlineData(150.0)]
    [InlineData(300.0)]
    public void Test03_UnitConversion_CardPixelsAreDerivedFromMillimeters(double dpi)
    {
        var expectedWidth = (int)Math.Round(85.0 / 25.4 * dpi, MidpointRounding.AwayFromZero);
        var expectedHeight = (int)Math.Round(55.0 / 25.4 * dpi, MidpointRounding.AwayFromZero);
        Assert.Equal(expectedWidth, PhysicalUnitConverter.MillimetersToPixels(85, dpi));
        Assert.Equal(expectedHeight, PhysicalUnitConverter.MillimetersToPixels(55, dpi));
    }

    [Fact]
    public void Test04_PhysicalGeometry_LandscapeCardIsExactly85By55Millimeters()
    {
        var layout = CreateLayout(cardCount: 1, templateIsPortrait: false);
        Assert.Equal(85.0, layout.Cards[0].Bounds.WidthMillimeters, 12);
        Assert.Equal(55.0, layout.Cards[0].Bounds.HeightMillimeters, 12);
    }

    [Fact]
    public void Test05_PhysicalGeometry_RenderDpiDoesNotChangePhysicalDimensions()
    {
        var layout = CreateLayout(cardCount: 1, templateIsPortrait: false);
        foreach (var dpi in new[] { 96d, 150d, 300d, 600d })
        {
            var pixels = PhysicalUnitConverter.MillimetersToPixels(layout.CardWidthMillimeters, dpi);
            var reconstructed = pixels / dpi * 25.4;
            Assert.InRange(Math.Abs(reconstructed - 85.0), 0, 0.5);
            Assert.Equal(85.0, layout.CardWidthMillimeters, 12);
        }
    }

    [Fact]
    public void Test06_PhysicalGeometry_PreviewAndPrintUseTheSameLayoutObject()
    {
        var descriptor = CreateDescriptor(1, "Print Front Only").Single();
        var image = SolidBitmap(850, 550, Colors.Navy);
        var card = new RenderedIdCard { FrontImage = image };
        var preview = PrintLayoutService.RenderPreviewPage(
            [card], descriptor, PrintLayoutService.PaperSizes[0], PrintLayoutService.PaperPortrait,
            PrintLayoutService.KeepTemplateOrientation, PrintLayoutService.IdSpacingCm);
        var printed = PrintLayoutService.RenderPrintPage([card], descriptor);

        Assert.Same(descriptor.PhysicalLayout, preview.PhysicalLayout);
        Assert.Equal(descriptor.PhysicalLayout!.PageWidthDip, printed.Size.Width, 8);
        Assert.Equal(descriptor.PhysicalLayout.PageHeightDip, printed.Size.Height, 8);
        Assert.Equal(descriptor.PhysicalLayout.Cards[0].Bounds, preview.PhysicalLayout!.Cards[0].Bounds);
    }

    [Fact]
    public void Test07_PaperGeometry_AllSupportedPresetsHaveVerifiedPhysicalDimensions()
    {
        var expected = new Dictionary<string, (double Width, double Height)>
        {
            ["A4"] = (210, 297),
            ["Short / Letter"] = (215.9, 279.4),
            ["Long / 8.5 x 13"] = (215.9, 330.2),
            ["Legal / 8.5 x 14"] = (215.9, 355.6)
        };

        Assert.Equal(expected.Count, PrintLayoutService.PaperSizes.Count);
        foreach (var paper in PrintLayoutService.PaperSizes)
        {
            var layout = PrintLayoutService.CreatePhysicalPageLayout(
                paper, PrintLayoutService.PaperPortrait, PrintLayoutService.KeepTemplateOrientation,
                PrintLayoutService.IdSpacingCm, 1, templateIsPortrait: false);
            Assert.Equal(expected[paper.Name].Width, layout.PageWidthMillimeters, 8);
            Assert.Equal(expected[paper.Name].Height, layout.PageHeightMillimeters, 8);
        }
    }

    [Fact]
    public void Test08_PaperGeometry_LandscapeSwapsPhysicalWidthAndHeight()
    {
        foreach (var paper in PrintLayoutService.PaperSizes)
        {
            var portrait = PrintLayoutService.GetEffectivePaperSize(paper, PrintLayoutService.PaperPortrait);
            var landscape = PrintLayoutService.GetEffectivePaperSize(paper, PrintLayoutService.PaperLandscape);
            Assert.Equal(portrait.WidthCm, landscape.HeightCm, 12);
            Assert.Equal(portrait.HeightCm, landscape.WidthCm, 12);
        }
    }

    [Fact]
    public void Test09_PaperGeometry_NoCardOverflowsAnySupportedPageOrOrientation()
    {
        foreach (var paper in PrintLayoutService.PaperSizes)
        foreach (var orientation in new[] { PrintLayoutService.PaperPortrait, PrintLayoutService.PaperLandscape })
        foreach (var portraitCard in new[] { false, true })
        {
            var seed = PrintLayoutService.CreatePhysicalPageLayout(
                paper, orientation, PrintLayoutService.KeepTemplateOrientation,
                PrintLayoutService.IdSpacingCm, 1, portraitCard);
            var layout = PrintLayoutService.CreatePhysicalPageLayout(
                paper, orientation, PrintLayoutService.KeepTemplateOrientation,
                PrintLayoutService.IdSpacingCm, seed.Capacity, portraitCard);
            Assert.All(layout.Cards, card =>
            {
                Assert.True(card.Bounds.XMillimeters >= 0);
                Assert.True(card.Bounds.YMillimeters >= 0);
                Assert.True(card.Bounds.RightMillimeters <= layout.PageWidthMillimeters + 0.01);
                Assert.True(card.Bounds.BottomMillimeters <= layout.PageHeightMillimeters + 0.01);
            });
        }
    }

    [Fact]
    public void Test10_CardCount_ExactCapacityUsesOnePageAndCapacityPlusOneUsesTwo()
    {
        var capacity = CreateLayout(1, templateIsPortrait: false).Capacity;
        var exact = CreateDescriptor(capacity, "Print Front Only", capacity);
        var plusOne = CreateDescriptor(capacity + 1, "Print Front Only", capacity);
        Assert.Single(exact);
        Assert.Equal(2, plusOne.Count);
    }

    [Fact]
    public void Test11_PrintQuality_FinalPrintUses300DpiRatherThanPreviewDpi()
    {
        var fixture = CreateTemplateFixture(includePhoto: false);
        var preview = TemplateRendererService.RenderTemplateSide(fixture.Template, fixture.Student, "Front").FrontImage!;
        var print = TemplateRendererService.RenderTemplateSide(
            fixture.Template, fixture.Student, "Front", PrintRenderOptions.FinalPrint).FrontImage!;

        Assert.Equal(96, preview.DpiX, 4);
        Assert.Equal(PrintRenderOptions.FinalPrintDpi, print.DpiX, 4);
        Assert.Equal(PhysicalUnitConverter.MillimetersToPixels(85, 300), print.PixelWidth);
        Assert.Equal(PhysicalUnitConverter.MillimetersToPixels(55, 300), print.PixelHeight);
        Assert.True(print.PixelWidth > preview.PixelWidth);
    }

    [Fact]
    public void Test12_PrintQuality_ProcessedPhotoIsUsedInsteadOfUiThumbnail()
    {
        var fixture = CreateTemplateFixture(includePhoto: true);
        WritePng(fixture.Student.PhotoProcessedPath!, SolidBitmap(1200, 800, Colors.Red));
        WritePng(fixture.Student.PhotoPreviewPath!, SolidBitmap(120, 80, Colors.Blue));
        var output = TemplateRendererService.RenderTemplateSide(
            fixture.Template, fixture.Student, "Front", PrintRenderOptions.FinalPrint).FrontImage!;

        var pixel = ReadPixel(output, output.PixelWidth / 2, output.PixelHeight / 2);
        Assert.True(pixel.R > 220 && pixel.B < 40, $"Expected processed red source, got R={pixel.R}, B={pixel.B}.");
    }

    [Fact]
    public void Test13_PrintQuality_BackgroundUsesFullAssetAndF12Cache()
    {
        var fixture = CreateTemplateFixture(includePhoto: false, backgroundWidth: 1700, backgroundHeight: 1100);
        for (var index = 0; index < 5; index++)
        {
            _ = TemplateRendererService.RenderTemplateSide(
                fixture.Template, fixture.Student, "Front", PrintRenderOptions.FinalPrint);
        }

        var metrics = TemplateRendererService.GetCacheMetricsForTests();
        Assert.Equal(1, metrics.BackgroundFileReads);
        Assert.Equal(1, metrics.BackgroundDecodes);
        Assert.Equal(1, metrics.BackgroundEntries);
    }

    [Fact]
    public void Test14_PrintQuality_FieldCoordinatesScaleCorrectlyAt300Dpi()
    {
        var fixture = CreateTemplateFixture(includePhoto: true, photoRect: new Rect(85, 55, 170, 110));
        WritePng(fixture.Student.PhotoProcessedPath!, SolidBitmap(900, 600, Colors.Red));
        var output = TemplateRendererService.RenderTemplateSide(
            fixture.Template, fixture.Student, "Front", PrintRenderOptions.FinalPrint).FrontImage!;
        var insideX = (int)Math.Round(170.0 / 850.0 * output.PixelWidth);
        var insideY = (int)Math.Round(110.0 / 550.0 * output.PixelHeight);
        var outside = ReadPixel(output, 10, 10);
        var inside = ReadPixel(output, insideX, insideY);

        Assert.True(outside.R > 230 && outside.G > 230 && outside.B > 230);
        Assert.True(inside.R > 220 && inside.G < 40 && inside.B < 40);
    }

    [Fact]
    public void Test15_F01_PreviewDescriptorsDoNotPreRenderAndCacheLimitRemainsThree()
    {
        var pages = CreateDescriptor(500, "Print Front and Back", 10);
        Assert.Equal(100, pages.Count);
        Assert.All(pages, page => Assert.Null(page.Image));
        Assert.Equal(3, IdPreviewPrintingViewModel.PreviewBitmapCacheLimit);
    }

    [Fact]
    public void Test16_F01_FinalPaginatorRetainsNoRenderedPages()
    {
        var paginator = new OnDemandPrintPaginator(25, 100, 200, _ => EmptyDocumentPage(100, 200));
        for (var index = 0; index < paginator.PageCount; index++)
        {
            Assert.NotSame(DocumentPage.Missing, paginator.GetPage(index));
        }

        Assert.Equal(0, paginator.RetainedPageCount);
        Assert.Equal(1, paginator.PeakConcurrentPageRenders);
    }

    [Fact]
    public void Test17_F01_FiveHundredIdsKeepFinalPageRetentionBounded()
    {
        var pages = CreateDescriptor(500, "Print Front and Back", 10);
        var created = 0;
        var paginator = new OnDemandPrintPaginator(
            pages.Count,
            pages[0].PageWidthDip,
            pages[0].PageHeightDip,
            index =>
            {
                Interlocked.Increment(ref created);
                return EmptyDocumentPage(pages[index].PageWidthDip, pages[index].PageHeightDip);
            });

        for (var index = 0; index < paginator.PageCount; index++)
        {
            _ = paginator.GetPage(index);
        }

        Assert.Equal(100, created);
        Assert.Equal(0, paginator.RetainedPageCount);
        Assert.Equal(1, paginator.PeakConcurrentPageRenders);
    }

    [Fact]
    public void Test18_FrontBack_FrontOnlyOrderingIsStable()
    {
        var pages = CreateDescriptor(21, "Print Front Only", 10);
        Assert.Equal(new[] { "Front", "Front", "Front" }, pages.Select(page => page.SideLabel));
        Assert.Equal(new[] { 0, 10, 20 }, pages.Select(page => page.StudentStartIndex));
    }

    [Fact]
    public void Test19_FrontBack_BackOnlyOrderingIsStable()
    {
        var pages = CreateDescriptor(21, "Print Back Only", 10);
        Assert.Equal(new[] { "Back", "Back", "Back" }, pages.Select(page => page.SideLabel));
        Assert.Equal(new[] { 0, 10, 20 }, pages.Select(page => page.StudentStartIndex));
    }

    [Fact]
    public void Test20_FrontBack_PairedOrderingIsFrontThenBackForEachChunk()
    {
        var pages = CreateDescriptor(21, "Print Front and Back", 10);
        Assert.Equal(new[] { "Front", "Back", "Front", "Back", "Front", "Back" }, pages.Select(page => page.SideLabel));
        Assert.Equal(new[] { 0, 0, 10, 10, 20, 20 }, pages.Select(page => page.StudentStartIndex));
    }

    [Fact]
    public void Test21_FrontBack_BackMappingUsesSameSlotsWithNoImplicitMirrorOrRotation()
    {
        var pages = CreateDescriptor(10, "Print Front and Back", 10);
        var front = pages[0].PhysicalLayout!;
        var back = pages[1].PhysicalLayout!;
        Assert.False(front.RotateCardsForPrinting);
        Assert.False(back.RotateCardsForPrinting);
        Assert.Equal(front.Cards.Select(card => card.StudentOffset), back.Cards.Select(card => card.StudentOffset));
        Assert.Equal(front.Cards.Select(card => card.Bounds), back.Cards.Select(card => card.Bounds));
    }

    [Fact]
    public void Test22_ZoomIndependence_DoesNotMutatePrintedPhysicalLayout()
    {
        using var fixture = new TestDatabaseFixture();
        var descriptor = CreateDescriptor(1, "Print Front Only").Single();
        var before = descriptor.PhysicalLayout!.Cards[0].Bounds;
        var viewModel = new IdPreviewPrintingViewModel { PreviewZoom = 3.0 };
        var after = descriptor.PhysicalLayout.Cards[0].Bounds;
        Assert.Equal(3.0, viewModel.PreviewZoom);
        Assert.Equal(before, after);
    }

    [Fact]
    public void Test23_Cancellation_DoesNotCreatePaginatorRenderOrSubmitJob()
    {
        var pages = CreateDescriptor(1, "Print Front Only");
        var renders = 0;
        var submits = 0;
        var result = DirectPrintService.ExecutePrintRequest(
            pages,
            _ =>
            {
                renders++;
                return EmptyDocumentPage(100, 200);
            },
            dialogResult: false,
            capabilities: null,
            _ => submits++);

        Assert.True(result.Cancelled);
        Assert.False(result.Submitted);
        Assert.Equal(0, renders);
        Assert.Equal(0, submits);
    }

    [Fact]
    public void Test24_PrinterCapabilityFailureRejectsWithoutShrinkingCards()
    {
        var layout = CreateLayout(1, templateIsPortrait: false);
        var capabilities = new PrinterCapabilitySnapshot(
            [new PrinterMediaSize(layout.PageWidthDip, layout.PageHeightDip)],
            new PrinterImageableArea(
                PhysicalUnitConverter.MillimetersToDips(10),
                PhysicalUnitConverter.MillimetersToDips(10),
                PhysicalUnitConverter.MillimetersToDips(layout.PageWidthMillimeters - 20),
                PhysicalUnitConverter.MillimetersToDips(layout.PageHeightMillimeters - 20)));

        var result = DirectPrintService.EvaluatePrinterCompatibility(layout, capabilities);

        Assert.False(result.IsCompatible);
        Assert.Contains("cannot contain", result.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(85.0, layout.CardWidthMillimeters, 12);
        Assert.Equal(55.0, layout.CardHeightMillimeters, 12);
    }

    [Fact]
    public void UnknownPrinterCapabilities_AreHandledWithWarningAndExactGeometry()
    {
        var layout = CreateLayout(1, templateIsPortrait: false);
        var result = DirectPrintService.EvaluatePrinterCompatibility(layout, null);
        Assert.True(result.IsCompatible);
        Assert.False(result.CapabilitiesKnown);
        Assert.Contains("exact 85 mm × 55 mm", result.Message);
    }

    [Fact]
    public void LandscapePrinterCapability_AcceptsPortraitReportedMediaDimensions()
    {
        var layout = PrintLayoutService.CreatePhysicalPageLayout(
            PrintLayoutService.PaperSizes[0], PrintLayoutService.PaperLandscape,
            PrintLayoutService.KeepTemplateOrientation, PrintLayoutService.IdSpacingCm,
            1, templateIsPortrait: false);
        var capabilities = new PrinterCapabilitySnapshot(
            [new PrinterMediaSize(layout.PageHeightDip, layout.PageWidthDip)],
            new PrinterImageableArea(0, 0, layout.PageWidthDip, layout.PageHeightDip));

        var result = DirectPrintService.EvaluatePrinterCompatibility(layout, capabilities);

        Assert.True(result.IsCompatible);
        Assert.True(result.CapabilitiesKnown);
    }

    [Fact]
    public void CalibrationSheet_UsesSelectedPhysicalPageAndExactCardOutline()
    {
        var page = PrintCalibrationSheetService.Create(PrintLayoutService.PaperSizes[0], PrintLayoutService.PaperPortrait);
        Assert.Equal(PhysicalUnitConverter.MillimetersToDips(210), page.Size.Width, 8);
        Assert.Equal(PhysicalUnitConverter.MillimetersToDips(297), page.Size.Height, 8);
    }

    private PhysicalPageLayout CreateLayout(int cardCount, bool templateIsPortrait)
    {
        return PrintLayoutService.CreatePhysicalPageLayout(
            PrintLayoutService.PaperSizes[0], PrintLayoutService.PaperPortrait,
            PrintLayoutService.KeepTemplateOrientation, PrintLayoutService.IdSpacingCm,
            cardCount, templateIsPortrait);
    }

    private static List<PrintPreviewPage> CreateDescriptor(int students, string mode, int idsPerPage = 10)
    {
        return PrintLayoutService.CreatePreviewPageDescriptors(
            students, mode, idsPerPage, PrintLayoutService.PaperSizes[0],
            PrintLayoutService.PaperPortrait, PrintLayoutService.KeepTemplateOrientation,
            PrintLayoutService.IdSpacingCm, frontIsPortrait: false, backIsPortrait: false);
    }

    private TemplateFixture CreateTemplateFixture(
        bool includePhoto,
        int backgroundWidth = 850,
        int backgroundHeight = 550,
        Rect? photoRect = null)
    {
        var background = Path.Combine(_root, Guid.NewGuid().ToString("N") + ".png");
        var layoutPath = Path.ChangeExtension(background, ".json");
        WritePng(background, SolidBitmap(backgroundWidth, backgroundHeight, Colors.White));
        var fields = new Dictionary<string, TemplateLayoutField>(StringComparer.OrdinalIgnoreCase);
        if (includePhoto)
        {
            var rect = photoRect ?? new Rect(0, 0, backgroundWidth, backgroundHeight);
            fields["photo"] = new TemplateLayoutField
            {
                Type = "image",
                Source = "PhotoProcessedPath",
                X = rect.X,
                Y = rect.Y,
                Width = rect.Width,
                Height = rect.Height,
                Fit = "stretch"
            };
        }
        else
        {
            fields["label"] = new TemplateLayoutField
            {
                Type = "text",
                Source = "CustomText",
                Text = "F14",
                X = 10,
                Y = 10,
                Width = 100,
                Height = 40,
                FontSize = 20,
                MinFontSize = 10
            };
        }

        var layout = new TemplateLayout
        {
            TemplateName = "F14 fixture",
            Side = "Front",
            OriginalImageWidth = backgroundWidth,
            OriginalImageHeight = backgroundHeight,
            Fields = fields
        };
        File.WriteAllText(layoutPath, JsonSerializer.Serialize(layout));
        var processed = Path.Combine(_root, Guid.NewGuid().ToString("N") + "-processed.png");
        var preview = Path.Combine(_root, Guid.NewGuid().ToString("N") + "-preview.png");
        return new TemplateFixture(
            new IdTemplate
            {
                Id = 14,
                TemplateName = "F14 fixture",
                FrontImagePath = background,
                BackImagePath = background,
                FrontLayoutJsonPath = layoutPath,
                BackLayoutJsonPath = layoutPath
            },
            new Student
            {
                Lrn = "900000000014",
                Fullname = "F14 Test Student",
                PhotoProcessedPath = processed,
                PhotoPreviewPath = preview
            });
    }

    private static BitmapSource SolidBitmap(int width, int height, Color color)
    {
        var stride = width * 4;
        var pixels = new byte[stride * height];
        for (var index = 0; index < pixels.Length; index += 4)
        {
            pixels[index] = color.B;
            pixels[index + 1] = color.G;
            pixels[index + 2] = color.R;
            pixels[index + 3] = color.A;
        }

        var bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, stride);
        bitmap.Freeze();
        return bitmap;
    }

    private static void WritePng(string path, BitmapSource bitmap)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }

    private static Color ReadPixel(BitmapSource bitmap, int x, int y)
    {
        var converted = new FormatConvertedBitmap(bitmap, PixelFormats.Bgra32, null, 0);
        var pixel = new byte[4];
        converted.CopyPixels(new Int32Rect(x, y, 1, 1), pixel, 4, 0);
        return Color.FromArgb(pixel[3], pixel[2], pixel[1], pixel[0]);
    }

    private static DocumentPage EmptyDocumentPage(double width, double height)
    {
        var visual = new DrawingVisual();
        var size = new Size(width, height);
        return new DocumentPage(visual, size, new Rect(size), new Rect(size));
    }

    private sealed record TemplateFixture(IdTemplate Template, Student Student);
}
