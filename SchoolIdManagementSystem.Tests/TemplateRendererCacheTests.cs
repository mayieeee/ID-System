using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Media.Imaging;
using OpenCvSharp;
using SchoolIdManagementSystem.Models;
using SchoolIdManagementSystem.Services;
using Xunit;
using Xunit.Abstractions;

namespace SchoolIdManagementSystem.Tests;

public sealed class TemplateRendererCacheTests : IDisposable
{
    private readonly TestDatabaseFixture _fixture = new();
    private readonly ITestOutputHelper _output;

    public TemplateRendererCacheTests(ITestOutputHelper output)
    {
        _output = output;
        TemplateRendererService.ResetCachesForTests();
    }

    public void Dispose()
    {
        TemplateRendererService.ResetCachesForTests();
        _fixture.Dispose();
    }

    [Fact]
    public void UnchangedTemplate_LayoutAndBackgroundAreLoadedOnce()
    {
        var fixture = CreateTemplate("cache-hit", new Scalar(20, 80, 160));

        for (var index = 0; index < 10; index++)
        {
            Assert.Equal(850, Render(fixture).PixelWidth);
        }

        var metrics = TemplateRendererService.GetCacheMetricsForTests();
        Assert.Equal(1, metrics.LayoutFileReads);
        Assert.Equal(1, metrics.LayoutDeserializations);
        Assert.Equal(1, metrics.BackgroundFileReads);
        Assert.Equal(1, metrics.BackgroundDecodes);
    }

    [Fact]
    public void LayoutSaveInvalidation_UsesNewFieldPositionImmediately()
    {
        var fixture = CreateTemplate("layout-save", new Scalar(255, 255, 255));
        var before = BitmapHash(Render(fixture));
        WriteLayout(fixture.LayoutPath, x: 260, text: "CACHE TEST");

        TemplateRendererService.InvalidateTemplateAssets(fixture.LayoutPath);
        var after = BitmapHash(Render(fixture));

        Assert.NotEqual(before, after);
        var metrics = TemplateRendererService.GetCacheMetricsForTests();
        Assert.Equal(2, metrics.LayoutFileReads);
        Assert.Equal(2, metrics.LayoutDeserializations);
    }

    [Fact]
    public void BackgroundReplacement_InvalidatesCacheAndDoesNotHoldFileLock()
    {
        var fixture = CreateTemplate("background-save", new Scalar(0, 0, 255));
        AssertPixel(Render(fixture), red: 255, green: 0, blue: 0);
        var replacement = CreateBackground("replacement.png", new Scalar(255, 0, 0));

        TemplateService.ImportTemplateAsset(replacement, Path.GetDirectoryName(fixture.BackgroundPath)!, Path.GetFileName(fixture.BackgroundPath));

        AssertPixel(Render(fixture), red: 0, green: 0, blue: 255);
        var metrics = TemplateRendererService.GetCacheMetricsForTests();
        Assert.Equal(2, metrics.BackgroundFileReads);
        Assert.Equal(2, metrics.BackgroundDecodes);
    }

    [Fact]
    public void ExternalFileUpdates_AreDetectedByVersionWithoutRestart()
    {
        var fixture = CreateTemplate("external-update", new Scalar(0, 0, 255));
        var before = BitmapHash(Render(fixture));
        var future = DateTime.UtcNow.AddSeconds(5);
        WriteLayout(fixture.LayoutPath, x: 300, text: "EXTERNAL");
        File.SetLastWriteTimeUtc(fixture.LayoutPath, future);
        WriteBackground(fixture.BackgroundPath, new Scalar(0, 255, 0));
        File.SetLastWriteTimeUtc(fixture.BackgroundPath, future);

        var after = BitmapHash(Render(fixture));

        Assert.NotEqual(before, after);
        var metrics = TemplateRendererService.GetCacheMetricsForTests();
        Assert.Equal(2, metrics.LayoutFileReads);
        Assert.Equal(2, metrics.BackgroundFileReads);
    }

    [Fact]
    public void CorruptLayout_IsNotCachedAndRepairLoadsOnNextRender()
    {
        var fixture = CreateTemplate("corrupt-repair", new Scalar(100, 100, 100), width: 320, height: 200);
        File.WriteAllText(fixture.LayoutPath, "{ this is not json }");
        TemplateRendererService.ResetCachesForTests();

        var error = Render(fixture);
        WriteLayout(fixture.LayoutPath, x: 20, text: "REPAIRED");
        File.SetLastWriteTimeUtc(fixture.LayoutPath, DateTime.UtcNow.AddSeconds(5));
        var repaired = Render(fixture);

        Assert.Equal(850, error.PixelWidth);
        Assert.Equal(320, repaired.PixelWidth);
        var metrics = TemplateRendererService.GetCacheMetricsForTests();
        Assert.Equal(2, metrics.LayoutFileReads);
        Assert.Equal(2, metrics.LayoutDeserializations);
    }

    [Fact]
    public void CacheBound_EvictsLeastRecentlyUsedAssetsAndAllowsReload()
    {
        var fixtures = Enumerable.Range(0, TemplateRendererService.LayoutCacheLimit + 2)
            .Select(index => CreateTemplate($"bound-{index:00}", new Scalar(index, 40, 80), width: 120, height: 80))
            .ToList();

        foreach (var fixture in fixtures)
        {
            Render(fixture);
        }

        var bounded = TemplateRendererService.GetCacheMetricsForTests();
        Assert.Equal(TemplateRendererService.LayoutCacheLimit, bounded.LayoutEntries);
        Assert.Equal(TemplateRendererService.BackgroundCacheLimit, bounded.BackgroundEntries);
        Render(fixtures[0]);
        var reloaded = TemplateRendererService.GetCacheMetricsForTests();
        Assert.Equal(fixtures.Count + 1, reloaded.LayoutFileReads);
        Assert.Equal(fixtures.Count + 1, reloaded.BackgroundDecodes);
    }

    [Fact]
    public void ConcurrentRendererCalls_ShareAssetsWithoutMixingOrCorruption()
    {
        var red = CreateTemplate("concurrent-red", new Scalar(0, 0, 255), width: 240, height: 150);
        var blue = CreateTemplate("concurrent-blue", new Scalar(255, 0, 0), width: 240, height: 150);
        var results = new BitmapSource[24];

        Parallel.For(0, results.Length, index =>
        {
            results[index] = Render(index % 2 == 0 ? red : blue);
        });

        for (var index = 0; index < results.Length; index++)
        {
            Assert.True(results[index].IsFrozen);
            if (index % 2 == 0)
            {
                AssertPixel(results[index], red: 255, green: 0, blue: 0);
            }
            else
            {
                AssertPixel(results[index], red: 0, green: 0, blue: 255);
            }
        }

        var metrics = TemplateRendererService.GetCacheMetricsForTests();
        Assert.Equal(2, metrics.LayoutFileReads);
        Assert.Equal(2, metrics.BackgroundDecodes);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(10)]
    [InlineData(100)]
    [InlineData(500)]
    public void RepeatedRenderProfile_RecordsBeforeAndAfterCacheBehavior(int renderCount)
    {
        var fixture = CreateTemplate($"perf-{renderCount}", new Scalar(240, 245, 250));
        using var process = Process.GetCurrentProcess();
        TemplateRendererService.ResetCachesForTests();
        var before = Measure(process, () =>
        {
            for (var index = 0; index < renderCount; index++)
            {
                TemplateRendererService.ClearCacheEntriesForTests();
                _ = Render(fixture);
                CollectPeriodically(index);
            }
        });
        var uncachedMetrics = TemplateRendererService.GetCacheMetricsForTests();

        TemplateRendererService.ResetCachesForTests();
        var after = Measure(process, () =>
        {
            for (var index = 0; index < renderCount; index++)
            {
                _ = Render(fixture);
                CollectPeriodically(index);
            }
        });
        var cachedMetrics = TemplateRendererService.GetCacheMetricsForTests();

        _output.WriteLine(
            "TEMPLATE renders={0} before_ms={1:F3} after_ms={2:F3} before_layout_reads={3} after_layout_reads={4} before_parses={5} after_parses={6} before_background_reads={7} after_background_reads={8} before_decodes={9} after_decodes={10} before_working_delta={11} after_working_delta={12} before_private_delta={13} after_private_delta={14} before_handle_delta={15} after_handle_delta={16}",
            renderCount,
            before.Elapsed.TotalMilliseconds,
            after.Elapsed.TotalMilliseconds,
            uncachedMetrics.LayoutFileReads,
            cachedMetrics.LayoutFileReads,
            uncachedMetrics.LayoutDeserializations,
            cachedMetrics.LayoutDeserializations,
            uncachedMetrics.BackgroundFileReads,
            cachedMetrics.BackgroundFileReads,
            uncachedMetrics.BackgroundDecodes,
            cachedMetrics.BackgroundDecodes,
            before.WorkingSetDelta,
            after.WorkingSetDelta,
            before.PrivateDelta,
            after.PrivateDelta,
            before.HandleDelta,
            after.HandleDelta);
        Assert.Equal(renderCount, uncachedMetrics.LayoutFileReads);
        Assert.Equal(renderCount, uncachedMetrics.BackgroundDecodes);
        Assert.Equal(1, cachedMetrics.LayoutFileReads);
        Assert.Equal(1, cachedMetrics.BackgroundDecodes);
    }

    private TemplateFixture CreateTemplate(string name, Scalar color, int width = 850, int height = 550)
    {
        var backgroundPath = CreateBackground(name + ".png", color, width, height);
        var layoutPath = Path.Combine(_fixture.Root, name + ".json");
        WriteLayout(layoutPath, x: 40, text: "CACHE TEST");
        return new TemplateFixture(backgroundPath, layoutPath);
    }

    private string CreateBackground(string fileName, Scalar color, int width = 850, int height = 550)
    {
        var path = Path.Combine(_fixture.Root, fileName);
        WriteBackground(path, color, width, height);
        return path;
    }

    private static void WriteBackground(string path, Scalar color, int width = 850, int height = 550)
    {
        using var image = new Mat(height, width, MatType.CV_8UC3, color);
        Assert.True(Cv2.ImWrite(path, image));
    }

    private static void WriteLayout(string path, double x, string text)
    {
        var layout = new TemplateLayout
        {
            TemplateName = "Cache Fixture",
            Side = "Front",
            Fields = new Dictionary<string, TemplateLayoutField>(StringComparer.OrdinalIgnoreCase)
            {
                ["label"] = new()
                {
                    Type = "text",
                    Source = "CustomText",
                    Text = text,
                    X = x,
                    Y = 30,
                    Width = 300,
                    Height = 60,
                    FontSize = 30,
                    MinFontSize = 16,
                    Color = "#000000"
                }
            }
        };
        File.WriteAllText(path, JsonSerializer.Serialize(layout));
    }

    private static BitmapSource Render(TemplateFixture fixture)
    {
        return TemplateRendererService.RenderSide(
            fixture.BackgroundPath,
            fixture.LayoutPath,
            new Student { Lrn = "830000000001", Fullname = "Cache Student" });
    }

    private static void AssertPixel(BitmapSource bitmap, byte red, byte green, byte blue)
    {
        var pixel = new byte[4];
        bitmap.CopyPixels(new Int32Rect(0, 0, 1, 1), pixel, 4, 0);
        Assert.InRange(pixel[0], (byte)Math.Max(0, blue - 2), (byte)Math.Min(255, blue + 2));
        Assert.InRange(pixel[1], (byte)Math.Max(0, green - 2), (byte)Math.Min(255, green + 2));
        Assert.InRange(pixel[2], (byte)Math.Max(0, red - 2), (byte)Math.Min(255, red + 2));
    }

    private static string BitmapHash(BitmapSource bitmap)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return Convert.ToHexString(SHA256.HashData(stream.ToArray()));
    }

    private static Measurement Measure(Process process, Action action)
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        process.Refresh();
        var working = process.WorkingSet64;
        var privateMemory = process.PrivateMemorySize64;
        var handles = process.HandleCount;
        var stopwatch = Stopwatch.StartNew();
        action();
        stopwatch.Stop();
        process.Refresh();
        return new Measurement(
            stopwatch.Elapsed,
            process.WorkingSet64 - working,
            process.PrivateMemorySize64 - privateMemory,
            process.HandleCount - handles);
    }

    private static void CollectPeriodically(int index)
    {
        if (index > 0 && index % 50 == 0)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
    }

    private sealed record TemplateFixture(string BackgroundPath, string LayoutPath);
    private sealed record Measurement(TimeSpan Elapsed, long WorkingSetDelta, long PrivateDelta, int HandleDelta);
}
