using System.Diagnostics;
using Microsoft.Data.Sqlite;
using SchoolIdManagementSystem.Helpers;
using SchoolIdManagementSystem.Models;
using SchoolIdManagementSystem.Services;
using SchoolIdManagementSystem.ViewModels;
using Xunit;
using Xunit.Abstractions;

namespace SchoolIdManagementSystem.Tests;

public sealed class StudentRecordsQueryOptimizationTests : IDisposable
{
    private readonly TestDatabaseFixture _fixture = new();
    private readonly ITestOutputHelper _output;

    public StudentRecordsQueryOptimizationTests(ITestOutputHelper output)
    {
        _output = output;
    }

    public void Dispose()
    {
        StudentRecordsQueryService.QueryObservedForTests = null;
        _fixture.Dispose();
    }

    [Fact]
    public void TargetedQueries_MatchLegacyFolderAndMembershipSemantics()
    {
        SeedGoldenStudents();
        var allStudents = StudentService.GetAllStudents();

        AssertSchoolYearsEqual(LegacySchoolYears(allStudents), StudentService.GetSchoolYearFolders());
        foreach (var schoolYear in LegacySchoolYears(allStudents))
        {
            AssertSectionsEqual(
                LegacySections(allStudents, schoolYear.SchoolYear),
                StudentService.GetSectionFolders(schoolYear.SchoolYear));
        }

        foreach (var section in LegacySections(allStudents, "2025-2026"))
        {
            Assert.Equal(
                LegacyStudents(allStudents, section).Select(student => student.Lrn),
                StudentService.GetStudentsBySection(section.SchoolYear, section.YearLevel, section.SectionName)
                    .Select(student => student.Lrn));
        }
    }

    [Fact]
    public void SameSectionName_RemainsSeparateAcrossSchoolYearsAndYearLevels()
    {
        SeedGoldenStudents();

        var current = StudentService.GetSectionFolders("2025-2026");
        var prior = StudentService.GetSectionFolders("2024-2025");

        Assert.Contains(current, section => section.YearLevel == "Grade 7" && string.Equals(section.SectionName, "Alpha", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(current, section => section.YearLevel == "Grade 8" && section.SectionName == "Alpha");
        Assert.Contains(prior, section => section.YearLevel == "Grade 7" && string.Equals(section.SectionName, "Alpha", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(2, current.Count(section => string.Equals(section.SectionName, "Alpha", StringComparison.OrdinalIgnoreCase)));
    }

    [Fact]
    public void HistoricalYear1ThroughYear4Memberships_AreAllIncluded()
    {
        SeedGoldenStudents();

        Assert.Equal(["100000000003", "100000000007"], Lrns("2025-2026", "Grade 8", "Beta"));
        Assert.Equal(["100000000004"], Lrns("2025-2026", "Grade 9", "Gamma"));
        Assert.Equal(["100000000005"], Lrns("2025-2026", "Grade 10", "Delta"));

        var duplicatedMembership = StudentService.GetSectionFolders("2025-2026")
            .Single(section => section.YearLevel == "Grade 8" && section.SectionName == "Beta");
        Assert.Equal(3, duplicatedMembership.TotalStudents);
    }

    [Fact]
    public void EmptyInputsAndEmptyDatabase_AreSafe()
    {
        Assert.Empty(StudentService.GetSchoolYearFolders());
        Assert.Empty(StudentService.GetSectionFolders(string.Empty));
        Assert.Empty(StudentService.GetStudentsBySection("2025-2026", "Grade 7", string.Empty));
        Assert.Empty(StudentService.GetRecentSectionFolders([]));
    }

    [Fact]
    public void RecentSections_PreserveStoredOrderIgnoreMissingAndUseOneBoundedQuery()
    {
        SeedGoldenStudents();
        var requested = new[]
        {
            new SectionFolder("2025-2026", "Grade 9", "Gamma", 0),
            new SectionFolder("2025-2026", "Grade 7", "Alpha", 0),
            new SectionFolder("missing", "Grade 7", "None", 0),
            new SectionFolder("2024-2025", "Grade 7", "Alpha", 0)
        };
        var observations = new List<StudentRecordsQueryObservation>();
        StudentRecordsQueryService.QueryObservedForTests = observations.Add;

        var actual = StudentService.GetRecentSectionFolders(requested);
        var expected = LegacyRecent(StudentService.GetAllStudents(), requested);

        AssertSectionsEqual(expected, actual);
        var observation = Assert.Single(observations);
        Assert.Equal(StudentRecordsQueryKind.RecentSections, observation.Kind);
        Assert.Equal(3, observation.RowsMaterialized);
    }

    [Fact]
    public void ExplorerSearch_RemainsInMemoryAndMatchesAllSupportedFields()
    {
        SeedGoldenStudents();
        SettingsService.SetSetting("RecentSections", null);
        var viewModel = new StudentRecordsExplorerViewModel();
        var schoolYear = viewModel.SchoolYearFolders.Single(folder => folder.SchoolYear == "2025-2026");
        viewModel.OpenSchoolYearCommand.Execute(schoolYear);
        var section = viewModel.SectionFolders.Single(folder =>
            folder.YearLevel == "Grade 7" &&
            string.Equals(folder.SectionName, "Alpha", StringComparison.OrdinalIgnoreCase));
        viewModel.OpenSectionCommand.Execute(section);

        AssertSearch(viewModel, "santos", "100000000001");
        AssertSearch(viewModel, "000000002", "100000000002");
        AssertSearch(viewModel, "female", "100000000001");
        AssertSearch(viewModel, "stem", "100000000001");
        AssertSearch(viewModel, "needs manual", "100000000002");
    }

    [Fact]
    public void EditedStudent_IsImmediatelyReflectedInTargetedFoldersAndMembership()
    {
        SeedGoldenStudents();
        var student = StudentService.GetStudentByLrn("100000000001")!;
        student.SchoolYear = "2026-2027";
        student.Year1 = "Grade 8";
        student.Y1Section = "Orchid";

        StudentService.UpdateStudent(student);

        Assert.DoesNotContain(StudentService.GetStudentsBySection("2025-2026", "Grade 7", "Alpha"), item => item.Lrn == student.Lrn);
        Assert.Contains(StudentService.GetStudentsBySection("2026-2027", "Grade 8", "Orchid"), item => item.Lrn == student.Lrn);
        Assert.Contains(StudentService.GetSchoolYearFolders(), folder => folder.SchoolYear == "2026-2027" && folder.TotalStudents == 1);
    }

    [Fact]
    public void StandardRecordsNavigation_ExecutesFourBoundedDataQueries()
    {
        SeedGoldenStudents();
        var requested = new[] { new SectionFolder("2025-2026", "Grade 7", "Alpha", 0) };
        var observations = new List<StudentRecordsQueryObservation>();
        StudentRecordsQueryService.QueryObservedForTests = observations.Add;

        StudentService.GetSchoolYearFolders();
        StudentService.GetSectionFolders("2025-2026");
        StudentService.GetStudentsBySection("2025-2026", "Grade 7", "Alpha");
        StudentService.GetRecentSectionFolders(requested);

        Assert.Equal(
            [StudentRecordsQueryKind.SchoolYears, StudentRecordsQueryKind.Sections, StudentRecordsQueryKind.SectionStudents, StudentRecordsQueryKind.RecentSections],
            observations.Select(observation => observation.Kind));
        Assert.Equal(4, observations.Count);
        Assert.True(observations.Sum(observation => observation.RowsMaterialized) < StudentService.GetAllStudents().Count * 2);
    }

    [Fact]
    public void QueryPlans_AreCapturedAndReferenceStudentsTable()
    {
        SeedGoldenStudents();
        var schoolYears = StudentRecordsQueryService.ExplainSchoolYearPlan();
        var sections = StudentRecordsQueryService.ExplainSectionSummaryPlan("2025-2026");
        var students = StudentRecordsQueryService.ExplainSectionStudentsPlan("2025-2026", "Grade 7", "Alpha");
        var recent = StudentRecordsQueryService.ExplainRecentSectionsPlan(
            [new SectionFolder("2025-2026", "Grade 7", "Alpha", 0)]);

        WritePlan("School years", schoolYears);
        WritePlan("Sections", sections);
        WritePlan("Section students", students);
        WritePlan("Recent sections", recent);
        Assert.Contains(schoolYears, line => line.Contains("Students", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(sections, line => line.Contains("Students", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(students, line => line.Contains("Students", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(recent, line => line.Contains("Students", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData(100)]
    [InlineData(500)]
    [InlineData(2000)]
    [InlineData(5000)]
    public void ScalingProfile_RecordsLegacyAndTargetedCosts(int studentCount)
    {
        SeedScaleStudents(studentCount);
        var requested = new[]
        {
            new SectionFolder("2025-2026", "Grade 7", "Alpha", 0),
            new SectionFolder("2024-2025", "Grade 8", "Beta", 0),
            new SectionFolder("2023-2024", "Grade 9", "Gamma", 0)
        };
        var schoolYears = LegacySchoolYears(StudentService.GetAllStudents());

        var legacyInitial = Measure(() => LegacySchoolYears(StudentService.GetAllStudents()));
        var targetedInitial = MeasureObserved(() => StudentService.GetSchoolYearFolders());
        WritePerformance("initial", studentCount, legacyInitial, 1, studentCount, targetedInitial);

        var legacySchoolYear = Measure(() => LegacySections(StudentService.GetAllStudents(), "2025-2026"));
        var targetedSchoolYear = MeasureObserved(() => StudentService.GetSectionFolders("2025-2026"));
        WritePerformance("school_year", studentCount, legacySchoolYear, 1, studentCount, targetedSchoolYear);

        var legacySection = Measure(() => LegacyStudents(StudentService.GetAllStudents(), requested[0]));
        var targetedSection = MeasureObserved(() => StudentService.GetStudentsBySection("2025-2026", "Grade 7", "Alpha"));
        WritePerformance("section", studentCount, legacySection, 1, studentCount, targetedSection);

        var legacyRecent = Measure(() => LegacyRecentByRepeatedFullLoads(schoolYears, requested));
        var targetedRecent = MeasureObserved(() => StudentService.GetRecentSectionFolders(requested));
        WritePerformance("recent", studentCount, legacyRecent, schoolYears.Count, studentCount * schoolYears.Count, targetedRecent);

        var legacyRows = studentCount * (3 + schoolYears.Count);
        var targetedRows = targetedInitial.RowsMaterialized + targetedSchoolYear.RowsMaterialized +
                           targetedSection.RowsMaterialized + targetedRecent.RowsMaterialized;
        var legacyAllocated = legacyInitial.AllocatedBytes + legacySchoolYear.AllocatedBytes +
                              legacySection.AllocatedBytes + legacyRecent.AllocatedBytes;
        var targetedAllocated = targetedInitial.Measurement.AllocatedBytes + targetedSchoolYear.Measurement.AllocatedBytes +
                                targetedSection.Measurement.AllocatedBytes + targetedRecent.Measurement.AllocatedBytes;
        Assert.Equal(4, targetedInitial.QueryCount + targetedSchoolYear.QueryCount + targetedSection.QueryCount + targetedRecent.QueryCount);
        Assert.True(targetedRows < legacyRows);
        Assert.True(targetedAllocated < legacyAllocated);
    }

    private static void AssertSearch(StudentRecordsExplorerViewModel viewModel, string text, params string[] expectedLrns)
    {
        viewModel.SearchText = text;
        Assert.Equal(expectedLrns, viewModel.Students.Select(student => student.Lrn));
    }

    private static void AssertSchoolYearsEqual(IEnumerable<SchoolYearFolder> expected, IEnumerable<SchoolYearFolder> actual)
    {
        Assert.Equal(
            expected.Select(folder => (folder.SchoolYear, folder.TotalStudents)),
            actual.Select(folder => (folder.SchoolYear, folder.TotalStudents)));
    }

    private static void AssertSectionsEqual(IEnumerable<SectionFolder> expected, IEnumerable<SectionFolder> actual)
    {
        Assert.Equal(
            expected.Select(folder => (folder.SchoolYear, folder.YearLevel, folder.SectionName, folder.TotalStudents)),
            actual.Select(folder => (folder.SchoolYear, folder.YearLevel, folder.SectionName, folder.TotalStudents)));
    }

    private static List<SchoolYearFolder> LegacySchoolYears(IReadOnlyCollection<Student> students)
    {
        return students
            .Where(student => !string.Equals(student.RecordStatus, "Archived", StringComparison.OrdinalIgnoreCase))
            .Where(student => !string.IsNullOrWhiteSpace(student.SchoolYear))
            .GroupBy(student => student.SchoolYear!.Trim())
            .Select(group => new SchoolYearFolder(group.Key, group.Count()))
            .OrderByDescending(folder => folder.SchoolYear)
            .ToList();
    }

    private static List<SectionFolder> LegacySections(IReadOnlyCollection<Student> students, string schoolYear)
    {
        var sections = new Dictionary<string, LegacySectionCount>(StringComparer.OrdinalIgnoreCase);
        foreach (var student in LegacyActiveForSchoolYear(students, schoolYear))
        {
            AddLegacySection(sections, schoolYear, student.Year1, student.Y1Section);
            AddLegacySection(sections, schoolYear, student.Year2, student.Y2Section);
            AddLegacySection(sections, schoolYear, student.Year3, student.Y3Section);
            AddLegacySection(sections, schoolYear, student.Year4, student.Y4Section);
        }

        return sections.Values
            .Select(section => new SectionFolder(section.SchoolYear, section.YearLevel, section.SectionName, section.TotalStudents))
            .OrderBy(section => section.YearLevel)
            .ThenBy(section => section.SectionName)
            .ToList();
    }

    private static List<Student> LegacyStudents(IReadOnlyCollection<Student> students, SectionFolder section)
    {
        return LegacyActiveForSchoolYear(students, section.SchoolYear)
            .Where(student =>
                LegacyMatches(student.Year1, student.Y1Section, section) ||
                LegacyMatches(student.Year2, student.Y2Section, section) ||
                LegacyMatches(student.Year3, student.Y3Section, section) ||
                LegacyMatches(student.Year4, student.Y4Section, section))
            .OrderBy(student => StudentNameSorter.SortKey(student.Fullname))
            .ThenBy(student => student.Fullname)
            .ToList();
    }

    private static List<SectionFolder> LegacyRecent(IReadOnlyCollection<Student> students, IReadOnlyList<SectionFolder> requested)
    {
        var allSections = LegacySchoolYears(students)
            .SelectMany(folder => LegacySections(students, folder.SchoolYear))
            .ToList();
        return requested
            .Select(recent => allSections.FirstOrDefault(section => SameSection(section, recent)))
            .Where(section => section is not null)
            .Cast<SectionFolder>()
            .ToList();
    }

    private static void LegacyRecentByRepeatedFullLoads(IReadOnlyList<SchoolYearFolder> schoolYears, IReadOnlyList<SectionFolder> requested)
    {
        var allSections = schoolYears
            .SelectMany(folder => LegacySections(StudentService.GetAllStudents(), folder.SchoolYear))
            .ToList();
        _ = requested
            .Select(recent => allSections.FirstOrDefault(section => SameSection(section, recent)))
            .Where(section => section is not null)
            .ToList();
    }

    private static IEnumerable<Student> LegacyActiveForSchoolYear(IEnumerable<Student> students, string schoolYear)
    {
        return students
            .Where(student => !string.Equals(student.RecordStatus, "Archived", StringComparison.OrdinalIgnoreCase))
            .Where(student => string.Equals(student.SchoolYear?.Trim(), schoolYear.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    private static bool LegacyMatches(string? yearLevel, string? sectionName, SectionFolder section)
    {
        return string.Equals(yearLevel?.Trim() ?? string.Empty, section.YearLevel.Trim(), StringComparison.OrdinalIgnoreCase) &&
               string.Equals(sectionName?.Trim() ?? string.Empty, section.SectionName.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    private static bool SameSection(SectionFolder left, SectionFolder right)
    {
        return string.Equals(left.SchoolYear, right.SchoolYear, StringComparison.OrdinalIgnoreCase) &&
               string.Equals(left.YearLevel, right.YearLevel, StringComparison.OrdinalIgnoreCase) &&
               string.Equals(left.SectionName, right.SectionName, StringComparison.OrdinalIgnoreCase);
    }

    private static void AddLegacySection(
        IDictionary<string, LegacySectionCount> sections,
        string schoolYear,
        string? yearLevel,
        string? sectionName)
    {
        if (string.IsNullOrWhiteSpace(sectionName))
        {
            return;
        }

        var cleanYear = yearLevel?.Trim() ?? string.Empty;
        var cleanSection = sectionName.Trim();
        var key = $"{cleanYear}\t{cleanSection}";
        if (!sections.TryGetValue(key, out var count))
        {
            count = new LegacySectionCount(schoolYear, cleanYear, cleanSection);
            sections[key] = count;
        }

        count.TotalStudents++;
    }

    private IEnumerable<string> Lrns(string schoolYear, string yearLevel, string sectionName)
    {
        return StudentService.GetStudentsBySection(schoolYear, yearLevel, sectionName).Select(student => student.Lrn);
    }

    private void SeedGoldenStudents()
    {
        var students = new[]
        {
            Student("100000000001", "Santos, Ana", "2025-2026", "Grade 7", "Alpha", sex: "Female", track: "STEM"),
            Student("100000000002", "Reyes, Ben", "2025-2026", " Grade 7 ", " alpha ", sex: "Male", photoStatus: "Needs Manual Fix"),
            Student("100000000003", "Cruz, Cara", "2025-2026", year2: "Grade 8", y2Section: "Beta"),
            Student("100000000004", "Diaz, Dan", "2025-2026", year3: "Grade 9", y3Section: "Gamma"),
            Student("100000000005", "Evans, Elle", "2025-2026", year4: "Grade 10", y4Section: "Delta"),
            Student("100000000006", "Flores, Finn", "2025-2026", "Grade 8", "Alpha"),
            Student("100000000007", "Garcia, Gia", "2025-2026", "Grade 8", "Beta", year2: "Grade 8", y2Section: "Beta"),
            Student("100000000008", "Hill, Hugo", "2024-2025", "Grade 7", "Alpha"),
            Student("100000000009", "Ibarra, Iris", " 2024-2025 ", year3: "Grade 9", y3Section: "Old Gamma"),
            Student("100000000010", "Jones, Jai", "2025-2026", "Grade 7", "Alpha", status: "Archived"),
            Student("100000000011", "King, Kai", "2025-2026", "Grade 7", "Alpha", status: "archived"),
            Student("100000000012", "Lim, Lia", " ", "Grade 7", "Alpha"),
            Student("100000000013", "Mora, Max", "2025-2026", "Grade 7", "  ")
        };
        BulkInsert(students);
    }

    private void SeedScaleStudents(int count)
    {
        var years = new[] { "2025-2026", "2024-2025", "2023-2024", "2022-2023" };
        var levels = new[] { "Grade 7", "Grade 8", "Grade 9", "Grade 10" };
        var sections = new[] { "Alpha", "Beta", "Gamma", "Delta" };
        var students = Enumerable.Range(0, count).Select(index =>
        {
            var yearIndex = index % years.Length;
            var student = Student(
                (900000000000L + index).ToString(),
                $"Surname {index:D5}, Student",
                years[yearIndex],
                levels[yearIndex],
                sections[yearIndex],
                sex: index % 2 == 0 ? "Female" : "Male",
                track: index % 3 == 0 ? "STEM" : "HUMSS");
            if (index % 10 == 0)
            {
                student.Year2 = "Grade 8";
                student.Y2Section = "Beta";
            }

            return student;
        });
        BulkInsert(students);
    }

    private static Student Student(
        string lrn,
        string name,
        string? schoolYear,
        string? year1 = null,
        string? y1Section = null,
        string? year2 = null,
        string? y2Section = null,
        string? year3 = null,
        string? y3Section = null,
        string? year4 = null,
        string? y4Section = null,
        string status = "Active",
        string? sex = null,
        string? track = null,
        string photoStatus = "No Photo")
    {
        return new Student
        {
            Lrn = lrn,
            Fullname = name,
            SchoolYear = schoolYear,
            Year1 = year1,
            Y1Section = y1Section,
            Year2 = year2,
            Y2Section = y2Section,
            Year3 = year3,
            Y3Section = y3Section,
            Year4 = year4,
            Y4Section = y4Section,
            RecordStatus = status,
            Sex = sex,
            TrackCode = track,
            PhotoStatus = photoStatus
        };
    }

    private static void BulkInsert(IEnumerable<Student> students)
    {
        using var connection = DatabaseService.CreateConnection();
        connection.Open();
        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            """
            INSERT INTO Students (
                Lrn, Fullname, Sex, TrackCode, Year1, Y1Section, Year2, Y2Section,
                Year3, Y3Section, Year4, Y4Section, SchoolYear, PhotoStatus, RecordStatus
            ) VALUES (
                @Lrn, @Fullname, @Sex, @TrackCode, @Year1, @Y1Section, @Year2, @Y2Section,
                @Year3, @Y3Section, @Year4, @Y4Section, @SchoolYear, @PhotoStatus, @RecordStatus
            );
            """;
        var parameters = new Dictionary<string, SqliteParameter>();
        foreach (var name in new[]
                 {
                     "Lrn", "Fullname", "Sex", "TrackCode", "Year1", "Y1Section", "Year2", "Y2Section",
                     "Year3", "Y3Section", "Year4", "Y4Section", "SchoolYear", "PhotoStatus", "RecordStatus"
                 })
        {
            var parameter = command.CreateParameter();
            parameter.ParameterName = "@" + name;
            command.Parameters.Add(parameter);
            parameters[name] = parameter;
        }

        foreach (var student in students)
        {
            parameters["Lrn"].Value = student.Lrn;
            parameters["Fullname"].Value = student.Fullname;
            parameters["Sex"].Value = DbValue(student.Sex);
            parameters["TrackCode"].Value = DbValue(student.TrackCode);
            parameters["Year1"].Value = DbValue(student.Year1);
            parameters["Y1Section"].Value = DbValue(student.Y1Section);
            parameters["Year2"].Value = DbValue(student.Year2);
            parameters["Y2Section"].Value = DbValue(student.Y2Section);
            parameters["Year3"].Value = DbValue(student.Year3);
            parameters["Y3Section"].Value = DbValue(student.Y3Section);
            parameters["Year4"].Value = DbValue(student.Year4);
            parameters["Y4Section"].Value = DbValue(student.Y4Section);
            parameters["SchoolYear"].Value = DbValue(student.SchoolYear);
            parameters["PhotoStatus"].Value = student.PhotoStatus;
            parameters["RecordStatus"].Value = student.RecordStatus;
            command.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    private static object DbValue(string? value) => value is null ? DBNull.Value : value;

    private static Measurement Measure(Action action)
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        var process = Process.GetCurrentProcess();
        process.Refresh();
        var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        var workingSetBefore = process.WorkingSet64;
        var privateBefore = process.PrivateMemorySize64;
        var handlesBefore = process.HandleCount;
        var stopwatch = Stopwatch.StartNew();
        action();
        stopwatch.Stop();
        process.Refresh();
        return new Measurement(
            stopwatch.Elapsed,
            GC.GetAllocatedBytesForCurrentThread() - allocatedBefore,
            process.WorkingSet64 - workingSetBefore,
            process.PrivateMemorySize64 - privateBefore,
            process.HandleCount - handlesBefore);
    }

    private static ObservedMeasurement MeasureObserved(Action action)
    {
        var observations = new List<StudentRecordsQueryObservation>();
        StudentRecordsQueryService.QueryObservedForTests = observations.Add;
        try
        {
            var measurement = Measure(action);
            return new ObservedMeasurement(
                measurement,
                observations.Count,
                observations.Sum(observation => observation.RowsMaterialized));
        }
        finally
        {
            StudentRecordsQueryService.QueryObservedForTests = null;
        }
    }

    private void WritePerformance(
        string stage,
        int fixtureRows,
        Measurement legacy,
        int legacyQueries,
        int legacyRows,
        ObservedMeasurement targeted)
    {
        _output.WriteLine(
            "PERF stage={0} rows={1} legacy_ms={2:F3} targeted_ms={3:F3} legacy_queries={4} targeted_queries={5} legacy_materialized={6} targeted_materialized={7} legacy_alloc_bytes={8} targeted_alloc_bytes={9} legacy_working_set_delta={10} targeted_working_set_delta={11} legacy_private_delta={12} targeted_private_delta={13} legacy_handle_delta={14} targeted_handle_delta={15}",
            stage,
            fixtureRows,
            legacy.Elapsed.TotalMilliseconds,
            targeted.Measurement.Elapsed.TotalMilliseconds,
            legacyQueries,
            targeted.QueryCount,
            legacyRows,
            targeted.RowsMaterialized,
            legacy.AllocatedBytes,
            targeted.Measurement.AllocatedBytes,
            legacy.WorkingSetDelta,
            targeted.Measurement.WorkingSetDelta,
            legacy.PrivateMemoryDelta,
            targeted.Measurement.PrivateMemoryDelta,
            legacy.HandleDelta,
            targeted.Measurement.HandleDelta);
    }

    private void WritePlan(string name, IEnumerable<string> lines)
    {
        foreach (var line in lines)
        {
            _output.WriteLine("PLAN {0}: {1}", name, line);
        }
    }

    private sealed class LegacySectionCount(string schoolYear, string yearLevel, string sectionName)
    {
        public string SchoolYear { get; } = schoolYear;
        public string YearLevel { get; } = yearLevel;
        public string SectionName { get; } = sectionName;
        public int TotalStudents { get; set; }
    }

    private sealed record Measurement(
        TimeSpan Elapsed,
        long AllocatedBytes,
        long WorkingSetDelta,
        long PrivateMemoryDelta,
        int HandleDelta);

    private sealed record ObservedMeasurement(Measurement Measurement, int QueryCount, int RowsMaterialized);
}
