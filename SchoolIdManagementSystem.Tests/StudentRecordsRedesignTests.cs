using System.Diagnostics;
using Microsoft.Data.Sqlite;
using SchoolIdManagementSystem.Models;
using SchoolIdManagementSystem.Services;
using SchoolIdManagementSystem.ViewModels;
using Xunit;
using Xunit.Abstractions;

namespace SchoolIdManagementSystem.Tests;

public sealed class StudentRecordsRedesignTests : IDisposable
{
    private readonly TestDatabaseFixture _fixture = new();
    private readonly ITestOutputHelper _output;

    public StudentRecordsRedesignTests(ITestOutputHelper output)
    {
        _output = output;
        SettingsService.SetSetting("RecentSections", null);
        NavigationContextService.ConsumeStudentRecordsContext();
        NavigationContextService.ConsumeStudentRecordsNavigation();
    }

    public void Dispose()
    {
        StudentRecordsQueryService.QueryObservedForTests = null;
        NavigationContextService.ConsumeStudentRecordsContext();
        NavigationContextService.ConsumeStudentRecordsNavigation();
        _fixture.Dispose();
    }

    [Fact]
    public void RootSchoolYears_AreOrderedCountedAndTargeted()
    {
        SeedStudent("910000000001", "Current One", "2026-2027", "Grade 11", "A");
        SeedStudent("910000000002", "Current Two", "2026-2027", "Grade 12", "B");
        SeedStudent("910000000003", "Prior One", "2025-2026", "Grade 11", "A");
        SeedStudent("910000000004", "Archived", "2027-2028", "Grade 11", "A", recordStatus: "Archived");
        var observations = ObserveQueries();

        var viewModel = new StudentRecordsExplorerViewModel();

        Assert.True(viewModel.IsHome);
        Assert.True(viewModel.HasSchoolYears);
        Assert.Equal(["2026-2027", "2025-2026"], viewModel.SchoolYearFolders.Select(folder => folder.SchoolYear));
        Assert.Equal([2, 1], viewModel.SchoolYearFolders.Select(folder => folder.TotalStudents));
        var observation = Assert.Single(observations);
        Assert.Equal(StudentRecordsQueryKind.SchoolYears, observation.Kind);
        Assert.Equal(2, observation.RowsMaterialized);
    }

    [Fact]
    public void SchoolYearSections_AreGroupedByGradeAndDuplicateNamesRemainDistinct()
    {
        SeedStudent("920000000001", "Grade Eleven", "2026-2027", "Grade 11", "STEM A");
        SeedStudent("920000000002", "Grade Twelve", "2026-2027", "Grade 12", "STEM A");
        SeedStudent("920000000003", "Next Year", "2027-2028", "Grade 11", "STEM A");
        var viewModel = new StudentRecordsExplorerViewModel();

        OpenYear(viewModel, "2026-2027");

        Assert.True(viewModel.IsSections);
        Assert.Equal(["Grade 11", "Grade 12"], viewModel.SectionGroups.Select(group => group.YearLevel));
        Assert.All(viewModel.SectionGroups, group => Assert.Single(group.Sections));
        Assert.Equal(2, viewModel.SectionFolders.Count(section => section.SectionName == "STEM A"));
        Assert.DoesNotContain(viewModel.SectionFolders, section => section.SchoolYear == "2027-2028");
    }

    [Fact]
    public void BreadcrumbStateAndBackNavigation_RetainFullSectionIdentity()
    {
        SeedStudent("930000000001", "Breadcrumb Student", "2026-2027", "Grade 11", "STEM A");
        var observations = ObserveQueries();
        var viewModel = new StudentRecordsExplorerViewModel();

        Assert.True(viewModel.IsHome);
        OpenYear(viewModel, "2026-2027");
        var section = viewModel.SectionFolders.Single();
        viewModel.OpenSectionCommand.Execute(section);

        Assert.True(viewModel.IsStudents);
        Assert.Equal("2026-2027", viewModel.CurrentSchoolYear);
        Assert.Equal("Grade 11", viewModel.CurrentYearLevel);
        Assert.Equal("STEM A", viewModel.CurrentSectionName);

        observations.Clear();
        viewModel.BackSectionsCommand.Execute(null);
        Assert.True(viewModel.IsSections);
        Assert.Equal("2026-2027", viewModel.CurrentSchoolYear);
        var backQuery = Assert.Single(observations);
        Assert.Equal(StudentRecordsQueryKind.Sections, backQuery.Kind);

        viewModel.BackHomeCommand.Execute(null);
        Assert.True(viewModel.IsHome);
        Assert.Equal(string.Empty, viewModel.CurrentSchoolYear);
    }

    [Fact]
    public void SectionSearchAndTrackMatching_RunBeforeCardPaging()
    {
        SeedSectionStudents(125, "2026-2027", "Grade 11", "ARIES");
        SeedStudent("940999999999", "Different Section", "2026-2027", "Grade 11", "TAURUS");
        var viewModel = OpenSection("2026-2027", "Grade 11", "ARIES");

        Assert.Equal(125, viewModel.Students.Count);
        Assert.Equal(60, viewModel.BoardStudents.Count);
        Assert.Equal(3, viewModel.BoardPageCount);

        viewModel.NextBoardPageCommand.Execute(null);
        viewModel.NextBoardPageCommand.Execute(null);
        Assert.Equal(3, viewModel.CurrentBoardPage);
        viewModel.SearchText = "Special Student 0124";

        Assert.Single(viewModel.Students);
        Assert.Equal("Special Student 0124", viewModel.Students[0].Fullname);
        Assert.Equal(1, viewModel.CurrentBoardPage);
        Assert.Equal(1, viewModel.BoardPageCount);
        Assert.Equal("1 of 125 students", viewModel.StudentCountText);

        viewModel.SearchText = "STEM";
        Assert.Equal(63, viewModel.Students.Count);
        Assert.Equal(60, viewModel.BoardStudents.Count);
        Assert.Equal(2, viewModel.BoardPageCount);
    }

    [Fact]
    public void CardAndListModes_PreserveSelectionAndKeepExpectedCollectionBounds()
    {
        SeedSectionStudents(75, "2026-2027", "Grade 11", "ARIES");
        var viewModel = OpenSection("2026-2027", "Grade 11", "ARIES");
        var selected = viewModel.Students[70];
        viewModel.OpenStudentCommand.Execute(selected);

        viewModel.ShowBoardViewCommand.Execute(null);
        Assert.True(viewModel.IsBoardView);
        Assert.Equal(60, viewModel.BoardStudents.Count);
        Assert.Equal(selected.Lrn, viewModel.SelectedStudent?.Lrn);

        viewModel.ShowListViewCommand.Execute(null);
        Assert.True(viewModel.IsListView);
        Assert.Equal(75, viewModel.Students.Count);
        Assert.Equal(selected.Lrn, viewModel.SelectedStudent?.Lrn);
    }

    [Fact]
    public void DetailPanel_MapsExistingFieldsAndSupportsLongNames()
    {
        const string longName = "Alexandria Cassandra Maximiliana de la Cruz-Santos the Third and Family";
        SeedStudent(
            "950000000001",
            longName,
            "2026-2027",
            "Grade 11",
            "A VERY LONG SECTION NAME FOR RESPONSIVE VERIFICATION",
            sex: "Female",
            track: "STEM",
            photoStatus: "Needs Manual Fix",
            address: "Long Address, Cabatuan",
            birthDate: "2009-01-02",
            guardian: "Guardian Name");
        var viewModel = OpenSection("2026-2027", "Grade 11", "A VERY LONG SECTION NAME FOR RESPONSIVE VERIFICATION");

        viewModel.OpenStudentCommand.Execute(viewModel.Students.Single());

        Assert.True(viewModel.HasSelectedStudent);
        Assert.Equal(longName, viewModel.SelectedStudent!.Fullname);
        Assert.Equal("950000000001", viewModel.SelectedStudent.Lrn);
        Assert.Equal("Female", viewModel.SelectedStudent.Sex);
        Assert.Equal("STEM", viewModel.SelectedStudent.TrackCode);
        Assert.Equal("Long Address, Cabatuan", viewModel.SelectedStudent.Address);
        Assert.Equal("2009-01-02", viewModel.SelectedStudent.BirthDate);
        Assert.Equal("Guardian Name", viewModel.SelectedStudent.Guardian);
        Assert.Equal("Needs Manual Fix", viewModel.SelectedStudent.PhotoStatus);
    }

    [Fact]
    public void ValidDeepLink_OpensExactAmbiguousSectionAndUpdatesMru()
    {
        SeedStudent("960000000001", "Correct Student", "2026-2027", "Grade 12", "STEM A");
        SeedStudent("960000000002", "Other Grade", "2026-2027", "Grade 11", "STEM A");
        SeedStudent("960000000003", "Other Year", "2027-2028", "Grade 12", "STEM A");
        NavigationContextService.SaveStudentRecordsNavigation(new StudentRecordsNavigationContext
        {
            SchoolYear = " 2026-2027 ",
            YearLevel = "grade 12",
            SectionName = "stem a"
        });

        var viewModel = new StudentRecordsExplorerViewModel();

        Assert.True(viewModel.IsStudents);
        Assert.Equal("2026-2027", viewModel.CurrentSchoolYear);
        Assert.Equal("Grade 12", viewModel.CurrentYearLevel);
        Assert.Equal("STEM A", viewModel.CurrentSectionName);
        Assert.Equal("Correct Student", Assert.Single(viewModel.Students).Fullname);
        Assert.Contains("Opened Grade 12 - STEM A from the Dashboard", viewModel.StatusMessage);
        Assert.StartsWith(new SectionFolder("2026-2027", "Grade 12", "STEM A", 0).StorageKey,
            SettingsService.GetSetting("RecentSections"), StringComparison.OrdinalIgnoreCase);
        Assert.Null(NavigationContextService.PendingStudentRecordsNavigation);
    }

    [Fact]
    public void MissingDeepLink_FallsBackWithoutMaterializingStudents()
    {
        SeedStudent("970000000001", "Existing Student", "2026-2027", "Grade 11", "EXISTING");
        NavigationContextService.SaveStudentRecordsNavigation(new StudentRecordsNavigationContext
        {
            SchoolYear = "2026-2027",
            YearLevel = "Grade 11",
            SectionName = "DELETED"
        });
        var observations = ObserveQueries();

        var viewModel = new StudentRecordsExplorerViewModel();

        Assert.True(viewModel.IsSections);
        Assert.Empty(viewModel.Students);
        Assert.Contains("no longer available", viewModel.StatusMessage, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(observations, observation => observation.Kind == StudentRecordsQueryKind.SectionStudents);
    }

    [Fact]
    public void NormalAndDeepLinkedSectionOpening_ShareOneBoundedMruList()
    {
        for (var index = 0; index < 7; index++)
        {
            SeedStudent($"98000000{index:0000}", $"Student {index}", "2026-2027", "Grade 11", $"Section {index}");
        }

        var viewModel = new StudentRecordsExplorerViewModel();
        OpenYear(viewModel, "2026-2027");
        foreach (var section in viewModel.SectionFolders.Take(5))
        {
            viewModel.OpenSectionCommand.Execute(section);
            viewModel.BackSectionsCommand.Execute(null);
        }

        var deepSection = viewModel.SectionFolders[5];
        NavigationContextService.SaveStudentRecordsNavigation(new StudentRecordsNavigationContext
        {
            SchoolYear = deepSection.SchoolYear,
            YearLevel = deepSection.YearLevel,
            SectionName = deepSection.SectionName
        });
        var deepLinked = new StudentRecordsExplorerViewModel();
        var stored = (SettingsService.GetSetting("RecentSections") ?? string.Empty)
            .Split("||", StringSplitOptions.RemoveEmptyEntries);

        Assert.True(deepLinked.IsStudents);
        Assert.Equal(5, stored.Length);
        Assert.Equal(deepSection.StorageKey, stored[0]);
        Assert.Equal(stored.Length, stored.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public void EmptyAndSearchEmptyStates_AreDistinctFromLoadFailure()
    {
        var empty = new StudentRecordsExplorerViewModel();
        Assert.True(empty.IsHome);
        Assert.False(empty.HasSchoolYears);
        Assert.False(empty.HasLoadError);

        SeedStudent("990000000001", "Only Student", "2026-2027", "Grade 11", "A");
        var section = OpenSection("2026-2027", "Grade 11", "A");
        section.SearchText = "not present";
        Assert.True(section.HasNoSearchResults);
        Assert.False(section.HasEmptySection);
        Assert.False(section.HasLoadError);

        var calls = 0;
        var failed = new StudentRecordsExplorerViewModel(
            null,
            () => ++calls == 1 ? throw new SqliteException("Injected failure", 1) : [],
            _ => [],
            (_, _, _) => [],
            _ => []);
        Assert.True(failed.HasLoadError);
        Assert.False(failed.HasContent);
        failed.RetryCommand.Execute(null);
        Assert.False(failed.HasLoadError);
        Assert.False(failed.HasSchoolYears);
        Assert.Equal(2, calls);
    }

    [Fact]
    public void ViewXaml_PreservesVirtualizationPreviewBoundsAndAccessibleControls()
    {
        var sourceRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
        var xaml = File.ReadAllText(Path.Combine(sourceRoot, "Views", "StudentRecordsExplorerView.xaml"));

        Assert.Contains("VirtualizingPanel.IsVirtualizing=\"True\"", xaml, StringComparison.Ordinal);
        Assert.Contains("VirtualizingPanel.VirtualizationMode=\"Recycling\"", xaml, StringComparison.Ordinal);
        Assert.Contains("ScrollViewer.CanContentScroll=\"True\"", xaml, StringComparison.Ordinal);
        Assert.Contains("DecodePixelWidth=\"240\"", xaml, StringComparison.Ordinal);
        Assert.Contains("ImagePath=\"{Binding PhotoPreviewPath}\"", xaml, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.Name=\"Search students\"", xaml, StringComparison.Ordinal);
        Assert.Contains("Command=\"{Binding BackSectionsCommand}\"", xaml, StringComparison.Ordinal);
        Assert.DoesNotContain("Canvas", xaml, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(100)]
    [InlineData(500)]
    [InlineData(2000)]
    [InlineData(5000)]
    public void HierarchyPerformance_RemainsTargetedAndBounded(int studentCount)
    {
        SeedDistributedStudents(studentCount);
        var observations = ObserveQueries();

        var rootWatch = Stopwatch.StartNew();
        var viewModel = new StudentRecordsExplorerViewModel();
        rootWatch.Stop();
        var root = observations.ToArray();
        Assert.Single(root);
        Assert.Equal(StudentRecordsQueryKind.SchoolYears, root[0].Kind);
        observations.Clear();

        var year = viewModel.SchoolYearFolders.First();
        var yearWatch = Stopwatch.StartNew();
        viewModel.OpenSchoolYearCommand.Execute(year);
        yearWatch.Stop();
        var schoolYear = observations.ToArray();
        Assert.Single(schoolYear);
        Assert.Equal(StudentRecordsQueryKind.Sections, schoolYear[0].Kind);
        observations.Clear();

        var selectedSection = viewModel.SectionFolders.First();
        var sectionWatch = Stopwatch.StartNew();
        viewModel.OpenSectionCommand.Execute(selectedSection);
        sectionWatch.Stop();
        var section = observations.ToArray();
        Assert.Equal([StudentRecordsQueryKind.SectionStudents, StudentRecordsQueryKind.RecentSections], section.Select(item => item.Kind));
        Assert.True(viewModel.Students.Count < studentCount);
        Assert.InRange(viewModel.BoardStudents.Count, 1, StudentRecordsExplorerViewModel.BoardPageSize);
        var sectionStudents = viewModel.Students.Count;

        var searchWatch = Stopwatch.StartNew();
        viewModel.SearchText = "STEM";
        searchWatch.Stop();
        var filteredStudents = viewModel.Students.Count;
        Assert.InRange(viewModel.BoardStudents.Count, 1, StudentRecordsExplorerViewModel.BoardPageSize);

        var cardPagingWatch = Stopwatch.StartNew();
        viewModel.ShowBoardViewCommand.Execute(null);
        if (viewModel.NextBoardPageCommand.CanExecute(null))
        {
            viewModel.NextBoardPageCommand.Execute(null);
        }
        cardPagingWatch.Stop();
        Assert.InRange(viewModel.BoardStudents.Count, 1, StudentRecordsExplorerViewModel.BoardPageSize);
        var cardItems = viewModel.BoardStudents.Count;
        viewModel.ClearSearchCommand.Execute(null);

        SettingsService.SetSetting("RecentSections", null);
        NavigationContextService.SaveStudentRecordsNavigation(new StudentRecordsNavigationContext
        {
            SchoolYear = selectedSection.SchoolYear,
            YearLevel = selectedSection.YearLevel,
            SectionName = selectedSection.SectionName
        });
        observations.Clear();
        var deepWatch = Stopwatch.StartNew();
        var deepLinked = new StudentRecordsExplorerViewModel();
        deepWatch.Stop();
        var deep = observations.ToArray();

        Assert.Equal(4, deep.Length);
        Assert.Equal(
            [StudentRecordsQueryKind.SchoolYears, StudentRecordsQueryKind.Sections, StudentRecordsQueryKind.SectionStudents, StudentRecordsQueryKind.RecentSections],
            deep.Select(item => item.Kind));
        Assert.Equal(viewModel.Students.Count, deepLinked.Students.Count);
        Assert.True(rootWatch.Elapsed < TimeSpan.FromSeconds(2));
        Assert.True(yearWatch.Elapsed < TimeSpan.FromSeconds(2));
        Assert.True(sectionWatch.Elapsed < TimeSpan.FromSeconds(2));
        Assert.True(searchWatch.Elapsed < TimeSpan.FromSeconds(2));
        Assert.True(cardPagingWatch.Elapsed < TimeSpan.FromSeconds(2));
        Assert.True(deepWatch.Elapsed < TimeSpan.FromSeconds(2));

        _output.WriteLine(
            "Students={0:N0}; RootMs={1:N2}; RootQueries={2}; RootRows={3}; YearMs={4:N2}; YearQueries={5}; YearRows={6}; SectionMs={7:N2}; SectionQueries={8}; SectionStudents={9}; SearchMs={10:N2}; FilteredStudents={11}; CardPagingMs={12:N2}; CardItems={13}; DeepMs={14:N2}; DeepQueries={15}; DeepRows={16}",
            studentCount,
            rootWatch.Elapsed.TotalMilliseconds,
            root.Length,
            root.Sum(item => item.RowsMaterialized),
            yearWatch.Elapsed.TotalMilliseconds,
            schoolYear.Length,
            schoolYear.Sum(item => item.RowsMaterialized),
            sectionWatch.Elapsed.TotalMilliseconds,
            section.Length,
            sectionStudents,
            searchWatch.Elapsed.TotalMilliseconds,
            filteredStudents,
            cardPagingWatch.Elapsed.TotalMilliseconds,
            cardItems,
            deepWatch.Elapsed.TotalMilliseconds,
            deep.Length,
            deep.Sum(item => item.RowsMaterialized));
    }

    private List<StudentRecordsQueryObservation> ObserveQueries()
    {
        var observations = new List<StudentRecordsQueryObservation>();
        StudentRecordsQueryService.QueryObservedForTests = observations.Add;
        return observations;
    }

    private static void OpenYear(StudentRecordsExplorerViewModel viewModel, string schoolYear)
    {
        viewModel.OpenSchoolYearCommand.Execute(
            viewModel.SchoolYearFolders.Single(folder => folder.SchoolYear == schoolYear));
    }

    private static StudentRecordsExplorerViewModel OpenSection(string schoolYear, string yearLevel, string sectionName)
    {
        var viewModel = new StudentRecordsExplorerViewModel();
        OpenYear(viewModel, schoolYear);
        viewModel.OpenSectionCommand.Execute(viewModel.SectionFolders.Single(folder =>
            folder.YearLevel == yearLevel && folder.SectionName == sectionName));
        return viewModel;
    }

    private static void SeedSectionStudents(int count, string schoolYear, string yearLevel, string sectionName)
    {
        using var connection = DatabaseService.CreateConnection();
        connection.Open();
        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            """
            INSERT INTO Students (Lrn, Fullname, Sex, TrackCode, Year1, Y1Section, SchoolYear, PhotoStatus, RecordStatus)
            VALUES (@Lrn, @Fullname, @Sex, @Track, @YearLevel, @Section, @SchoolYear, @PhotoStatus, 'Active');
            """;
        var lrn = command.Parameters.Add("@Lrn", SqliteType.Text);
        var fullname = command.Parameters.Add("@Fullname", SqliteType.Text);
        var sex = command.Parameters.Add("@Sex", SqliteType.Text);
        var track = command.Parameters.Add("@Track", SqliteType.Text);
        command.Parameters.AddWithValue("@YearLevel", yearLevel);
        command.Parameters.AddWithValue("@Section", sectionName);
        command.Parameters.AddWithValue("@SchoolYear", schoolYear);
        var photoStatus = command.Parameters.Add("@PhotoStatus", SqliteType.Text);

        for (var index = 0; index < count; index++)
        {
            lrn.Value = $"941{index:000000000}";
            fullname.Value = $"Special Student {index:0000}";
            sex.Value = index % 2 == 0 ? "Female" : "Male";
            track.Value = index % 2 == 0 ? "STEM" : "ABM";
            photoStatus.Value = index % 3 == 0 ? "No Photo" : "Cropped";
            command.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    private static void SeedDistributedStudents(int count)
    {
        using var connection = DatabaseService.CreateConnection();
        connection.Open();
        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            """
            INSERT INTO Students (Lrn, Fullname, Sex, TrackCode, Year1, Y1Section, SchoolYear, PhotoStatus, RecordStatus)
            VALUES (@Lrn, @Fullname, @Sex, @Track, @YearLevel, @Section, @SchoolYear, @PhotoStatus, 'Active');
            """;
        var lrn = command.Parameters.Add("@Lrn", SqliteType.Text);
        var fullname = command.Parameters.Add("@Fullname", SqliteType.Text);
        var sex = command.Parameters.Add("@Sex", SqliteType.Text);
        var track = command.Parameters.Add("@Track", SqliteType.Text);
        var yearLevel = command.Parameters.Add("@YearLevel", SqliteType.Text);
        var section = command.Parameters.Add("@Section", SqliteType.Text);
        var schoolYear = command.Parameters.Add("@SchoolYear", SqliteType.Text);
        var photoStatus = command.Parameters.Add("@PhotoStatus", SqliteType.Text);

        for (var index = 0; index < count; index++)
        {
            lrn.Value = $"995{index:000000000}";
            fullname.Value = $"Generated Student {index:00000}";
            sex.Value = index % 2 == 0 ? "Female" : "Male";
            track.Value = index % 3 == 0 ? "STEM" : "ABM";
            yearLevel.Value = $"Grade {(index / 4 % 4) + 7}";
            section.Value = $"Section {(index / 16 % 5) + 1}";
            schoolYear.Value = $"202{3 + (index % 4)}-202{4 + (index % 4)}";
            photoStatus.Value = index % 2 == 0 ? "No Photo" : "Cropped";
            command.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    private static void SeedStudent(
        string lrn,
        string fullname,
        string schoolYear,
        string yearLevel,
        string section,
        string recordStatus = "Active",
        string? sex = null,
        string? track = null,
        string photoStatus = "No Photo",
        string? address = null,
        string? birthDate = null,
        string? guardian = null)
    {
        DatabaseService.ExecuteNonQuery(
            """
            INSERT INTO Students (
                Lrn, Fullname, Address, Sex, BirthDate, TrackCode, Guardian,
                Year1, Y1Section, SchoolYear, PhotoStatus, RecordStatus, CreatedAt, UpdatedAt
            )
            VALUES (
                @Lrn, @Fullname, @Address, @Sex, @BirthDate, @TrackCode, @Guardian,
                @Year1, @Y1Section, @SchoolYear, @PhotoStatus, @RecordStatus, @Now, @Now
            );
            """,
            DatabaseService.Parameter("@Lrn", lrn),
            DatabaseService.Parameter("@Fullname", fullname),
            DatabaseService.Parameter("@Address", address),
            DatabaseService.Parameter("@Sex", sex),
            DatabaseService.Parameter("@BirthDate", birthDate),
            DatabaseService.Parameter("@TrackCode", track),
            DatabaseService.Parameter("@Guardian", guardian),
            DatabaseService.Parameter("@Year1", yearLevel),
            DatabaseService.Parameter("@Y1Section", section),
            DatabaseService.Parameter("@SchoolYear", schoolYear),
            DatabaseService.Parameter("@PhotoStatus", photoStatus),
            DatabaseService.Parameter("@RecordStatus", recordStatus),
            DatabaseService.Parameter("@Now", DateTime.UtcNow.ToString("O")));
    }
}
