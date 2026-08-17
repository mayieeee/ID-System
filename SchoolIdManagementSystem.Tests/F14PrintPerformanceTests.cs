using System.Diagnostics;
using System.Text.Json;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SchoolIdManagementSystem.Models;
using SchoolIdManagementSystem.Services;
using Xunit;
using Xunit.Abstractions;

namespace SchoolIdManagementSystem.Tests;

public sealed class F14PrintPerformanceTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "SchoolIdF14Perf_" + Guid.NewGuid().ToString("N"));
    private readonly ITestOutputHelper _output;
    private readonly IdTemplate _template;

    public F14PrintPerformanceTests(ITestOutputHelper output)
    {
        _output = output;
        Directory.CreateDirectory(_root);
        _template = CreateTemplate();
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

    [Theory]
    [InlineData(10)]
    [InlineData(100)]
    [InlineData(500)]
    [InlineData(1000)]
    public void LargeJob_ProfileRemainsOnDemandAndRetainsNoPrintPages(int studentCount)
    {
        ForceCollection();
        using var process = Process.GetCurrentProcess();
        process.Refresh();
        var workingBefore = process.WorkingSet64;
        var privateBefore = process.PrivateMemorySize64;
        var handlesBefore = process.HandleCount;

        var stopwatch = Stopwatch.StartNew();
        var descriptors = PrintLayoutService.CreatePreviewPageDescriptors(
            studentCount,
            "Print Front and Back",
            10,
            PrintLayoutService.PaperSizes[0],
            PrintLayoutService.PaperPortrait,
            PrintLayoutService.KeepTemplateOrientation,
            PrintLayoutService.IdSpacingCm,
            frontIsPortrait: false,
            backIsPortrait: false);
        stopwatch.Stop();
        var preparationMs = stopwatch.Elapsed.TotalMilliseconds;

        var first = descriptors[0];
        stopwatch.Restart();
        var previewCards = RenderCards(first.StudentCount, first.SideLabel, PrintRenderOptions.Preview);
        var preview = PrintLayoutService.RenderPreviewPage(
            previewCards,
            first,
            PrintLayoutService.PaperSizes[0],
            PrintLayoutService.PaperPortrait,
            PrintLayoutService.KeepTemplateOrientation,
            PrintLayoutService.IdSpacingCm);
        stopwatch.Stop();
        var previewMs = stopwatch.Elapsed.TotalMilliseconds;
        Assert.NotNull(preview.Image);

        stopwatch.Restart();
        var printCards = RenderCards(first.StudentCount, first.SideLabel, PrintRenderOptions.FinalPrint);
        var printPage = PrintLayoutService.RenderPrintPage(printCards, first);
        stopwatch.Stop();
        var printMs = stopwatch.Elapsed.TotalMilliseconds;
        Assert.Equal(first.PageWidthDip, printPage.Size.Width, 8);

        var paginator = new OnDemandPrintPaginator(
            descriptors.Count,
            first.PageWidthDip,
            first.PageHeightDip,
            _ => printPage);
        _ = paginator.GetPage(0);
        _ = paginator.GetPage(descriptors.Count - 1);
        process.Refresh();

        _output.WriteLine(
            "F14_JOB ids={0} pages={1} preview_prepare_ms={2:F3} preview_page_ms={3:F3} print_page_ms={4:F3} print_dpi={5:F0} working_set_mib={6:F1} private_mib={7:F1} handles={8} working_delta_mib={9:F1} private_delta_mib={10:F1} handle_delta={11} retained_print_pages={12} peak_concurrent_renders={13}",
            studentCount,
            descriptors.Count,
            preparationMs,
            previewMs,
            printMs,
            PrintRenderOptions.FinalPrintDpi,
            process.WorkingSet64 / 1024d / 1024d,
            process.PrivateMemorySize64 / 1024d / 1024d,
            process.HandleCount,
            (process.WorkingSet64 - workingBefore) / 1024d / 1024d,
            (process.PrivateMemorySize64 - privateBefore) / 1024d / 1024d,
            process.HandleCount - handlesBefore,
            paginator.RetainedPageCount,
            paginator.PeakConcurrentPageRenders);

        Assert.Equal(0, paginator.RetainedPageCount);
        Assert.InRange(paginator.PeakConcurrentPageRenders, 1, 1);
        Assert.Equal((int)Math.Ceiling(studentCount / 10d) * 2, descriptors.Count);
    }

    [Fact]
    public void DpiComparison_ReportsDerivedDimensionsTimeAndActiveBitmapMemory()
    {
        var student = CreateStudent(1);
        _ = TemplateRendererService.RenderTemplateSide(
            _template, student, "Front", new PrintRenderOptions(RenderPurpose.Print, 96));
        foreach (var dpi in new[] { 96d, 150d, 300d })
        {
            var options = new PrintRenderOptions(RenderPurpose.Print, dpi);
            var stopwatch = Stopwatch.StartNew();
            var image = TemplateRendererService.RenderTemplateSide(_template, student, "Front", options).FrontImage!;
            stopwatch.Stop();
            var approximateBytes = (long)image.PixelWidth * image.PixelHeight * 4;

            _output.WriteLine(
                "F14_DPI dpi={0:F0} render_ms={1:F3} pixels={2}x{3} active_bitmap_mib={4:F2}",
                dpi,
                stopwatch.Elapsed.TotalMilliseconds,
                image.PixelWidth,
                image.PixelHeight,
                approximateBytes / 1024d / 1024d);

            Assert.Equal(PhysicalUnitConverter.MillimetersToPixels(85, dpi), image.PixelWidth);
            Assert.Equal(PhysicalUnitConverter.MillimetersToPixels(55, dpi), image.PixelHeight);
            Assert.True(image.IsFrozen);
        }
    }

    private List<RenderedIdCard> RenderCards(int count, string side, PrintRenderOptions options)
    {
        var result = new List<RenderedIdCard>(count);
        for (var index = 0; index < count; index++)
        {
            var student = CreateStudent(index);
            var rendered = TemplateRendererService.RenderTemplateSide(_template, student, side, options);
            result.Add(new RenderedIdCard
            {
                Student = student,
                FrontImage = rendered.FrontImage,
                BackImage = rendered.BackImage
            });
        }

        return result;
    }

    private IdTemplate CreateTemplate()
    {
        var backgroundPath = Path.Combine(_root, "background.png");
        var layoutPath = Path.Combine(_root, "layout.json");
        var background = new WriteableBitmap(850, 550, 96, 96, PixelFormats.Bgra32, null);
        var pixels = Enumerable.Repeat((byte)245, 850 * 550 * 4).ToArray();
        for (var index = 3; index < pixels.Length; index += 4)
        {
            pixels[index] = 255;
        }

        background.WritePixels(new System.Windows.Int32Rect(0, 0, 850, 550), pixels, 850 * 4, 0);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(background));
        using (var stream = File.Create(backgroundPath))
        {
            encoder.Save(stream);
        }

        var layout = new TemplateLayout
        {
            TemplateName = "F14 performance",
            Side = "Front",
            OriginalImageWidth = 850,
            OriginalImageHeight = 550,
            Fields = new Dictionary<string, TemplateLayoutField>
            {
                ["name"] = new()
                {
                    Type = "text",
                    Source = "Fullname",
                    X = 80,
                    Y = 220,
                    Width = 690,
                    Height = 80,
                    FontSize = 36,
                    MinFontSize = 18,
                    Align = "Center",
                    AutoFit = true,
                    MaxLines = 1
                },
                ["lrn"] = new()
                {
                    Type = "text",
                    Source = "Lrn",
                    X = 220,
                    Y = 330,
                    Width = 410,
                    Height = 50,
                    FontSize = 24,
                    MinFontSize = 14,
                    Align = "Center"
                }
            }
        };
        File.WriteAllText(layoutPath, JsonSerializer.Serialize(layout));
        return new IdTemplate
        {
            Id = 1400,
            TemplateName = "F14 performance",
            FrontImagePath = backgroundPath,
            BackImagePath = backgroundPath,
            FrontLayoutJsonPath = layoutPath,
            BackLayoutJsonPath = layoutPath
        };
    }

    private static Student CreateStudent(int index)
    {
        return new Student
        {
            Lrn = $"8{index:00000000000}",
            Fullname = $"Generated F14 Student {index:0000}"
        };
    }

    private static void ForceCollection()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
    }
}
