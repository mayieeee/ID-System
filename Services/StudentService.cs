using Microsoft.Data.Sqlite;
using SchoolIdManagementSystem.Helpers;
using SchoolIdManagementSystem.Models;
using System.IO;

namespace SchoolIdManagementSystem.Services;

public static class StudentService
{
    public static void AddStudent(Student student)
    {
        var now = DateTime.UtcNow.ToString("O");
        student.CreatedAt ??= now;
        student.UpdatedAt ??= now;

        DatabaseService.ExecuteNonQuery(
            """
            INSERT INTO Students (
                Lrn, Fullname, Address, Sex, BirthDate, TrackCode, Guardian,
                Year1, Y1Section, Year2, Y2Section, Year3, Y3Section, Year4, Y4Section, SchoolYear,
                PhotoOriginalPath, PhotoProcessedPath, PhotoPreviewPath, SignaturePath, PhotoStatus, RecordStatus,
                CreatedAt, UpdatedAt
            )
            VALUES (
                @Lrn, @Fullname, @Address, @Sex, @BirthDate, @TrackCode, @Guardian,
                @Year1, @Y1Section, @Year2, @Y2Section, @Year3, @Y3Section, @Year4, @Y4Section, @SchoolYear,
                @PhotoOriginalPath, @PhotoProcessedPath, @PhotoPreviewPath, @SignaturePath, @PhotoStatus, @RecordStatus,
                @CreatedAt, @UpdatedAt
            );
            """,
            StudentParameters(student));
        AuditLogService.Record("StudentCreated", "Student", AuditLogService.ResultSuccess, "Student record created.", "Student", student.Lrn);
    }

    public static void UpdateStudent(Student student)
    {
        UpdateStudent(student.Lrn, student);
    }

    public static void UpdateStudent(string originalLrn, Student student)
    {
        student.UpdatedAt = DateTime.UtcNow.ToString("O");

        DatabaseService.ExecuteNonQuery(
            """
            UPDATE Students
            SET Fullname = @Fullname,
                Address = @Address,
                Sex = @Sex,
                BirthDate = @BirthDate,
                TrackCode = @TrackCode,
                Guardian = @Guardian,
                Year1 = @Year1,
                Y1Section = @Y1Section,
                Year2 = @Year2,
                Y2Section = @Y2Section,
                Year3 = @Year3,
                Y3Section = @Y3Section,
                Year4 = @Year4,
                Y4Section = @Y4Section,
                SchoolYear = @SchoolYear,
                PhotoOriginalPath = @PhotoOriginalPath,
                PhotoProcessedPath = @PhotoProcessedPath,
                PhotoPreviewPath = @PhotoPreviewPath,
                SignaturePath = @SignaturePath,
                PhotoStatus = @PhotoStatus,
                RecordStatus = @RecordStatus,
                UpdatedAt = @UpdatedAt
            WHERE Lrn = @OriginalLrn;
            """,
            [.. StudentParameters(student), DatabaseService.Parameter("@OriginalLrn", originalLrn)]);
        AuditLogService.Record("StudentUpdated", "Student", AuditLogService.ResultSuccess, "Student record updated.", "Student", student.Lrn);
    }

    public static Student? GetStudentByLrn(string lrn)
    {
        using var connection = DatabaseService.CreateConnection();
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = "SELECT * FROM Students WHERE Lrn = @Lrn LIMIT 1;";
        command.Parameters.Add(DatabaseService.Parameter("@Lrn", lrn));

        using var reader = command.ExecuteReader();
        return reader.Read() ? ReadStudent(reader) : null;
    }

    public static List<Student> GetAllStudents()
    {
        return QueryStudents("SELECT * FROM Students;")
            .OrderBy(student => StudentNameSorter.SortKey(student.Fullname))
            .ThenBy(student => student.Fullname)
            .ToList();
    }

    public static List<SchoolYearFolder> GetSchoolYearFolders()
    {
        var students = GetAllStudents()
            .Where(student => !string.Equals(student.RecordStatus, "Archived", StringComparison.OrdinalIgnoreCase))
            .Where(student => !string.IsNullOrWhiteSpace(student.SchoolYear))
            .ToList();

        return students
            .GroupBy(student => student.SchoolYear!.Trim())
            .OrderByDescending(group => group.Key)
            .Select(group => new SchoolYearFolder(group.Key, group.Count()))
            .ToList();
    }

    public static List<SectionFolder> GetSectionFolders(string schoolYear)
    {
        var sections = new Dictionary<string, SectionFolderCount>(StringComparer.OrdinalIgnoreCase);

        foreach (var student in ActiveStudentsForSchoolYear(schoolYear))
        {
            AddSection(sections, schoolYear, student.Year1, student.Y1Section);
            AddSection(sections, schoolYear, student.Year2, student.Y2Section);
            AddSection(sections, schoolYear, student.Year3, student.Y3Section);
            AddSection(sections, schoolYear, student.Year4, student.Y4Section);
        }

        return sections.Values
            .OrderBy(section => section.YearLevel)
            .ThenBy(section => section.SectionName)
            .Select(section => new SectionFolder(section.SchoolYear, section.YearLevel, section.SectionName, section.TotalStudents))
            .ToList();
    }

    public static List<Student> GetStudentsBySection(string schoolYear, string yearLevel, string sectionName)
    {
        return ActiveStudentsForSchoolYear(schoolYear)
            .Where(student =>
                MatchesSection(student.Year1, student.Y1Section, yearLevel, sectionName) ||
                MatchesSection(student.Year2, student.Y2Section, yearLevel, sectionName) ||
                MatchesSection(student.Year3, student.Y3Section, yearLevel, sectionName) ||
                MatchesSection(student.Year4, student.Y4Section, yearLevel, sectionName))
            .OrderBy(student => StudentNameSorter.SortKey(student.Fullname))
            .ThenBy(student => student.Fullname)
            .ToList();
    }

    public static List<Student> SearchStudents(string searchText)
    {
        var search = $"%{searchText.Trim()}%";
        return QueryStudents(
            """
            SELECT * FROM Students
            WHERE Lrn LIKE @Search
               OR Fullname LIKE @Search
               OR TrackCode LIKE @Search
               OR SchoolYear LIKE @Search
               OR Y1Section LIKE @Search
               OR Y2Section LIKE @Search
               OR Y3Section LIKE @Search
               OR Y4Section LIKE @Search
            ORDER BY Fullname;
            """,
            DatabaseService.Parameter("@Search", search));
    }

    public static void EnsureMissingPhotoPreviews()
    {
        var students = GetAllStudents()
            .Where(student => string.IsNullOrWhiteSpace(student.PhotoPreviewPath))
            .Where(student => !string.IsNullOrWhiteSpace(student.PhotoProcessedPath) ||
                              !string.IsNullOrWhiteSpace(student.PhotoOriginalPath))
            .ToList();

        foreach (var student in students)
        {
            var previewPath = ImagePreviewService.GenerateStudentPreview(
                student.Lrn,
                student.PhotoProcessedPath,
                student.PhotoOriginalPath);

            if (string.IsNullOrWhiteSpace(previewPath))
            {
                continue;
            }

            DatabaseService.ExecuteNonQuery(
                """
                UPDATE Students
                SET PhotoPreviewPath = @PhotoPreviewPath,
                    UpdatedAt = @UpdatedAt
                WHERE Lrn = @Lrn;
                """,
                DatabaseService.Parameter("@PhotoPreviewPath", previewPath),
                DatabaseService.Parameter("@UpdatedAt", DateTime.UtcNow.ToString("O")),
                DatabaseService.Parameter("@Lrn", student.Lrn));
        }
    }

    public static void ArchiveStudent(string lrn)
    {
        DatabaseService.ExecuteNonQuery(
            """
            UPDATE Students
            SET RecordStatus = 'Archived',
                UpdatedAt = @UpdatedAt
            WHERE Lrn = @Lrn;
            """,
            DatabaseService.Parameter("@UpdatedAt", DateTime.UtcNow.ToString("O")),
            DatabaseService.Parameter("@Lrn", lrn));
        AuditLogService.Record("StudentArchived", "Student", AuditLogService.ResultSuccess, "Student record archived.", "Student", lrn);
    }

    public static void UpdateStudentOriginalPhoto(string lrn, string originalPhotoPath, string photoStatus)
    {
        var previewPath = ImagePreviewService.GeneratePreview(lrn, originalPhotoPath);
        DatabaseService.ExecuteNonQuery(
            """
            UPDATE Students
            SET PhotoOriginalPath = @PhotoOriginalPath,
                PhotoPreviewPath = @PhotoPreviewPath,
                PhotoStatus = @PhotoStatus,
                UpdatedAt = @UpdatedAt
            WHERE Lrn = @Lrn;
            """,
            DatabaseService.Parameter("@PhotoOriginalPath", originalPhotoPath),
            DatabaseService.Parameter("@PhotoPreviewPath", previewPath),
            DatabaseService.Parameter("@PhotoStatus", photoStatus),
            DatabaseService.Parameter("@UpdatedAt", DateTime.UtcNow.ToString("O")),
            DatabaseService.Parameter("@Lrn", lrn));
        AuditLogService.Record("StudentPhotoAdded", "Photo", AuditLogService.ResultSuccess, $"Student original photo updated with status '{photoStatus}'.", "Student", lrn);
    }

    public static void ReplaceStudentOriginalPhoto(string lrn, string originalPhotoPath, string photoStatus)
    {
        var previewPath = ImagePreviewService.GeneratePreview(lrn, originalPhotoPath);
        DatabaseService.ExecuteNonQuery(
            """
            UPDATE Students
            SET PhotoOriginalPath = @PhotoOriginalPath,
                PhotoProcessedPath = NULL,
                PhotoPreviewPath = @PhotoPreviewPath,
                PhotoStatus = @PhotoStatus,
                UpdatedAt = @UpdatedAt
            WHERE Lrn = @Lrn;
            """,
            DatabaseService.Parameter("@PhotoOriginalPath", originalPhotoPath),
            DatabaseService.Parameter("@PhotoPreviewPath", previewPath),
            DatabaseService.Parameter("@PhotoStatus", photoStatus),
            DatabaseService.Parameter("@UpdatedAt", DateTime.UtcNow.ToString("O")),
            DatabaseService.Parameter("@Lrn", lrn));
        AuditLogService.Record("StudentPhotoReplaced", "Photo", AuditLogService.ResultSuccess, $"Student original photo replaced with status '{photoStatus}'.", "Student", lrn);
    }

    public static void UpdateStudentProcessedPhoto(string lrn, string processedPhotoPath, string photoStatus)
    {
        var previewPath = ImagePreviewService.GeneratePreview(lrn, processedPhotoPath);
        DatabaseService.ExecuteNonQuery(
            """
            UPDATE Students
            SET PhotoProcessedPath = @PhotoProcessedPath,
                PhotoPreviewPath = @PhotoPreviewPath,
                PhotoStatus = @PhotoStatus,
                UpdatedAt = @UpdatedAt
            WHERE Lrn = @Lrn;
            """,
            DatabaseService.Parameter("@PhotoProcessedPath", processedPhotoPath),
            DatabaseService.Parameter("@PhotoPreviewPath", previewPath),
            DatabaseService.Parameter("@PhotoStatus", photoStatus),
            DatabaseService.Parameter("@UpdatedAt", DateTime.UtcNow.ToString("O")),
            DatabaseService.Parameter("@Lrn", lrn));
        AuditLogService.Record("StudentPhotoCropped", "Photo", AuditLogService.ResultSuccess, $"Student processed photo updated with status '{photoStatus}'.", "Student", lrn);
    }

    public static void UpdateStudentPhotoStatus(string lrn, string photoStatus)
    {
        DatabaseService.ExecuteNonQuery(
            """
            UPDATE Students
            SET PhotoStatus = @PhotoStatus,
                UpdatedAt = @UpdatedAt
            WHERE Lrn = @Lrn;
            """,
            DatabaseService.Parameter("@PhotoStatus", photoStatus),
            DatabaseService.Parameter("@UpdatedAt", DateTime.UtcNow.ToString("O")),
            DatabaseService.Parameter("@Lrn", lrn));
        AuditLogService.Record("StudentPhotoStatusChanged", "Photo", AuditLogService.ResultSuccess, $"Student photo status changed to '{photoStatus}'.", "Student", lrn);
    }

    public static bool RemoveStudentPhoto(string lrn, out string? warningMessage)
    {
        warningMessage = null;
        var student = GetStudentByLrn(lrn);
        if (student is null)
        {
            warningMessage = "Student record was not found.";
            return false;
        }

        var allFilesMoved = MovePhotoFilesToDeleted(student);

        DatabaseService.ExecuteNonQuery(
            """
            UPDATE Students
            SET PhotoOriginalPath = NULL,
                PhotoProcessedPath = NULL,
                PhotoPreviewPath = NULL,
                PhotoStatus = 'No Photo',
                UpdatedAt = @UpdatedAt
            WHERE Lrn = @Lrn;
            """,
            DatabaseService.Parameter("@UpdatedAt", DateTime.UtcNow.ToString("O")),
            DatabaseService.Parameter("@Lrn", lrn));

        PhotoLogService.AddPhotoLog(new PhotoLog
        {
            StudentLrn = lrn,
            OriginalFileName = null,
            OriginalPath = null,
            ProcessedPath = null,
            Status = "Photo Removed",
            WarningMessage = allFilesMoved ? null : "One or more old photo files could not be moved to Deleted."
        });

        if (!allFilesMoved)
        {
            warningMessage = "The photo was removed from the student record, but one or more image files could not be moved.";
        }

        AuditLogService.Record("StudentPhotoDeleted", "Photo", AuditLogService.ResultSuccess, allFilesMoved ? "Student photo removed and files moved to deleted storage." : "Student photo removed; one or more files could not be moved.", "Student", lrn);
        return true;
    }

    private static List<Student> QueryStudents(string sql, params SqliteParameter[] parameters)
    {
        var students = new List<Student>();

        using var connection = DatabaseService.CreateConnection();
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddRange(parameters);

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            students.Add(ReadStudent(reader));
        }

        return students;
    }

    private static bool MovePhotoFilesToDeleted(Student student)
    {
        AppStorageService.EnsureStorageFolders();
        var timestamp = DateTime.Now.ToString("yyyyMMddHHmmss");
        var movedAll = true;

        movedAll &= MoveFileIfPresent(student.PhotoOriginalPath, $"{student.Lrn}_original_{timestamp}");
        movedAll &= MoveFileIfPresent(student.PhotoProcessedPath, $"{student.Lrn}_processed_{timestamp}");
        movedAll &= MoveFileIfPresent(student.PhotoPreviewPath, $"{student.Lrn}_preview_{timestamp}");

        var defaultPreviewPath = Path.Combine(AppStorageService.PhotoPreviewDirectory, $"{SanitizeFileName(student.Lrn)}.jpg");
        if (!string.Equals(defaultPreviewPath, student.PhotoPreviewPath, StringComparison.OrdinalIgnoreCase))
        {
            movedAll &= MoveFileIfPresent(defaultPreviewPath, $"{student.Lrn}_preview_{timestamp}");
        }

        return movedAll;
    }

    private static bool MoveFileIfPresent(string? sourcePath, string destinationNameWithoutExtension)
    {
        if (string.IsNullOrWhiteSpace(sourcePath) || !File.Exists(sourcePath))
        {
            return true;
        }

        try
        {
            var extension = Path.GetExtension(sourcePath);
            if (string.IsNullOrWhiteSpace(extension))
            {
                extension = ".jpg";
            }

            var destinationPath = Path.Combine(
                AppStorageService.PhotoDeletedDirectory,
                $"{SanitizeFileName(destinationNameWithoutExtension)}{extension}");
            File.Move(sourcePath, destinationPath, overwrite: false);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static string SanitizeFileName(string value)
    {
        foreach (var invalidChar in Path.GetInvalidFileNameChars())
        {
            value = value.Replace(invalidChar, '_');
        }

        return value;
    }

    private static List<Student> ActiveStudentsForSchoolYear(string schoolYear)
    {
        return GetAllStudents()
            .Where(student => !string.Equals(student.RecordStatus, "Archived", StringComparison.OrdinalIgnoreCase))
            .Where(student => string.Equals(student.SchoolYear?.Trim(), schoolYear.Trim(), StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    private static void AddSection(Dictionary<string, SectionFolderCount> sections, string schoolYear, string? yearLevel, string? sectionName)
    {
        if (string.IsNullOrWhiteSpace(sectionName))
        {
            return;
        }

        var cleanYearLevel = yearLevel?.Trim() ?? string.Empty;
        var cleanSectionName = sectionName.Trim();
        var key = $"{cleanYearLevel}\t{cleanSectionName}";

        if (!sections.TryGetValue(key, out var section))
        {
            section = new SectionFolderCount(schoolYear, cleanYearLevel, cleanSectionName);
            sections[key] = section;
        }

        section.TotalStudents++;
    }

    private static bool MatchesSection(string? studentYearLevel, string? studentSection, string yearLevel, string sectionName)
    {
        return string.Equals(studentYearLevel?.Trim() ?? string.Empty, yearLevel.Trim(), StringComparison.OrdinalIgnoreCase) &&
               string.Equals(studentSection?.Trim() ?? string.Empty, sectionName.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    private sealed class SectionFolderCount
    {
        public SectionFolderCount(string schoolYear, string yearLevel, string sectionName)
        {
            SchoolYear = schoolYear;
            YearLevel = yearLevel;
            SectionName = sectionName;
        }

        public string SchoolYear { get; }
        public string YearLevel { get; }
        public string SectionName { get; }
        public int TotalStudents { get; set; }
    }

    private static SqliteParameter[] StudentParameters(Student student)
    {
        return
        [
            DatabaseService.Parameter("@Lrn", student.Lrn),
            DatabaseService.Parameter("@Fullname", student.Fullname),
            DatabaseService.Parameter("@Address", student.Address),
            DatabaseService.Parameter("@Sex", student.Sex),
            DatabaseService.Parameter("@BirthDate", student.BirthDate),
            DatabaseService.Parameter("@TrackCode", student.TrackCode),
            DatabaseService.Parameter("@Guardian", student.Guardian),
            DatabaseService.Parameter("@Year1", student.Year1),
            DatabaseService.Parameter("@Y1Section", student.Y1Section),
            DatabaseService.Parameter("@Year2", student.Year2),
            DatabaseService.Parameter("@Y2Section", student.Y2Section),
            DatabaseService.Parameter("@Year3", student.Year3),
            DatabaseService.Parameter("@Y3Section", student.Y3Section),
            DatabaseService.Parameter("@Year4", student.Year4),
            DatabaseService.Parameter("@Y4Section", student.Y4Section),
            DatabaseService.Parameter("@SchoolYear", student.SchoolYear),
            DatabaseService.Parameter("@PhotoOriginalPath", student.PhotoOriginalPath),
            DatabaseService.Parameter("@PhotoProcessedPath", student.PhotoProcessedPath),
            DatabaseService.Parameter("@PhotoPreviewPath", student.PhotoPreviewPath),
            DatabaseService.Parameter("@SignaturePath", student.SignaturePath),
            DatabaseService.Parameter("@PhotoStatus", student.PhotoStatus),
            DatabaseService.Parameter("@RecordStatus", student.RecordStatus),
            DatabaseService.Parameter("@CreatedAt", student.CreatedAt),
            DatabaseService.Parameter("@UpdatedAt", student.UpdatedAt)
        ];
    }

    private static Student ReadStudent(SqliteDataReader reader)
    {
        return new Student
        {
            Id = reader.GetInt32(reader.GetOrdinal("Id")),
            Lrn = ReadString(reader, "Lrn") ?? string.Empty,
            Fullname = ReadString(reader, "Fullname") ?? string.Empty,
            Address = ReadString(reader, "Address"),
            Sex = ReadString(reader, "Sex"),
            BirthDate = ReadString(reader, "BirthDate"),
            TrackCode = ReadString(reader, "TrackCode"),
            Guardian = ReadString(reader, "Guardian"),
            Year1 = ReadString(reader, "Year1"),
            Y1Section = ReadString(reader, "Y1Section"),
            Year2 = ReadString(reader, "Year2"),
            Y2Section = ReadString(reader, "Y2Section"),
            Year3 = ReadString(reader, "Year3"),
            Y3Section = ReadString(reader, "Y3Section"),
            Year4 = ReadString(reader, "Year4"),
            Y4Section = ReadString(reader, "Y4Section"),
            SchoolYear = ReadString(reader, "SchoolYear"),
            PhotoOriginalPath = ReadString(reader, "PhotoOriginalPath"),
            PhotoProcessedPath = ReadString(reader, "PhotoProcessedPath"),
            PhotoPreviewPath = ReadString(reader, "PhotoPreviewPath"),
            SignaturePath = ReadString(reader, "SignaturePath"),
            PhotoStatus = ReadString(reader, "PhotoStatus") ?? "No Photo",
            RecordStatus = ReadString(reader, "RecordStatus") ?? "Active",
            CreatedAt = ReadString(reader, "CreatedAt"),
            UpdatedAt = ReadString(reader, "UpdatedAt")
        };
    }

    private static string? ReadString(SqliteDataReader reader, string columnName)
    {
        var ordinal = reader.GetOrdinal(columnName);
        return reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);
    }
}
