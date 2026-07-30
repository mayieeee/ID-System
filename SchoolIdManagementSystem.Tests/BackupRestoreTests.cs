using System.IO.Compression;
using System.Security.Cryptography;
using SchoolIdManagementSystem.Models;
using SchoolIdManagementSystem.Services;
using Xunit;

namespace SchoolIdManagementSystem.Tests;

public sealed class BackupRestoreTests : IDisposable
{
    private readonly TestDatabaseFixture _fixture = new();

    public void Dispose() => _fixture.Dispose();

    [Fact]
    public void ValidBackup_HasManifestWithHashes()
    {
        var backupFolder = Path.Combine(_fixture.Root, "Backups");
        var result = BackupService.CreateBackup(backupFolder);

        Assert.True(result.Success, result.Message);
        using var archive = ZipFile.OpenRead(result.FilePath!);
        var manifest = BackupService.ReadManifest(archive);

        Assert.Equal(BackupService.BackupSchemaVersion, manifest.BackupSchemaVersion);
        Assert.Contains(manifest.Files, file => file.Path == Path.GetFileName(DatabaseService.DatabasePath));
        Assert.All(manifest.Files, file => Assert.False(string.IsNullOrWhiteSpace(file.Sha256)));
    }

    [Fact]
    public void ModifiedBackup_FailsHashValidation()
    {
        var backupFolder = Path.Combine(_fixture.Root, "Backups");
        var result = BackupService.CreateBackup(backupFolder);
        Assert.True(result.Success, result.Message);

        using (var archive = ZipFile.Open(result.FilePath!, ZipArchiveMode.Update))
        {
            var databaseEntry = archive.GetEntry(Path.GetFileName(DatabaseService.DatabasePath))!;
            databaseEntry.Delete();
            var replacement = archive.CreateEntry(Path.GetFileName(DatabaseService.DatabasePath));
            using var writer = new StreamWriter(replacement.Open());
            writer.Write("tampered");
        }

        var validation = BackupService.ValidateBackup(result.FilePath!);
        Assert.False(validation.Success);
    }

    [Fact]
    public void UnsafeZipPath_IsRejected()
    {
        Assert.Throws<InvalidDataException>(() => PathSafetyService.SafeZipEntryPath("../evil.db"));
        Assert.Throws<InvalidDataException>(() => PathSafetyService.SafeZipEntryPath("C:/evil.db"));
    }

    [Fact]
    public void SuccessfulRestore_UsesBackupRecords()
    {
        StudentService.AddStudent(new Student { Lrn = "100000000001", Fullname = "Test Student One", RecordStatus = "Active" });
        var backupFolder = Path.Combine(_fixture.Root, "Backups");
        var backup = BackupService.CreateBackup(backupFolder);
        Assert.True(backup.Success, backup.Message);

        StudentService.AddStudent(new Student { Lrn = "100000000002", Fullname = "Test Student Two", RecordStatus = "Active" });
        var restore = RestoreService.RestoreBackup(backup.FilePath!);

        Assert.True(restore.Success, restore.Message);
        Assert.NotNull(StudentService.GetStudentByLrn("100000000001"));
        Assert.Null(StudentService.GetStudentByLrn("100000000002"));
    }
}
