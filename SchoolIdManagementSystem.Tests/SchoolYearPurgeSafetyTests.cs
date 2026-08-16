using System.Text.Json;
using SchoolIdManagementSystem.Models;
using SchoolIdManagementSystem.Services;
using Xunit;

namespace SchoolIdManagementSystem.Tests;

public sealed class SchoolYearPurgeSafetyTests : IDisposable
{
    private const string PurgedYear = "2025-2026";
    private const string PreservedYear = "2026-2027";
    private readonly TestDatabaseFixture _fixture = new();

    public void Dispose() => _fixture.Dispose();

    [Fact]
    public async Task SuccessfulPurge_RequiresVerifiedBackupAndRecordsRecoveryManifest()
    {
        var target = AddStudentWithManagedFiles("700000000001", PurgedYear, includeAllFiles: true);
        AddStudentWithManagedFiles("700000000002", PreservedYear, includeAllFiles: false);
        PhotoLogService.AddPhotoLog(new PhotoLog { StudentLrn = target.Lrn, Status = "Test" });
        PrintLogService.AddPrintLog(new PrintLog { StudentLrn = target.Lrn, StudentName = target.Fullname });

        var result = await StorageManagerService.PurgeSchoolYearAsync(PurgedYear);

        Assert.True(result.Success, result.Message);
        Assert.True(result.DatabaseCommitted);
        Assert.Equal(1, result.StudentsRemoved);
        Assert.Equal(4, result.FilesMoved);
        Assert.Equal(0, result.Errors);
        Assert.NotNull(result.SafetyBackupPath);
        Assert.True(BackupService.ValidateBackup(result.SafetyBackupPath!).Success);
        Assert.NotNull(result.RecoveryManifestPath);
        Assert.True(File.Exists(result.RecoveryManifestPath));
        Assert.Null(StudentService.GetStudentByLrn(target.Lrn));
        Assert.NotNull(StudentService.GetStudentByLrn("700000000002"));
        Assert.Equal(0, Convert.ToInt32(DatabaseService.ExecuteScalar("SELECT COUNT(*) FROM PhotoLogs WHERE StudentLrn = @Lrn;", DatabaseService.Parameter("@Lrn", target.Lrn))));
        Assert.Equal(0, Convert.ToInt32(DatabaseService.ExecuteScalar("SELECT COUNT(*) FROM PrintLogs WHERE StudentLrn = @Lrn;", DatabaseService.Parameter("@Lrn", target.Lrn))));

        var manifest = JsonSerializer.Deserialize<PurgeRecoveryManifest>(File.ReadAllText(result.RecoveryManifestPath!));
        Assert.NotNull(manifest);
        Assert.Equal("Completed", manifest!.Status);
        Assert.True(manifest.DatabaseCommitted);
        Assert.All(manifest.FileOperations, operation => Assert.Equal("Moved", operation.Status));
        Assert.All(manifest.FileOperations, operation => Assert.True(File.Exists(operation.DestinationPath)));
    }

    [Fact]
    public void BackupCreationFailure_LeavesStudentsAndFilesUntouched()
    {
        var target = AddStudentWithManagedFiles("710000000001", PurgedYear, includeAllFiles: false);
        var sourcePath = target.PhotoOriginalPath!;
        var options = new PurgeExecutionOptions
        {
            CreateBackup = _ => BackupOperationResult.Fail("Injected backup creation failure")
        };

        var result = StorageManagerService.PurgeSchoolYear(PurgedYear, options);

        Assert.False(result.Success);
        Assert.False(result.DatabaseCommitted);
        Assert.NotNull(StudentService.GetStudentByLrn(target.Lrn));
        Assert.True(File.Exists(sourcePath));
    }

    [Fact]
    public void BackupVerificationFailure_LeavesStudentsAndFilesUntouched()
    {
        var target = AddStudentWithManagedFiles("720000000001", PurgedYear, includeAllFiles: false);
        var sourcePath = target.PhotoOriginalPath!;
        var options = new PurgeExecutionOptions
        {
            CreateBackup = _ => BackupOperationResult.Ok("Injected backup", Path.Combine(_fixture.Root, "fake.zip")),
            ValidateBackup = _ => BackupOperationResult.Fail("Injected verification failure")
        };

        var result = StorageManagerService.PurgeSchoolYear(PurgedYear, options);

        Assert.False(result.Success);
        Assert.False(result.DatabaseCommitted);
        Assert.NotNull(StudentService.GetStudentByLrn(target.Lrn));
        Assert.True(File.Exists(sourcePath));
    }

    [Fact]
    public void FileMoveFailure_RestoresPreparedFilesAndDoesNotDeleteStudents()
    {
        var target = AddStudentWithManagedFiles("730000000001", PurgedYear, includeAllFiles: true);
        var originalPaths = new[] { target.PhotoOriginalPath!, target.PhotoProcessedPath!, target.PhotoPreviewPath!, target.SignaturePath! };
        var forwardMoves = 0;
        var options = new PurgeExecutionOptions
        {
            MoveFile = (source, destination, overwrite) =>
            {
                if (destination.Contains("Purge_", StringComparison.OrdinalIgnoreCase) && ++forwardMoves == 2)
                {
                    throw new IOException("Injected file move failure");
                }

                File.Move(source, destination, overwrite);
            }
        };

        var result = StorageManagerService.PurgeSchoolYear(PurgedYear, options);

        Assert.False(result.Success);
        Assert.False(result.DatabaseCommitted);
        Assert.NotNull(StudentService.GetStudentByLrn(target.Lrn));
        Assert.All(originalPaths, path => Assert.True(File.Exists(path)));
        Assert.NotNull(result.RecoveryManifestPath);
        var manifest = JsonSerializer.Deserialize<PurgeRecoveryManifest>(File.ReadAllText(result.RecoveryManifestPath!));
        Assert.Equal("FailedRolledBack", manifest!.Status);
        Assert.Contains(manifest.FileOperations, operation => operation.Status == "RolledBack");
    }

    [Theory]
    [InlineData(nameof(PurgeFailurePoint.BeforeDatabaseTransaction))]
    [InlineData(nameof(PurgeFailurePoint.AfterRelatedRowsDeleted))]
    [InlineData(nameof(PurgeFailurePoint.AfterStudentRowsDeleted))]
    public void DatabaseFailureBeforeCommit_RollsBackRowsAndFiles(string failurePointName)
    {
        var failurePoint = Enum.Parse<PurgeFailurePoint>(failurePointName);
        var target = AddStudentWithManagedFiles("740000000001", PurgedYear, includeAllFiles: false);
        PhotoLogService.AddPhotoLog(new PhotoLog { StudentLrn = target.Lrn, Status = "Test" });
        var sourcePath = target.PhotoOriginalPath!;
        var options = new PurgeExecutionOptions
        {
            FailureInjector = point =>
            {
                if (point == failurePoint)
                {
                    throw new InvalidOperationException($"Injected failure at {point}");
                }
            }
        };

        var result = StorageManagerService.PurgeSchoolYear(PurgedYear, options);

        Assert.False(result.Success);
        Assert.False(result.DatabaseCommitted);
        Assert.NotNull(StudentService.GetStudentByLrn(target.Lrn));
        Assert.True(File.Exists(sourcePath));
        Assert.Equal(1, Convert.ToInt32(DatabaseService.ExecuteScalar("SELECT COUNT(*) FROM PhotoLogs WHERE StudentLrn = @Lrn;", DatabaseService.Parameter("@Lrn", target.Lrn))));
    }

    [Fact]
    public void VacuumFailure_DoesNotMisreportCommittedPurgeAsRolledBack()
    {
        var target = AddStudentWithManagedFiles("750000000001", PurgedYear, includeAllFiles: false);
        var options = new PurgeExecutionOptions
        {
            FailureInjector = point =>
            {
                if (point == PurgeFailurePoint.BeforeVacuum)
                {
                    throw new InvalidOperationException("Injected VACUUM failure");
                }
            }
        };

        var result = StorageManagerService.PurgeSchoolYear(PurgedYear, options);

        Assert.True(result.Success);
        Assert.True(result.DatabaseCommitted);
        Assert.False(result.VacuumSucceeded);
        Assert.Null(StudentService.GetStudentByLrn(target.Lrn));
    }

    [Fact]
    public async Task RestartAndSafetyBackupRestore_RecoverPurgedStudentAndFiles()
    {
        var target = AddStudentWithManagedFiles("760000000001", PurgedYear, includeAllFiles: true);
        var originalPath = target.PhotoOriginalPath!;

        var purge = await StorageManagerService.PurgeSchoolYearAsync(PurgedYear);
        Assert.True(purge.Success, purge.Message);
        DatabaseService.InitializeDatabase();
        Assert.Null(StudentService.GetStudentByLrn(target.Lrn));

        var restore = RestoreService.RestoreBackup(purge.SafetyBackupPath!);

        Assert.True(restore.Success, restore.Message);
        Assert.NotNull(StudentService.GetStudentByLrn(target.Lrn));
        Assert.True(File.Exists(originalPath));
    }

    private static Student AddStudentWithManagedFiles(string lrn, string schoolYear, bool includeAllFiles)
    {
        AppStorageService.EnsureStorageFolders();
        var originalPath = WriteFile(AppStorageService.PhotoOriginalDirectory, $"{lrn}_original.jpg");
        var student = new Student
        {
            Lrn = lrn,
            Fullname = $"Purge Test {lrn}",
            SchoolYear = schoolYear,
            RecordStatus = "Active",
            PhotoOriginalPath = originalPath,
            PhotoStatus = "Needs Manual Fix"
        };

        if (includeAllFiles)
        {
            student.PhotoProcessedPath = WriteFile(AppStorageService.PhotoProcessedDirectory, $"{lrn}_processed.jpg");
            student.PhotoPreviewPath = WriteFile(AppStorageService.PhotoPreviewDirectory, $"{lrn}_preview.jpg");
            student.SignaturePath = WriteFile(AppStorageService.SignatureDirectory, $"{lrn}_signature.png");
        }

        StudentService.AddStudent(student);
        return student;
    }

    private static string WriteFile(string directory, string fileName)
    {
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, fileName);
        File.WriteAllBytes(path, [1, 2, 3, 4, 5]);
        return path;
    }
}
