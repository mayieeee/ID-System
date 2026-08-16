using System.Diagnostics;
using Microsoft.Data.Sqlite;
using OpenCvSharp;
using SchoolIdManagementSystem.Controls;
using SchoolIdManagementSystem.Models;
using SchoolIdManagementSystem.Services;
using SchoolIdManagementSystem.ViewModels;
using Xunit;
using Xunit.Abstractions;

namespace SchoolIdManagementSystem.Tests;

public sealed class ImageMemoryEfficiencyTests : IDisposable
{
    private readonly TestDatabaseFixture _fixture = new();
    private readonly ITestOutputHelper _output;

    public ImageMemoryEfficiencyTests(ITestOutputHelper output)
    {
        _output = output;
    }

    public void Dispose()
    {
        PhotoPreviewControl.DecodeObservedForTests = null;
        _fixture.Dispose();
    }

    [Theory]
    [InlineData(800, 1000)]
    [InlineData(2000, 3000)]
    [InlineData(4000, 6000)]
    public void ThumbnailDecode_LargeSourcesRemainBounded(int sourceWidth, int sourceHeight)
    {
        var source = CreateImage($"source-{sourceWidth}x{sourceHeight}.jpg", sourceWidth, sourceHeight);

        var bitmap = PhotoPreviewControl.LoadBitmapForDisplay(source, 240);

        _output.WriteLine(
            "DECODE source={0}x{1} requested_width=240 actual={2}x{3}",
            sourceWidth,
            sourceHeight,
            bitmap.PixelWidth,
            bitmap.PixelHeight);
        Assert.InRange(bitmap.PixelWidth, 1, 240);
        Assert.True(bitmap.PixelHeight < sourceHeight);
        Assert.True(bitmap.IsFrozen);
        File.Move(source, source + ".moved");
    }

    [Fact]
    public void CropEditor_LoadsFullQualitySourceAndReleasesFileHandle()
    {
        var source = CreateImage("crop-full-quality.jpg", 2000, 3000);
        StudentService.AddStudent(new Student
        {
            Lrn = "810000000001",
            Fullname = "Crop Quality Student",
            PhotoOriginalPath = source,
            RecordStatus = "Active"
        });

        var viewModel = new CropEditorViewModel("810000000001");

        Assert.NotNull(viewModel.PhotoSource);
        Assert.Equal(2000, viewModel.PhotoSource!.PixelWidth);
        Assert.Equal(3000, viewModel.PhotoSource.PixelHeight);
        _output.WriteLine("CROP source=2000x3000 actual={0}x{1}", viewModel.PhotoSource.PixelWidth, viewModel.PhotoSource.PixelHeight);
        File.Move(source, source + ".moved");
    }

    [Fact]
    public async Task MissingPreview_UsesPlaceholderPathThenLazyManagedPreviewWithoutFullUiDecode()
    {
        var source = CreateImage("missing-preview-original.jpg", 2000, 3000);
        StudentService.AddStudent(new Student
        {
            Lrn = "810000000002",
            Fullname = "Lazy Preview Student",
            PhotoOriginalPath = source,
            PhotoPreviewPath = null,
            RecordStatus = "Active"
        });
        var observations = new List<PhotoDecodeObservation>();
        PhotoPreviewControl.DecodeObservedForTests = observations.Add;

        var previewPath = await LazyPhotoPreviewService.EnsurePreviewAsync("810000000002", CancellationToken.None);

        Assert.Empty(observations);
        Assert.NotNull(previewPath);
        Assert.True(File.Exists(previewPath));
        var preview = PhotoPreviewControl.LoadBitmapForDisplay(previewPath!, 240);
        Assert.InRange(preview.PixelWidth, 1, 240);
        Assert.Equal(400, GetImageDimensions(previewPath!).Height);
        var sourceRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
        var xaml = File.ReadAllText(Path.Combine(sourceRoot, "Views", "StudentRecordsExplorerView.xaml"));
        Assert.Contains("ImagePath=\"{Binding PhotoPreviewPath}\"", xaml, StringComparison.Ordinal);
        Assert.DoesNotContain("ImagePath=\"{Binding DisplayPhotoPath}\"", xaml, StringComparison.Ordinal);
    }

    [Fact]
    public void FiveHundredStudentBoard_ExposesOnlyOneBoundedCardPage()
    {
        SeedStudents(500);
        var viewModel = OpenLargeSection();

        viewModel.ShowBoardViewCommand.Execute(null);

        Assert.Equal(500, viewModel.Students.Count);
        Assert.Equal(StudentRecordsExplorerViewModel.BoardPageSize, viewModel.BoardStudents.Count);
        Assert.Equal(9, viewModel.BoardPageCount);
        Assert.Equal("Showing 1–60 of 500 students", viewModel.BoardShowingText);
    }

    [Fact]
    public void BoardSearch_FiltersFullSectionBeforePagination()
    {
        SeedStudents(500);
        var viewModel = OpenLargeSection();

        viewModel.SearchText = "Target";

        Assert.Equal(125, viewModel.Students.Count);
        Assert.Equal(60, viewModel.BoardStudents.Count);
        Assert.Equal(3, viewModel.BoardPageCount);
        Assert.All(viewModel.BoardStudents, student => Assert.Contains("Target", student.Fullname));
        viewModel.NextBoardPageCommand.Execute(null);
        viewModel.NextBoardPageCommand.Execute(null);
        Assert.Equal(5, viewModel.BoardStudents.Count);
        Assert.Equal("Showing 121–125 of 125 students", viewModel.BoardShowingText);
    }

    [Fact]
    public void BoardPageNavigation_PreservesSelectedStudentAndSectionState()
    {
        SeedStudents(500);
        var viewModel = OpenLargeSection();
        viewModel.ShowBoardViewCommand.Execute(null);
        var selected = viewModel.BoardStudents[10];
        viewModel.OpenStudentCommand.Execute(selected);

        viewModel.NextBoardPageCommand.Execute(null);

        Assert.Equal(2, viewModel.CurrentBoardPage);
        Assert.Equal(selected.Lrn, viewModel.SelectedStudent?.Lrn);
        Assert.Equal("2026-2027", viewModel.CurrentSchoolYear);
        Assert.True(viewModel.IsBoardView);
    }

    [Theory]
    [InlineData(100)]
    [InlineData(500)]
    [InlineData(1000)]
    [InlineData(2000)]
    public void BoardPagingProfile_RecordsBoundedCardSurface(int studentCount)
    {
        SeedStudents(studentCount);
        using var process = Process.GetCurrentProcess();
        process.Refresh();
        var workingBefore = process.WorkingSet64;
        var privateBefore = process.PrivateMemorySize64;
        var handlesBefore = process.HandleCount;
        var stopwatch = Stopwatch.StartNew();

        var viewModel = OpenLargeSection();
        viewModel.ShowBoardViewCommand.Execute(null);

        stopwatch.Stop();
        process.Refresh();
        _output.WriteLine(
            "BOARD rows={0} elapsed_ms={1:F3} before_cards={2} after_cards={3} page_size={4} working_set_delta={5} private_delta={6} handle_delta={7}",
            studentCount,
            stopwatch.Elapsed.TotalMilliseconds,
            studentCount,
            viewModel.BoardStudents.Count,
            StudentRecordsExplorerViewModel.BoardPageSize,
            process.WorkingSet64 - workingBefore,
            process.PrivateMemorySize64 - privateBefore,
            process.HandleCount - handlesBefore);
        Assert.Equal(Math.Min(studentCount, StudentRecordsExplorerViewModel.BoardPageSize), viewModel.BoardStudents.Count);
    }

    private StudentRecordsExplorerViewModel OpenLargeSection()
    {
        SettingsService.SetSetting("RecentSections", null);
        var viewModel = new StudentRecordsExplorerViewModel();
        var year = viewModel.SchoolYearFolders.Single(folder => folder.SchoolYear == "2026-2027");
        viewModel.OpenSchoolYearCommand.Execute(year);
        var section = viewModel.SectionFolders.Single(folder => folder.YearLevel == "Grade 11" && folder.SectionName == "ARIES");
        viewModel.OpenSectionCommand.Execute(section);
        return viewModel;
    }

    private static void SeedStudents(int count)
    {
        using var connection = DatabaseService.CreateConnection();
        connection.Open();
        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            """
            INSERT INTO Students (Lrn, Fullname, Year1, Y1Section, SchoolYear, PhotoStatus, RecordStatus)
            VALUES (@Lrn, @Fullname, 'Grade 11', 'ARIES', '2026-2027', 'No Photo', 'Active');
            """;
        var lrn = command.Parameters.Add("@Lrn", SqliteType.Text);
        var name = command.Parameters.Add("@Fullname", SqliteType.Text);
        for (var index = 0; index < count; index++)
        {
            lrn.Value = (820000000000L + index).ToString();
            name.Value = index % 4 == 0
                ? $"Target Student {index:0000}"
                : $"Regular Student {index:0000}";
            command.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    private string CreateImage(string fileName, int width, int height)
    {
        var path = Path.Combine(_fixture.Root, fileName);
        using var image = new Mat(height, width, MatType.CV_8UC3, new Scalar(60, 120, 180));
        Assert.True(Cv2.ImWrite(path, image, [new ImageEncodingParam(ImwriteFlags.JpegQuality, 85)]));
        return path;
    }

    private static (int Width, int Height) GetImageDimensions(string path)
    {
        using var image = Cv2.ImRead(path, ImreadModes.Unchanged);
        return (image.Width, image.Height);
    }
}
