using System.Diagnostics;
using SchoolIdManagementSystem.Models;
using SchoolIdManagementSystem.Services;
using SchoolIdManagementSystem.ViewModels;
using Xunit;
using Xunit.Abstractions;

namespace SchoolIdManagementSystem.Tests;

public sealed class PrintPreviewVirtualizationTests : IDisposable
{
    private readonly TestDatabaseFixture _fixture = new();
    private readonly ITestOutputHelper _output;

    public PrintPreviewVirtualizationTests(ITestOutputHelper output)
    {
        _output = output;
    }

    public void Dispose() => _fixture.Dispose();

    [Fact]
    public async Task MultiPagePreview_RetainsAtMostThreeBitmapsAcrossNavigation()
    {
        using var process = Process.GetCurrentProcess();
        process.Refresh();
        var workingSetBefore = process.WorkingSet64;
        var privateMemoryBefore = process.PrivateMemorySize64;
        var handlesBefore = process.HandleCount;

        AddStudents(25);
        var viewModel = new IdPreviewPrintingViewModel();
        foreach (var student in viewModel.Students)
        {
            student.IsSelected = true;
        }

        viewModel.SelectedPrintType = "Print Front and Back";
        viewModel.SelectedIdsPerPage = 2;
        await viewModel.GeneratePreviewAsync();

        Assert.Equal(26, viewModel.PreviewPages.Count);
        Assert.InRange(viewModel.CachedPreviewBitmapCount, 1, IdPreviewPrintingViewModel.PreviewBitmapCacheLimit);
        Assert.Equal("Front", viewModel.PreviewPages[0].SideLabel);
        Assert.Equal("Back", viewModel.PreviewPages[1].SideLabel);

        for (var transition = 0; transition < 20; transition++)
        {
            var page = transition % 2 == 0 ? Math.Min(20, viewModel.PreviewPages.Count) : 2;
            await viewModel.NavigateToPreviewPageAsync(page);
            Assert.InRange(viewModel.CachedPreviewBitmapCount, 1, IdPreviewPrintingViewModel.PreviewBitmapCacheLimit);
            Assert.NotNull(viewModel.SelectedPreviewPage?.Image);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        process.Refresh();
        _output.WriteLine(
            "Preview test process sample — before: working set {0:N1} MiB, private {1:N1} MiB, handles {2:N0}; " +
            "after 20 transitions: working set {3:N1} MiB, private {4:N1} MiB, handles {5:N0}; cached bitmaps {6:N0}/{7:N0}.",
            workingSetBefore / 1024d / 1024d,
            privateMemoryBefore / 1024d / 1024d,
            handlesBefore,
            process.WorkingSet64 / 1024d / 1024d,
            process.PrivateMemorySize64 / 1024d / 1024d,
            process.HandleCount,
            viewModel.CachedPreviewBitmapCount,
            IdPreviewPrintingViewModel.PreviewBitmapCacheLimit);
    }

    [Fact]
    public async Task NewPreviewRequest_CancelsAndReplacesOutdatedSideResults()
    {
        AddStudents(40);
        var viewModel = new IdPreviewPrintingViewModel();
        foreach (var student in viewModel.Students)
        {
            student.IsSelected = true;
        }

        viewModel.SelectedIdsPerPage = 1;
        viewModel.SelectedPrintType = "Print Front Only";
        var outdated = viewModel.GeneratePreviewAsync();
        viewModel.SelectedPrintType = "Print Back Only";
        viewModel.SelectedPaperOrientation = PrintLayoutService.PaperLandscape;
        viewModel.SelectedIdsPerPage = 5;
        viewModel.SpacingBetweenIdsCm = "0.5";
        viewModel.SelectedTemplate = viewModel.Templates.Last();
        var current = viewModel.GeneratePreviewAsync();

        await Task.WhenAll(outdated, current);

        Assert.NotEmpty(viewModel.PreviewPages);
        Assert.All(viewModel.PreviewPages, page => Assert.Equal("Back", page.SideLabel));
        Assert.All(viewModel.PreviewPages, page => Assert.Contains("Landscape", page.DebugInfo));
        Assert.All(viewModel.PreviewPages, page => Assert.Contains("ID gap 0.5 cm", page.DebugInfo));
        Assert.Equal(8, viewModel.PreviewPages.Count);
        Assert.InRange(viewModel.CachedPreviewBitmapCount, 1, IdPreviewPrintingViewModel.PreviewBitmapCacheLimit);
    }

    [Theory]
    [InlineData(1, "Print Front Only", 5, 1)]
    [InlineData(5, "Print Front Only", 5, 1)]
    [InlineData(5, "Print Back Only", 2, 3)]
    [InlineData(5, "Print Front and Back", 2, 6)]
    public void PageMetadata_CoversSmallAndMultiPageJobsWithoutImages(
        int students,
        string printType,
        int idsPerPage,
        int expectedPages)
    {
        var pages = PrintLayoutService.CreatePreviewPageDescriptors(
            students,
            printType,
            idsPerPage,
            PrintLayoutService.PaperSizes[0],
            PrintLayoutService.PaperPortrait,
            PrintLayoutService.RotateForPrinting,
            PrintLayoutService.IdSpacingCm,
            frontIsPortrait: false,
            backIsPortrait: false);

        Assert.Equal(expectedPages, pages.Count);
        Assert.All(pages, page => Assert.Null(page.Image));
    }

    [Fact]
    public void SideRenderer_DoesNotRenderUnusedTemplateSide()
    {
        var template = TemplateService.GetActiveTemplates().First();
        var student = new Student { Lrn = "100000000001", Fullname = "Preview Student" };

        var front = TemplateRendererService.RenderTemplateSide(template, student, "Front");
        var back = TemplateRendererService.RenderTemplateSide(template, student, "Back");

        Assert.NotNull(front.FrontImage);
        Assert.Null(front.BackImage);
        Assert.Null(back.FrontImage);
        Assert.NotNull(back.BackImage);
    }

    private static void AddStudents(int count)
    {
        for (var index = 1; index <= count; index++)
        {
            StudentService.AddStudent(new Student
            {
                Lrn = $"9{index:00000000000}",
                Fullname = $"Preview Student {index:000}",
                SchoolYear = "2026-2027",
                Year1 = "Grade 11",
                Y1Section = "ARIES",
                RecordStatus = "Active"
            });
        }
    }
}
