using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using SchoolIdManagementSystem.Models;
using SchoolIdManagementSystem.Services;
using Xunit;
using Xunit.Abstractions;

namespace SchoolIdManagementSystem.Tests;

public sealed class BackupRestoreLifecycleTests
{
    private readonly ITestOutputHelper _output;

    public BackupRestoreLifecycleTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    public async Task SuccessfulBackup_IsPublishedOnlyAfterArchiveAndDatabaseValidation()
    {
        using var fixture = new TestDatabaseFixture();
        CreateManagedFiles(25);
        var destination = Path.Combine(fixture.Root, "Backups");

        var result = await BackupService.CreateBackupAsync(destination, CancellationToken.None);

        Assert.True(result.Success, result.Message);
        Assert.True(File.Exists(result.FilePath));
        Assert.True(result.ValidationElapsed > TimeSpan.Zero);
        Assert.True(result.FilesProcessed >= 26);
        var validation = BackupService.ValidateBackup(result.FilePath!);
        Assert.True(validation.Success, validation.Message);
        Assert.True(DatabaseSnapshotIsValid(result.FilePath!));
        Assert.Empty(Directory.EnumerateFiles(destination, "*.partial.*", SearchOption.TopDirectoryOnly));
    }

    [Fact]
    public async Task BackupCancellation_RemovesPartialArchive_PreservesLiveData_AndReleasesGuard()
    {
        using var fixture = new TestDatabaseFixture();
        StudentService.AddStudent(Student("500000000001", "LIVE STUDENT"));
        CreateManagedFiles(100);
        var destination = Path.Combine(fixture.Root, "Backups");
        using var cancellation = new CancellationTokenSource();
        var progress = new InlineProgress<AdministrativeOperationProgress>(update =>
        {
            if (update.Stage == "Archiving" && update.ProcessedFiles >= 1)
            {
                cancellation.Cancel();
            }
        });

        var task = BackupService.CreateBackupAsync(destination, cancellation.Token, progress);
        Assert.False(task.IsCompleted);
        var result = await task;

        Assert.True(result.Canceled);
        Assert.False(result.Success);
        Assert.NotNull(StudentService.GetStudentByLrn("500000000001"));
        Assert.Empty(Directory.EnumerateFiles(destination, "*.partial.*", SearchOption.TopDirectoryOnly));
        Assert.Empty(Directory.EnumerateFiles(destination, "*.zip", SearchOption.TopDirectoryOnly));
        var retry = BackupService.CreateBackup(destination);
        Assert.True(retry.Success, retry.Message);
    }

    [Fact]
    public async Task BackupReentry_SecondOperationDoesNotStart()
    {
        using var fixture = new TestDatabaseFixture();
        CreateManagedFiles(20);
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var progress = new InlineProgress<AdministrativeOperationProgress>(update =>
        {
            if (update.Stage == "CollectingFiles")
            {
                entered.Set();
                release.Wait(TimeSpan.FromSeconds(10));
            }
        });
        var first = BackupService.CreateBackupAsync(Path.Combine(fixture.Root, "First"), CancellationToken.None, progress);
        Assert.True(entered.Wait(TimeSpan.FromSeconds(10)));

        var second = BackupService.CreateBackup(Path.Combine(fixture.Root, "Second"));
        release.Set();
        var firstResult = await first;

        Assert.True(firstResult.Success, firstResult.Message);
        Assert.False(second.Success);
        Assert.Contains("already running", second.Message, StringComparison.OrdinalIgnoreCase);
        Assert.False(Directory.Exists(Path.Combine(fixture.Root, "Second")));
    }

    [Fact]
    public async Task BackupAndRestore_CannotOverlap()
    {
        using var fixture = new TestDatabaseFixture();
        var compatibleBackup = BackupService.CreateBackup(Path.Combine(fixture.Root, "Compatible"));
        Assert.True(compatibleBackup.Success, compatibleBackup.Message);
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var progress = new InlineProgress<AdministrativeOperationProgress>(update =>
        {
            if (update.Stage == "CollectingFiles")
            {
                entered.Set();
                release.Wait(TimeSpan.FromSeconds(10));
            }
        });
        var activeBackup = BackupService.CreateBackupAsync(
            Path.Combine(fixture.Root, "Active"), CancellationToken.None, progress);
        Assert.True(entered.Wait(TimeSpan.FromSeconds(10)));

        var restore = RestoreService.RestoreBackup(compatibleBackup.FilePath!);
        release.Set();
        Assert.True((await activeBackup).Success);

        Assert.False(restore.Success);
        Assert.Equal(RestoreOutcome.RestoreFailedBeforeCommit, restore.Outcome);
        Assert.Contains("already running", restore.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task SuccessfulRestore_RecoversStudentsManagedFilesTemplatesAndSettings()
    {
        using var fixture = new TestDatabaseFixture();
        StudentService.AddStudent(Student("500000000010", "BACKUP STUDENT"));
        SettingsService.SetSetting("LifecycleSetting", "BACKUP VALUE");
        var photo = WriteManagedFile(AppStorageService.PhotoOriginalDirectory, "student.jpg", "BACKUP PHOTO");
        var signature = WriteManagedFile(AppStorageService.SignatureDirectory, "student.png", "BACKUP SIGNATURE");
        var template = WriteManagedFile(AppStorageService.TemplateDirectory, "custom-template.txt", "BACKUP TEMPLATE");
        var layout = WriteManagedFile(AppStorageService.TemplateLayoutDirectory, "custom-layout.json", "{\"backup\":true}");
        var backup = await BackupService.CreateBackupAsync(Path.Combine(fixture.Root, "Backups"), CancellationToken.None);
        Assert.True(backup.Success, backup.Message);

        StudentService.AddStudent(Student("500000000011", "CURRENT ONLY"));
        SettingsService.SetSetting("LifecycleSetting", "CURRENT VALUE");
        File.WriteAllText(photo, "CURRENT PHOTO");
        File.WriteAllText(signature, "CURRENT SIGNATURE");
        File.WriteAllText(template, "CURRENT TEMPLATE");
        File.WriteAllText(layout, "{\"backup\":false}");

        var restore = await RestoreService.RestoreBackupAsync(backup.FilePath!, CancellationToken.None);

        Assert.True(restore.Success, restore.Message);
        Assert.Equal(RestoreOutcome.RestoreSucceeded, restore.Outcome);
        Assert.NotNull(StudentService.GetStudentByLrn("500000000010"));
        Assert.Null(StudentService.GetStudentByLrn("500000000011"));
        Assert.Equal("BACKUP VALUE", SettingsService.GetSetting("LifecycleSetting"));
        Assert.Equal("BACKUP PHOTO", File.ReadAllText(photo));
        Assert.Equal("BACKUP SIGNATURE", File.ReadAllText(signature));
        Assert.Equal("BACKUP TEMPLATE", File.ReadAllText(template));
        Assert.Equal("{\"backup\":true}", File.ReadAllText(layout));
        Assert.True(File.Exists(restore.SafetyBackupPath));
        Assert.True(DatabaseService.IntegrityCheck());
    }

    [Fact]
    public void CorruptArchive_FailsBeforeCommitAndLeavesLiveDataUntouched()
    {
        using var fixture = new TestDatabaseFixture();
        var backup = BackupService.CreateBackup(Path.Combine(fixture.Root, "Backups"));
        Assert.True(backup.Success, backup.Message);
        StudentService.AddStudent(Student("500000000020", "CURRENT STUDENT"));
        using (var archive = ZipFile.Open(backup.FilePath!, ZipArchiveMode.Update))
        {
            var entry = archive.GetEntry(Path.GetFileName(DatabaseService.DatabasePath))!;
            entry.Delete();
            using var writer = new StreamWriter(archive.CreateEntry(Path.GetFileName(DatabaseService.DatabasePath)).Open());
            writer.Write("tampered");
        }

        var restore = RestoreService.RestoreBackup(backup.FilePath!);

        Assert.Equal(RestoreOutcome.RestoreFailedBeforeCommit, restore.Outcome);
        Assert.NotNull(StudentService.GetStudentByLrn("500000000020"));
        Assert.Null(restore.SafetyBackupPath);
    }

    [Fact]
    public void InvalidDatabaseWithMatchingManifest_IsRejectedBeforeLiveReplacement()
    {
        using var fixture = new TestDatabaseFixture();
        var backup = BackupService.CreateBackup(Path.Combine(fixture.Root, "Backups"));
        Assert.True(backup.Success, backup.Message);
        StudentService.AddStudent(Student("500000000030", "CURRENT STUDENT"));
        ReplaceDatabaseEntryAndUpdateManifest(backup.FilePath!, "not a sqlite database"u8.ToArray());

        var restore = RestoreService.RestoreBackup(backup.FilePath!);

        Assert.Equal(RestoreOutcome.RestoreFailedBeforeCommit, restore.Outcome);
        Assert.Contains("database snapshot is invalid", restore.Message, StringComparison.OrdinalIgnoreCase);
        Assert.NotNull(StudentService.GetStudentByLrn("500000000030"));
    }

    [Fact]
    public void SafetyBackupFailure_PreventsCommitAndPreservesLiveData()
    {
        using var fixture = new TestDatabaseFixture();
        var backup = BackupService.CreateBackup(Path.Combine(fixture.Root, "Backups"));
        StudentService.AddStudent(Student("500000000040", "CURRENT STUDENT"));

        var restore = RestoreService.RestoreBackupCore(
            backup.FilePath!, CancellationToken.None, null,
            new RestoreOperationOptions
            {
                SafetyBackupFactory = (_, _, _) => BackupOperationResult.Fail("Injected safety backup failure")
            });

        Assert.Equal(RestoreOutcome.RestoreFailedBeforeCommit, restore.Outcome);
        Assert.NotNull(StudentService.GetStudentByLrn("500000000040"));
        Assert.Null(restore.SafetyBackupPath);
    }

    [Fact]
    public async Task CancellationDuringValidation_LeavesLiveDataUnchanged()
    {
        using var fixture = new TestDatabaseFixture();
        CreateManagedFiles(100);
        var backup = BackupService.CreateBackup(Path.Combine(fixture.Root, "Backups"));
        StudentService.AddStudent(Student("500000000050", "CURRENT STUDENT"));
        using var cancellation = new CancellationTokenSource();
        var progress = new InlineProgress<AdministrativeOperationProgress>(update =>
        {
            if (update.Stage == "Validating" && update.ProcessedFiles >= 5)
            {
                cancellation.Cancel();
            }
        });

        var restore = await RestoreService.RestoreBackupAsync(backup.FilePath!, cancellation.Token, progress);

        Assert.True(restore.Canceled);
        Assert.Equal(RestoreOutcome.RestoreFailedBeforeCommit, restore.Outcome);
        Assert.NotNull(StudentService.GetStudentByLrn("500000000050"));
        Assert.Null(restore.SafetyBackupPath);
    }

    [Fact]
    public async Task CancellationDuringStaging_CleansTemporaryDataAndPreservesLiveData()
    {
        using var fixture = new TestDatabaseFixture();
        CreateManagedFiles(30);
        var backup = BackupService.CreateBackup(Path.Combine(fixture.Root, "Backups"));
        StudentService.AddStudent(Student("500000000060", "CURRENT STUDENT"));
        var tempBefore = RestoreTempDirectories();
        using var cancellation = new CancellationTokenSource();
        var progress = new InlineProgress<AdministrativeOperationProgress>(update =>
        {
            if (update.Stage == RestorePhase.Staging.ToString() && update.ProcessedFiles >= 1)
            {
                cancellation.Cancel();
            }
        });

        var restore = await RestoreService.RestoreBackupAsync(backup.FilePath!, cancellation.Token, progress);

        Assert.True(restore.Canceled);
        Assert.NotNull(StudentService.GetStudentByLrn("500000000060"));
        Assert.Empty(RestoreTempDirectories().Except(tempBefore, StringComparer.OrdinalIgnoreCase));
        Assert.True(File.Exists(restore.SafetyBackupPath));
    }

    [Fact]
    public async Task CancellationRequestDuringCommit_IsIgnoredAndWindowCloseIsBlocked()
    {
        using var fixture = new TestDatabaseFixture();
        StudentService.AddStudent(Student("500000000070", "BACKUP STUDENT"));
        var backup = BackupService.CreateBackup(Path.Combine(fixture.Root, "Backups"));
        StudentService.AddStudent(Student("500000000071", "CURRENT STUDENT"));
        using var cancellation = new CancellationTokenSource();
        var protectedStageSeen = false;
        var cancelWasDisabled = false;
        var closeWasBlocked = false;
        var progress = new InlineProgress<AdministrativeOperationProgress>(update =>
        {
            if (!update.IsProtectedCommit)
            {
                return;
            }

            protectedStageSeen = true;
            cancelWasDisabled |= !update.CanCancel;
            closeWasBlocked |= !AdministrativeOperationGuard.CanCloseApplication(out _);
            cancellation.Cancel();
        });

        var restore = await RestoreService.RestoreBackupAsync(backup.FilePath!, cancellation.Token, progress);

        Assert.True(restore.Success, restore.Message);
        Assert.True(protectedStageSeen);
        Assert.True(cancelWasDisabled);
        Assert.True(closeWasBlocked);
        Assert.True(AdministrativeOperationGuard.CanCloseApplication(out _));
        Assert.Null(StudentService.GetStudentByLrn("500000000071"));
    }

    [Fact]
    public void CommitFailure_TriggersValidatedRollbackAndReportsOutcome()
    {
        using var fixture = new TestDatabaseFixture();
        StudentService.AddStudent(Student("500000000080", "BACKUP STUDENT"));
        var backup = BackupService.CreateBackup(Path.Combine(fixture.Root, "Backups"));
        StudentService.AddStudent(Student("500000000081", "CURRENT STUDENT"));

        var restore = RestoreService.RestoreBackupCore(
            backup.FilePath!, CancellationToken.None, null,
            new RestoreOperationOptions
            {
                FailureInjector = point =>
                {
                    if (point == RestoreFailurePoint.AfterDatabaseReplaced)
                    {
                        throw new InjectedRestoreException();
                    }
                }
            });

        Assert.Equal(RestoreOutcome.RestoreFailedRollbackSucceeded, restore.Outcome);
        Assert.False(restore.Success);
        Assert.NotNull(StudentService.GetStudentByLrn("500000000080"));
        Assert.NotNull(StudentService.GetStudentByLrn("500000000081"));
        Assert.True(DatabaseService.IntegrityCheck());
        Assert.True(File.Exists(restore.SafetyBackupPath));
        Assert.Null(restore.RecoveryPath);
    }

    [Fact]
    public void RollbackFailure_IsReportedSeriouslyAndPreservesRecoveryInformation()
    {
        using var fixture = new TestDatabaseFixture();
        var backup = BackupService.CreateBackup(Path.Combine(fixture.Root, "Backups"));
        StudentService.AddStudent(Student("500000000090", "CURRENT STUDENT"));
        RestoreOperationResult? restore = null;
        try
        {
            restore = RestoreService.RestoreBackupCore(
                backup.FilePath!, CancellationToken.None, null,
                new RestoreOperationOptions
                {
                    FailureInjector = point =>
                    {
                        if (point is RestoreFailurePoint.AfterDatabaseReplaced or RestoreFailurePoint.DuringRollback)
                        {
                            throw new InjectedRestoreException();
                        }
                    }
                });

            Assert.Equal(RestoreOutcome.RestoreFailedRollbackFailed, restore.Outcome);
            Assert.Contains("SERIOUS RESTORE FAILURE", restore.Message);
            Assert.True(File.Exists(restore.SafetyBackupPath));
            Assert.True(Directory.Exists(restore.RecoveryPath));
        }
        finally
        {
            if (restore?.RecoveryPath is { } recovery && Directory.Exists(recovery))
            {
                Directory.Delete(recovery, recursive: true);
            }
        }
    }

    [Fact]
    public void PreviousSchema1Archive_RemainsRestoreCompatible()
    {
        using var fixture = new TestDatabaseFixture();
        StudentService.AddStudent(Student("500000000100", "LEGACY BACKUP STUDENT"));
        var legacyBackup = CreateLegacySchema1Backup(Path.Combine(fixture.Root, "Legacy"));
        StudentService.AddStudent(Student("500000000101", "CURRENT STUDENT"));

        var restore = RestoreService.RestoreBackup(legacyBackup);

        Assert.True(restore.Success, restore.Message);
        Assert.NotNull(StudentService.GetStudentByLrn("500000000100"));
        Assert.Null(StudentService.GetStudentByLrn("500000000101"));
    }

    [Theory]
    [InlineData(100)]
    [InlineData(500)]
    [InlineData(1000)]
    public async Task ManagedFileFixture_ReportsBackupAndRestorePerformance(int fileCount)
    {
        using var fixture = new TestDatabaseFixture();
        CreateManagedFiles(fileCount);
        StudentService.AddStudent(Student($"6{fileCount:00000000000}", $"FIXTURE {fileCount}"));
        var process = Process.GetCurrentProcess();
        process.Refresh();
        var workingBefore = process.WorkingSet64;
        var privateBefore = process.PrivateMemorySize64;
        var handlesBefore = process.HandleCount;

        var backup = await BackupService.CreateBackupAsync(
            Path.Combine(fixture.Root, "PerformanceBackups"), CancellationToken.None);
        Assert.True(backup.Success, backup.Message);
        var restore = await RestoreService.RestoreBackupAsync(backup.FilePath!, CancellationToken.None);
        Assert.True(restore.Success, restore.Message);

        process.Refresh();
        _output.WriteLine(
            "Files={0}; BackupMs={1:F1}; BackupValidationMs={2:F1}; RestoreValidationMs={3:F1}; " +
            "SafetyBackupMs={4:F1}; StagingMs={5:F1}; CommitMs={6:F1}; RestoreTotalMs={7:F1}; " +
            "WorkingSetMiB={8:F1}->{9:F1}; PrivateMiB={10:F1}->{11:F1}; Handles={12}->{13}",
            fileCount,
            backup.TotalElapsed.TotalMilliseconds,
            backup.ValidationElapsed.TotalMilliseconds,
            restore.ValidationElapsed.TotalMilliseconds,
            restore.SafetyBackupElapsed.TotalMilliseconds,
            restore.StagingElapsed.TotalMilliseconds,
            restore.CommitElapsed.TotalMilliseconds,
            restore.TotalElapsed.TotalMilliseconds,
            ToMib(workingBefore), ToMib(process.WorkingSet64),
            ToMib(privateBefore), ToMib(process.PrivateMemorySize64),
            handlesBefore, process.HandleCount);
    }

    private static Student Student(string lrn, string name)
    {
        return new Student { Lrn = lrn, Fullname = name, RecordStatus = "Active", PhotoStatus = "No Photo" };
    }

    private static void CreateManagedFiles(int count)
    {
        Directory.CreateDirectory(AppStorageService.PhotoOriginalDirectory);
        var payload = Enumerable.Range(0, 512).Select(index => (byte)(index % 251)).ToArray();
        for (var index = 0; index < count; index++)
        {
            File.WriteAllBytes(Path.Combine(AppStorageService.PhotoOriginalDirectory, $"photo-{index:0000}.jpg"), payload);
        }
    }

    private static string WriteManagedFile(string directory, string fileName, string content)
    {
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, fileName);
        File.WriteAllText(path, content);
        return path;
    }

    private static bool DatabaseSnapshotIsValid(string backupPath)
    {
        var temp = Path.Combine(Path.GetTempPath(), $"BackupDbCheck_{Guid.NewGuid():N}.db");
        try
        {
            using var archive = ZipFile.OpenRead(backupPath);
            archive.GetEntry(Path.GetFileName(DatabaseService.DatabasePath))!.ExtractToFile(temp);
            var valid = DatabaseService.IntegrityCheck(temp) && DatabaseService.RequiredTablesExist(temp);
            SqliteConnection.ClearAllPools();
            return valid;
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    private static void ReplaceDatabaseEntryAndUpdateManifest(string backupPath, byte[] databaseBytes)
    {
        using var archive = ZipFile.Open(backupPath, ZipArchiveMode.Update);
        var manifest = BackupService.ReadManifest(archive);
        var databaseName = Path.GetFileName(DatabaseService.DatabasePath);
        archive.GetEntry(databaseName)!.Delete();
        using (var output = archive.CreateEntry(databaseName).Open())
        {
            output.Write(databaseBytes);
        }

        var manifestDatabase = manifest.Files.Single(file => file.Path == databaseName);
        manifestDatabase.SizeBytes = databaseBytes.Length;
        manifestDatabase.Sha256 = Convert.ToHexString(SHA256.HashData(databaseBytes));
        archive.GetEntry(BackupService.ManifestEntryName)!.Delete();
        using var writer = new StreamWriter(archive.CreateEntry(BackupService.ManifestEntryName).Open());
        writer.Write(JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true }));
    }

    private static HashSet<string> RestoreTempDirectories()
    {
        return Directory.EnumerateDirectories(Path.GetTempPath(), "SchoolID_Restore*")
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    private static string CreateLegacySchema1Backup(string destination)
    {
        Directory.CreateDirectory(destination);
        var path = Path.Combine(destination, "SchoolID_Backup_legacy.zip");
        var snapshot = Path.Combine(destination, "legacy.db");
        using (var source = DatabaseService.CreateConnection())
        {
            source.Open();
            using var target = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = snapshot }.ToString());
            target.Open();
            source.BackupDatabase(target);
        }
        SqliteConnection.ClearAllPools();

        var manifest = new BackupManifest
        {
            BackupSchemaVersion = 1,
            CreatedAtUtc = DateTime.UtcNow.ToString("O"),
            DatabaseSchemaVersion = DatabaseService.GetAppliedSchemaVersion()
        };
        using (var archive = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            AddLegacyFile(archive, manifest, snapshot, Path.GetFileName(DatabaseService.DatabasePath));
            AddLegacyDirectory(archive, manifest, AppStorageService.PhotoOriginalDirectory, "Storage/Photos/Original");
            AddLegacyDirectory(archive, manifest, AppStorageService.PhotoProcessedDirectory, "Storage/Photos/Processed");
            AddLegacyDirectory(archive, manifest, AppStorageService.PhotoPreviewDirectory, "Storage/Photos/Previews");
            AddLegacyDirectory(archive, manifest, AppStorageService.PhotoDeletedDirectory, "Storage/Photos/Deleted");
            AddLegacyDirectory(archive, manifest, AppStorageService.SignatureDirectory, "Storage/Signatures");
            AddLegacyDirectory(archive, manifest, AppStorageService.TemplateDirectory, "Templates");
            AddLegacyDirectory(archive, manifest, AppStorageService.TemplateLayoutDirectory, "TemplateLayouts");
            using var writer = new StreamWriter(archive.CreateEntry(BackupService.ManifestEntryName).Open());
            writer.Write(JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true }));
        }

        File.Delete(snapshot);
        return path;
    }

    private static void AddLegacyDirectory(ZipArchive archive, BackupManifest manifest, string source, string archiveRoot)
    {
        if (!Directory.Exists(source)) return;
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(source, file).Replace('\\', '/');
            AddLegacyFile(archive, manifest, file, $"{archiveRoot}/{relative}");
        }
    }

    private static void AddLegacyFile(ZipArchive archive, BackupManifest manifest, string source, string entryName)
    {
        var bytes = File.ReadAllBytes(source);
        using (var output = archive.CreateEntry(entryName, CompressionLevel.Optimal).Open())
        {
            output.Write(bytes);
        }

        manifest.Files.Add(new BackupManifestEntry
        {
            Path = entryName,
            SizeBytes = bytes.Length,
            Sha256 = Convert.ToHexString(SHA256.HashData(bytes))
        });
    }

    private static double ToMib(long bytes) => bytes / 1024d / 1024d;

    private sealed class InlineProgress<T>(Action<T> report) : IProgress<T>
    {
        public void Report(T value) => report(value);
    }

    private sealed class InjectedRestoreException : Exception;
}
