using System.Diagnostics;
using Microsoft.Data.Sqlite;
using SchoolIdManagementSystem.Models;
using SchoolIdManagementSystem.Services;
using SchoolIdManagementSystem.ViewModels;
using Xunit;
using Xunit.Abstractions;

namespace SchoolIdManagementSystem.Tests;

public sealed class DashboardRedesignTests : IDisposable
{
    private readonly TestDatabaseFixture _fixture = new();
    private readonly ITestOutputHelper _output;

    public DashboardRedesignTests(ITestOutputHelper output)
    {
        _output = output;
        SettingsService.SetSetting("DefaultSchoolYear", "2026-2027");
        SettingsService.SetSetting("RecentSections", null);
    }

    public void Dispose()
    {
        DashboardService.QueryObservedForTests = null;
        StudentRecordsQueryService.QueryObservedForTests = null;
        NavigationContextService.ConsumeStudentRecordsNavigation();
        _fixture.Dispose();
    }

    [Fact]
    public void Summary_UsesConfiguredSchoolYearAndExistingPhotoStatusSemantics()
    {
        SeedStudent("810000000001", "2026-2027", "Grade 7", "Alpha", "No Photo");
        SeedStudent("810000000002", "2026-2027", "Grade 7", "Alpha", "Cropped");
        SeedStudent("810000000003", "2026-2027", "Grade 8", "Beta", "Needs Manual Fix", year2: "Grade 9", section2: "Gamma");
        SeedStudent("810000000004", "2026-2027", "Grade 8", "Beta", "No Photo", recordStatus: "Archived");
        SeedStudent("810000000005", "2025-2026", "Grade 7", "Alpha", "Cropped");

        var dashboard = DashboardService.GetDashboard();

        Assert.Equal("2026-2027", dashboard.SchoolYear);
        Assert.Equal(3, dashboard.Summary.TotalStudents);
        Assert.Equal(2, dashboard.Summary.StudentsWithPhotos);
        Assert.Equal(1, dashboard.Summary.StudentsMissingPhotos);
        Assert.Equal(3, dashboard.Summary.SectionCount);
    }

    [Fact]
    public void PhotoCounts_NormalizeLegacyMissingValuesAndRemainComplementary()
    {
        SeedStudent("820000000001", "2026-2027", "Grade 7", "Alpha", null);
        SeedStudent("820000000002", "2026-2027", "Grade 7", "Alpha", string.Empty);
        SeedStudent("820000000003", "2026-2027", "Grade 7", "Alpha", "Missing Photo");
        SeedStudent("820000000004", "2026-2027", "Grade 7", "Alpha", "Manual");
        SeedStudent("820000000005", "2026-2027", "Grade 7", "Alpha", "Needs Manual Fix");

        var summary = DashboardService.GetDashboard().Summary;

        Assert.Equal(5, summary.TotalStudents);
        Assert.Equal(2, summary.StudentsWithPhotos);
        Assert.Equal(3, summary.StudentsMissingPhotos);
        Assert.Equal(summary.TotalStudents, summary.StudentsWithPhotos + summary.StudentsMissingPhotos);
    }

    [Fact]
    public void RecentSections_AreBoundedOrderedAndUseExistingMembershipProjection()
    {
        var requested = new List<SectionFolder>();
        for (var index = 0; index < 7; index++)
        {
            var section = new SectionFolder("2026-2027", $"Grade {index + 7}", $"Section {index + 1}", 0);
            requested.Add(section);
            SeedStudent($"83000000{index + 1:0000}", section.SchoolYear, section.YearLevel, section.SectionName, "Cropped");
        }

        SettingsService.SetSetting("RecentSections", string.Join("||", requested.Select(section => section.StorageKey)));
        var observations = new List<StudentRecordsQueryObservation>();
        StudentRecordsQueryService.QueryObservedForTests = observations.Add;

        var dashboard = DashboardService.GetDashboard();

        Assert.Equal(5, dashboard.RecentSections.Count);
        Assert.Equal(requested.Take(5).Select(section => section.StorageKey), dashboard.RecentSections.Select(section => section.StorageKey));
        Assert.All(dashboard.RecentSections, section => Assert.Equal(1, section.TotalStudents));
        var observation = Assert.Single(observations);
        Assert.Equal(StudentRecordsQueryKind.RecentSections, observation.Kind);
        Assert.Equal(5, observation.RowsMaterialized);
    }

    [Fact]
    public void RecentActivity_IsBoundedAndMapsOnlyOperatorFacingEvents()
    {
        for (var index = 0; index < 7; index++)
        {
            AuditLogService.Record(
                "SettingsChanged",
                "Settings",
                AuditLogService.ResultSuccess,
                $"Settings update {index + 1}.");
        }

        AuditLogService.Record("LoginSuccess", "Security", AuditLogService.ResultSuccess, "Login succeeded.");

        var dashboard = DashboardService.GetDashboard();

        Assert.Equal(5, dashboard.RecentActivities.Count);
        Assert.All(dashboard.RecentActivities, activity => Assert.Equal("Settings updated", activity.Title));
        Assert.All(dashboard.RecentActivities, activity => Assert.Equal(AuditLogService.ResultSuccess, activity.Result));
    }

    [Fact]
    public void QuickActions_UseExistingNavigationDestinations()
    {
        var destinations = new List<string>();
        var viewModel = new DashboardViewModel(destinations.Add, EmptySnapshot);

        foreach (var action in viewModel.ModuleCards)
        {
            viewModel.OpenModuleCommand.Execute(action.Key);
        }

        Assert.Equal(["import", "students", "photos", "printing"], destinations);

        var section = new SectionFolder("2026-2027", "Grade 7", "Alpha", 12);
        viewModel.OpenRecentSectionCommand.Execute(section);
        Assert.Equal("students", destinations[^1]);
        var context = NavigationContextService.ConsumeStudentRecordsNavigation();
        Assert.NotNull(context);
        Assert.Equal((section.SchoolYear, section.YearLevel, section.SectionName),
            (context!.SchoolYear, context.YearLevel, context.SectionName));
    }

    [Fact]
    public void EmptyDashboard_ShowsZeroMetricsAndIntentionalEmptyStates()
    {
        var viewModel = new DashboardViewModel(_ => { });

        Assert.False(viewModel.HasLoadError);
        Assert.True(viewModel.HasNoStudents);
        Assert.False(viewModel.HasRecentSections);
        Assert.NotEmpty(viewModel.SummaryCards);
        Assert.All(viewModel.SummaryCards, card => Assert.Equal("0", card.Value));
    }

    [Fact]
    public void FailedLoad_IsNotPresentedAsValidZeroDataAndCanBeRetried()
    {
        var calls = 0;
        var viewModel = new DashboardViewModel(
            _ => { },
            () =>
            {
                calls++;
                throw new InvalidOperationException("Injected dashboard failure.");
            });

        Assert.True(viewModel.HasLoadError);
        Assert.False(viewModel.HasDashboardData);
        Assert.Empty(viewModel.SummaryCards);
        Assert.Contains("could not be loaded", viewModel.LoadErrorMessage, StringComparison.OrdinalIgnoreCase);

        viewModel.RefreshCommand.Execute(null);
        Assert.Equal(2, calls);
        Assert.True(viewModel.HasLoadError);
    }

    [Theory]
    [InlineData(100)]
    [InlineData(500)]
    [InlineData(2000)]
    [InlineData(5000)]
    public void FixtureLoads_AreTargetedBoundedAndCorrect(int studentCount)
    {
        SeedStudents(studentCount);
        var recent = Enumerable.Range(0, 5)
            .Select(index => new SectionFolder("2026-2027", $"Grade {(index % 4) + 7}", $"Section {index + 1}", 0))
            .ToArray();
        SettingsService.SetSetting("RecentSections", string.Join("||", recent.Select(section => section.StorageKey)));
        for (var index = 0; index < 8; index++)
        {
            AuditLogService.Record("SettingsChanged", "Settings", AuditLogService.ResultSuccess, $"Fixture activity {index + 1}.");
        }

        DashboardQueryObservation? observation = null;
        DashboardService.QueryObservedForTests = current => observation = current;
        ForceCollection();
        using var process = Process.GetCurrentProcess();
        var workingSetBefore = process.WorkingSet64;
        var privateBefore = process.PrivateMemorySize64;
        var handlesBefore = process.HandleCount;
        var watch = Stopwatch.StartNew();

        var dashboard = DashboardService.GetDashboard();

        watch.Stop();
        process.Refresh();
        Assert.NotNull(observation);
        Assert.Equal(studentCount, dashboard.Summary.TotalStudents);
        Assert.Equal(studentCount / 2, dashboard.Summary.StudentsWithPhotos);
        Assert.Equal(studentCount - (studentCount / 2), dashboard.Summary.StudentsMissingPhotos);
        Assert.Equal(20, dashboard.Summary.SectionCount);
        Assert.Equal(4, dashboard.QueryCount);
        Assert.InRange(dashboard.ProjectionRowsMaterialized, 1, 20);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(2), $"Dashboard took {watch.Elapsed.TotalMilliseconds:N1} ms.");
        Assert.Equal(dashboard.QueryCount, observation!.QueryCount);
        Assert.Equal(dashboard.ProjectionRowsMaterialized, observation.RowsMaterialized);
        Assert.True(observation.RowsMaterialized < studentCount || studentCount == 100);

        _output.WriteLine(
            "Students={0:N0}; ElapsedMs={1:N2}; Queries={2}; ProjectionRows={3}; WorkingSetDelta={4:N0}; PrivateDelta={5:N0}; HandleDelta={6}",
            studentCount,
            watch.Elapsed.TotalMilliseconds,
            dashboard.QueryCount,
            dashboard.ProjectionRowsMaterialized,
            process.WorkingSet64 - workingSetBefore,
            process.PrivateMemorySize64 - privateBefore,
            process.HandleCount - handlesBefore);
    }

    private static DashboardSnapshot EmptySnapshot()
    {
        return new DashboardSnapshot
        {
            SchoolYear = "2026-2027",
            BackupStatusMessage = "No backup recorded."
        };
    }

    private static void SeedStudent(
        string lrn,
        string schoolYear,
        string year1,
        string section1,
        string? photoStatus,
        string recordStatus = "Active",
        string? year2 = null,
        string? section2 = null)
    {
        DatabaseService.ExecuteNonQuery(
            """
            INSERT INTO Students (
                Lrn, Fullname, SchoolYear, Year1, Y1Section, Year2, Y2Section,
                PhotoStatus, RecordStatus, CreatedAt, UpdatedAt
            )
            VALUES (
                @Lrn, @Fullname, @SchoolYear, @Year1, @Y1Section, @Year2, @Y2Section,
                @PhotoStatus, @RecordStatus, @Now, @Now
            );
            """,
            DatabaseService.Parameter("@Lrn", lrn),
            DatabaseService.Parameter("@Fullname", $"Student {lrn}"),
            DatabaseService.Parameter("@SchoolYear", schoolYear),
            DatabaseService.Parameter("@Year1", year1),
            DatabaseService.Parameter("@Y1Section", section1),
            DatabaseService.Parameter("@Year2", year2),
            DatabaseService.Parameter("@Y2Section", section2),
            DatabaseService.Parameter("@PhotoStatus", photoStatus),
            DatabaseService.Parameter("@RecordStatus", recordStatus),
            DatabaseService.Parameter("@Now", DateTime.UtcNow.ToString("O")));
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
            INSERT INTO Students (
                Lrn, Fullname, SchoolYear, Year1, Y1Section, PhotoStatus, RecordStatus, CreatedAt, UpdatedAt
            )
            VALUES (
                @Lrn, @Fullname, '2026-2027', @Year1, @Y1Section, @PhotoStatus, 'Active', @Now, @Now
            );
            """;
        var lrn = command.Parameters.Add("@Lrn", SqliteType.Text);
        var fullname = command.Parameters.Add("@Fullname", SqliteType.Text);
        var year = command.Parameters.Add("@Year1", SqliteType.Text);
        var section = command.Parameters.Add("@Y1Section", SqliteType.Text);
        var photoStatus = command.Parameters.Add("@PhotoStatus", SqliteType.Text);
        var now = command.Parameters.Add("@Now", SqliteType.Text);
        now.Value = DateTime.UtcNow.ToString("O");

        for (var index = 0; index < count; index++)
        {
            lrn.Value = $"84{index:0000000000}";
            fullname.Value = $"Generated Student {index + 1:N0}";
            year.Value = $"Grade {(index % 4) + 7}";
            section.Value = $"Section {(index % 5) + 1}";
            photoStatus.Value = index % 2 == 0 ? "No Photo" : "Cropped";
            command.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    private static void ForceCollection()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
    }
}
