using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using Microsoft.Data.Sqlite;
using SchoolIdManagementSystem.Models;

namespace SchoolIdManagementSystem.Services;

public static class RestoreService
{
    public static RestoreOperationResult RestoreBackup(string backupZipPath)
    {
        if (!AdministrativeOperationGuard.TryEnter(out var lease))
        {
            return BusyResult();
        }

        using (lease)
        {
            return RestoreBackupCore(backupZipPath, CancellationToken.None, null, null);
        }
    }

    public static Task<RestoreOperationResult> RestoreBackupAsync(
        string backupZipPath,
        CancellationToken cancellationToken,
        IProgress<AdministrativeOperationProgress>? progress = null)
    {
        return RestoreBackupAsync(backupZipPath, cancellationToken, progress, null);
    }

    internal static Task<RestoreOperationResult> RestoreBackupAsync(
        string backupZipPath,
        CancellationToken cancellationToken,
        IProgress<AdministrativeOperationProgress>? progress,
        RestoreOperationOptions? options)
    {
        if (!AdministrativeOperationGuard.TryEnter(out var lease))
        {
            return Task.FromResult(BusyResult());
        }

        return Task.Run(() =>
        {
            using (lease)
            {
                return RestoreBackupCore(backupZipPath, cancellationToken, progress, options);
            }
        });
    }

    internal static RestoreOperationResult RestoreBackupCore(
        string backupZipPath,
        CancellationToken cancellationToken,
        IProgress<AdministrativeOperationProgress>? progress,
        RestoreOperationOptions? options)
    {
        var totalWatch = Stopwatch.StartNew();
        var correlationId = AuditLogService.NewCorrelationId();
        var stagingDirectory = Path.Combine(Path.GetTempPath(), "SchoolID_Restore_" + Guid.NewGuid().ToString("N"));
        var rollbackDirectory = Path.Combine(Path.GetTempPath(), "SchoolID_RestoreRollback_" + Guid.NewGuid().ToString("N"));
        string? safetyBackupPath = null;
        var commitStarted = false;
        var rollbackSucceeded = false;
        var preserveRollbackDirectory = false;
        var validationElapsed = TimeSpan.Zero;
        var safetyElapsed = TimeSpan.Zero;
        var stagingElapsed = TimeSpan.Zero;
        var commitElapsed = TimeSpan.Zero;

        DiagnosticLogService.Info(nameof(RestoreService), nameof(RestoreBackupCore),
            "Restore validation started.", correlationId);
        try
        {
            Report(progress, options, RestorePhase.Validating, "Validating backup...");
            var validationWatch = Stopwatch.StartNew();
            var validation = BackupService.ValidateBackupCore(backupZipPath, cancellationToken, progress);
            validationWatch.Stop();
            validationElapsed = validationWatch.Elapsed;
            if (validation.Canceled)
            {
                return CanceledBeforeCommit("Restore canceled during backup validation.");
            }

            if (!validation.Success)
            {
                return FailedBeforeCommit(validation.Message);
            }

            cancellationToken.ThrowIfCancellationRequested();
            Report(progress, options, RestorePhase.CreatingSafetyBackup, "Creating verified safety backup...");
            var safetyWatch = Stopwatch.StartNew();
            var safetyBackup = options?.SafetyBackupFactory?.Invoke(
                                   Path.Combine(DatabaseService.DatabaseDirectory, "PreRestoreBackups"),
                                   cancellationToken,
                                   progress)
                               ?? BackupService.CreateSafetyBackup(
                                   Path.Combine(DatabaseService.DatabaseDirectory, "PreRestoreBackups"),
                                   cancellationToken,
                                   progress);
            safetyWatch.Stop();
            safetyElapsed = safetyWatch.Elapsed;
            safetyBackupPath = safetyBackup.FilePath;
            if (safetyBackup.Canceled)
            {
                return CanceledBeforeCommit("Restore canceled while creating the safety backup.");
            }

            if (!safetyBackup.Success || string.IsNullOrWhiteSpace(safetyBackup.FilePath))
            {
                return FailedBeforeCommit("Restore was cancelled because the mandatory safety backup could not be created and validated.");
            }

            cancellationToken.ThrowIfCancellationRequested();
            Directory.CreateDirectory(stagingDirectory);
            Report(progress, options, RestorePhase.Staging, "Extracting backup to staging...");
            var stagingWatch = Stopwatch.StartNew();
            using (var archive = ZipFile.OpenRead(backupZipPath))
            {
                ExtractVerifiedArchive(archive, stagingDirectory, cancellationToken, progress, options);
            }

            cancellationToken.ThrowIfCancellationRequested();
            Report(progress, options, RestorePhase.Verifying, "Checking staged database...");
            var stagedDatabasePath = Path.Combine(stagingDirectory, Path.GetFileName(DatabaseService.DatabasePath));
            if (!File.Exists(stagedDatabasePath) ||
                !DatabaseService.IntegrityCheck(stagedDatabasePath) ||
                !DatabaseService.RequiredTablesExist(stagedDatabasePath))
            {
                return FailedBeforeCommit("Restore was cancelled because the staged database did not pass validation.");
            }

            cancellationToken.ThrowIfCancellationRequested();
            Report(progress, options, RestorePhase.PreparingRollback, "Preparing rollback copy...");
            SnapshotCurrentData(rollbackDirectory, cancellationToken);
            stagingWatch.Stop();
            stagingElapsed = stagingWatch.Elapsed;

            Report(progress, options, RestorePhase.ReadyToCommit, "Restore is ready to commit.");
            options?.FailureInjector?.Invoke(RestoreFailurePoint.BeforeCommit);
            cancellationToken.ThrowIfCancellationRequested();

            commitStarted = true;
            using var protectedCommit = AdministrativeOperationGuard.EnterProtectedRestoreCommit();
            Report(progress, options, RestorePhase.Committing,
                "Restoring application data... Do not close the application.", canCancel: false, isProtectedCommit: true);
            DiagnosticLogService.Info(nameof(RestoreService), nameof(RestoreBackupCore),
                "Protected restore commit started.", correlationId);
            var commitWatch = Stopwatch.StartNew();
            try
            {
                SqliteConnection.ClearAllPools();
                ReplaceFile(stagedDatabasePath, DatabaseService.DatabasePath);
                options?.FailureInjector?.Invoke(RestoreFailurePoint.AfterDatabaseReplaced);

                var replacements = ManagedDirectoryReplacements(stagingDirectory).ToArray();
                for (var index = 0; index < replacements.Length; index++)
                {
                    ReplaceDirectory(replacements[index].Source, replacements[index].Destination);
                    if (index == 0)
                    {
                        options?.FailureInjector?.Invoke(RestoreFailurePoint.AfterFirstDirectoryReplaced);
                    }
                }

                AppStorageService.EnsureStorageFolders();
                Report(progress, options, RestorePhase.VerifyingRestore,
                    "Reinitializing and verifying restored data...", canCancel: false, isProtectedCommit: true);
                DatabaseService.InitializeDatabase();
                if (!DatabaseService.IntegrityCheck() || !DatabaseService.RequiredTablesExist())
                {
                    throw new InvalidDataException("The restored database did not pass post-restore validation.");
                }

                VerifyManagedFiles(backupZipPath);
                commitWatch.Stop();
                commitElapsed = commitWatch.Elapsed;
                totalWatch.Stop();
                DeleteDirectoryBestEffort(rollbackDirectory);
                DiagnosticLogService.Info(nameof(RestoreService), nameof(RestoreBackupCore),
                    "Restore completed and verified.", correlationId);
                AuditLogService.Record("RestoreSucceeded", "Restore", AuditLogService.ResultSuccess,
                    "Restore completed after staged validation, safety backup, and post-restore verification.",
                    correlationId: correlationId);
                Report(progress, options, RestorePhase.Complete, "Restore complete.", canCancel: false);
                return new RestoreOperationResult
                {
                    Outcome = RestoreOutcome.RestoreSucceeded,
                    Message = "Restore completed successfully and was verified. Restart the app if an open page still shows old data.",
                    SafetyBackupPath = safetyBackupPath,
                    ValidationElapsed = validationElapsed,
                    SafetyBackupElapsed = safetyElapsed,
                    StagingElapsed = stagingElapsed,
                    CommitElapsed = commitElapsed,
                    TotalElapsed = totalWatch.Elapsed
                };
            }
            catch (Exception restoreException)
            {
                commitWatch.Stop();
                commitElapsed = commitWatch.Elapsed;
                DiagnosticLogService.Error(nameof(RestoreService), nameof(RestoreBackupCore),
                    "Restore commit failed; rollback started.", correlationId, restoreException);
                Report(progress, options, RestorePhase.RollingBack,
                    "Restore failed. Rolling back previous application data...", canCancel: false, isProtectedCommit: true);
                try
                {
                    options?.FailureInjector?.Invoke(RestoreFailurePoint.DuringRollback);
                    RestoreRollback(rollbackDirectory);
                    DatabaseService.InitializeDatabase();
                    if (!DatabaseService.IntegrityCheck() || !DatabaseService.RequiredTablesExist())
                    {
                        throw new InvalidDataException("Rollback database validation failed.");
                    }

                    rollbackSucceeded = true;
                    DeleteDirectoryBestEffort(rollbackDirectory);
                    AuditLogService.Record("RestoreFailedRolledBack", "Restore", AuditLogService.ResultFailure,
                        "Restore failed during protected commit; previous data was restored and validated.",
                        correlationId: correlationId);
                }
                catch (Exception rollbackException)
                {
                    preserveRollbackDirectory = true;
                    DiagnosticLogService.Error(nameof(RestoreService), nameof(RestoreBackupCore),
                        $"Restore rollback also failed. Recovery copy: {rollbackDirectory}", correlationId, rollbackException);
                }

                totalWatch.Stop();
                return new RestoreOperationResult
                {
                    Outcome = rollbackSucceeded
                        ? RestoreOutcome.RestoreFailedRollbackSucceeded
                        : RestoreOutcome.RestoreFailedRollbackFailed,
                    Message = rollbackSucceeded
                        ? "Restore failed during live replacement, but the previous application data was restored and validated. The verified safety backup was preserved."
                        : $"SERIOUS RESTORE FAILURE: live replacement and rollback both encountered errors. Do not continue normal work. Use the verified safety backup or recovery copy at: {rollbackDirectory}",
                    SafetyBackupPath = safetyBackupPath,
                    RecoveryPath = preserveRollbackDirectory ? rollbackDirectory : null,
                    ValidationElapsed = validationElapsed,
                    SafetyBackupElapsed = safetyElapsed,
                    StagingElapsed = stagingElapsed,
                    CommitElapsed = commitElapsed,
                    TotalElapsed = totalWatch.Elapsed
                };
            }
        }
        catch (OperationCanceledException)
        {
            return CanceledBeforeCommit("Restore canceled before live application data was changed.");
        }
        catch (Exception ex)
        {
            DiagnosticLogService.Error(nameof(RestoreService), nameof(RestoreBackupCore),
                commitStarted ? "Restore failed during protected commit." : "Restore failed before protected commit.",
                correlationId, ex);
            if (commitStarted)
            {
                preserveRollbackDirectory = true;
                totalWatch.Stop();
                return new RestoreOperationResult
                {
                    Outcome = RestoreOutcome.RestoreFailedRollbackFailed,
                    Message = $"SERIOUS RESTORE FAILURE: restore stopped after commit began and recovery could not be confirmed. Recovery copy: {rollbackDirectory}",
                    SafetyBackupPath = safetyBackupPath,
                    RecoveryPath = rollbackDirectory,
                    ValidationElapsed = validationElapsed,
                    SafetyBackupElapsed = safetyElapsed,
                    StagingElapsed = stagingElapsed,
                    CommitElapsed = commitElapsed,
                    TotalElapsed = totalWatch.Elapsed
                };
            }

            return FailedBeforeCommit($"Restore failed before live data replacement: {ex.Message}");
        }
        finally
        {
            DeleteDirectoryBestEffort(stagingDirectory);
            if (!preserveRollbackDirectory)
            {
                DeleteDirectoryBestEffort(rollbackDirectory);
            }
        }

        RestoreOperationResult FailedBeforeCommit(string message)
        {
            totalWatch.Stop();
            DiagnosticLogService.Warning(nameof(RestoreService), nameof(RestoreBackupCore), message, correlationId);
            return new RestoreOperationResult
            {
                Outcome = RestoreOutcome.RestoreFailedBeforeCommit,
                Message = message,
                SafetyBackupPath = safetyBackupPath,
                ValidationElapsed = validationElapsed,
                SafetyBackupElapsed = safetyElapsed,
                StagingElapsed = stagingElapsed,
                TotalElapsed = totalWatch.Elapsed
            };
        }

        RestoreOperationResult CanceledBeforeCommit(string message)
        {
            totalWatch.Stop();
            DiagnosticLogService.Info(nameof(RestoreService), nameof(RestoreBackupCore), message, correlationId);
            return new RestoreOperationResult
            {
                Outcome = RestoreOutcome.RestoreFailedBeforeCommit,
                Canceled = true,
                Message = message,
                SafetyBackupPath = safetyBackupPath,
                ValidationElapsed = validationElapsed,
                SafetyBackupElapsed = safetyElapsed,
                StagingElapsed = stagingElapsed,
                TotalElapsed = totalWatch.Elapsed
            };
        }
    }

    private static void ExtractVerifiedArchive(
        ZipArchive archive,
        string destinationDirectory,
        CancellationToken cancellationToken,
        IProgress<AdministrativeOperationProgress>? progress,
        RestoreOperationOptions? options)
    {
        var manifest = BackupService.ReadManifest(archive);
        if (manifest.BackupSchemaVersion > BackupService.BackupSchemaVersion)
        {
            throw new InvalidDataException("Backup schema version is not compatible.");
        }

        var expected = manifest.Files
            .ToDictionary(file => PathSafetyService.SafeZipEntryPath(file.Path), StringComparer.OrdinalIgnoreCase);
        var actual = archive.Entries
            .Where(entry => !string.Equals(entry.FullName, BackupService.ManifestEntryName, StringComparison.OrdinalIgnoreCase))
            .Select(entry => PathSafetyService.SafeZipEntryPath(entry.FullName))
            .ToArray();
        if (actual.Any(path => !expected.ContainsKey(path)) || expected.Keys.Except(actual, StringComparer.OrdinalIgnoreCase).Any())
        {
            throw new InvalidDataException("Backup contains missing or unexpected files.");
        }

        var index = 0;
        foreach (var expectedFile in expected)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var entry = archive.GetEntry(expectedFile.Key)
                        ?? throw new InvalidDataException("Backup is missing an expected file.");
            if (entry.Length != expectedFile.Value.SizeBytes)
            {
                throw new InvalidDataException("Backup contains a file with an unexpected size.");
            }

            var destinationPath = Path.GetFullPath(Path.Combine(
                destinationDirectory,
                expectedFile.Key.Replace('/', Path.DirectorySeparatorChar)));
            if (!PathSafetyService.IsInside(destinationPath, destinationDirectory))
            {
                throw new InvalidDataException("Backup contains an unsafe file path.");
            }

            Directory.CreateDirectory(Path.GetDirectoryName(destinationPath)!);
            using var source = entry.Open();
            using var destination = File.Create(destinationPath);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = new byte[81920];
            int read;
            while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                destination.Write(buffer, 0, read);
                hash.AppendData(buffer, 0, read);
            }

            var actualHash = Convert.ToHexString(hash.GetHashAndReset());
            if (!string.Equals(actualHash, expectedFile.Value.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException("Backup contains a file with an invalid hash.");
            }

            index++;
            Report(progress, options, RestorePhase.Staging,
                $"Extracting {index:N0} of {expected.Count:N0} files...", index, expected.Count);
            options?.FailureInjector?.Invoke(RestoreFailurePoint.AfterStagedFile);
        }
    }

    private static void SnapshotCurrentData(string rollbackDirectory, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(rollbackDirectory);
        if (File.Exists(DatabaseService.DatabasePath))
        {
            CreateRollbackDatabaseSnapshot(
                Path.Combine(rollbackDirectory, Path.GetFileName(DatabaseService.DatabasePath)));
            cancellationToken.ThrowIfCancellationRequested();
        }

        CopyDirectoryIfExists(AppStorageService.StorageDirectory, Path.Combine(rollbackDirectory, "Storage"), cancellationToken);
        CopyDirectoryIfExists(AppStorageService.TemplateDirectory, Path.Combine(rollbackDirectory, "Templates"), cancellationToken);
        CopyDirectoryIfExists(AppStorageService.TemplateLayoutDirectory, Path.Combine(rollbackDirectory, "TemplateLayouts"), cancellationToken);
    }

    private static void CreateRollbackDatabaseSnapshot(string destinationPath)
    {
        using var source = DatabaseService.CreateConnection();
        source.Open();
        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = destinationPath,
            ForeignKeys = true
        }.ToString();
        using var destination = new SqliteConnection(connectionString);
        destination.Open();
        source.BackupDatabase(destination);
        SqliteConnection.ClearAllPools();
    }

    private static void RestoreRollback(string rollbackDirectory)
    {
        SqliteConnection.ClearAllPools();
        var database = Path.Combine(rollbackDirectory, Path.GetFileName(DatabaseService.DatabasePath));
        if (!File.Exists(database))
        {
            throw new InvalidDataException("Rollback database copy is missing.");
        }

        ReplaceFile(database, DatabaseService.DatabasePath);
        ReplaceDirectory(Path.Combine(rollbackDirectory, "Storage"), AppStorageService.StorageDirectory);
        ReplaceDirectory(Path.Combine(rollbackDirectory, "Templates"), AppStorageService.TemplateDirectory);
        ReplaceDirectory(Path.Combine(rollbackDirectory, "TemplateLayouts"), AppStorageService.TemplateLayoutDirectory);
        AppStorageService.EnsureStorageFolders();
    }

    private static IEnumerable<(string Source, string Destination)> ManagedDirectoryReplacements(string stagingDirectory)
    {
        yield return (Path.Combine(stagingDirectory, "Storage", "Photos", "Original"), AppStorageService.PhotoOriginalDirectory);
        yield return (Path.Combine(stagingDirectory, "Storage", "Photos", "Processed"), AppStorageService.PhotoProcessedDirectory);
        yield return (Path.Combine(stagingDirectory, "Storage", "Photos", "Previews"), AppStorageService.PhotoPreviewDirectory);
        yield return (Path.Combine(stagingDirectory, "Storage", "Photos", "Deleted"), AppStorageService.PhotoDeletedDirectory);
        yield return (Path.Combine(stagingDirectory, "Storage", "Signatures"), AppStorageService.SignatureDirectory);
        yield return (Path.Combine(stagingDirectory, "Templates"), AppStorageService.TemplateDirectory);
        yield return (Path.Combine(stagingDirectory, "TemplateLayouts"), AppStorageService.TemplateLayoutDirectory);
    }

    private static void VerifyManagedFiles(string backupZipPath)
    {
        using var archive = ZipFile.OpenRead(backupZipPath);
        var manifest = BackupService.ReadManifest(archive);
        var databaseName = Path.GetFileName(DatabaseService.DatabasePath);
        foreach (var entry in manifest.Files.Where(file =>
                     !string.Equals(file.Path, databaseName, StringComparison.OrdinalIgnoreCase)))
        {
            var relative = PathSafetyService.SafeZipEntryPath(entry.Path).Replace('/', Path.DirectorySeparatorChar);
            var livePath = Path.GetFullPath(Path.Combine(DatabaseService.DatabaseDirectory, relative));
            if (!PathSafetyService.IsInside(livePath, DatabaseService.DatabaseDirectory) || !File.Exists(livePath))
            {
                throw new InvalidDataException($"Restored managed file is missing: {entry.Path}");
            }

            if (new FileInfo(livePath).Length != entry.SizeBytes)
            {
                throw new InvalidDataException($"Restored managed file size is invalid: {entry.Path}");
            }

            using var stream = File.OpenRead(livePath);
            var hash = Convert.ToHexString(SHA256.HashData(stream));
            if (!string.Equals(hash, entry.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException($"Restored managed file hash is invalid: {entry.Path}");
            }
        }
    }

    private static void ReplaceFile(string sourcePath, string destinationPath)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destinationPath)!);
        File.Copy(sourcePath, destinationPath, overwrite: true);
    }

    private static void ReplaceDirectory(string sourceDirectory, string destinationDirectory)
    {
        if (Directory.Exists(destinationDirectory))
        {
            Directory.Delete(destinationDirectory, recursive: true);
        }

        if (Directory.Exists(sourceDirectory))
        {
            CopyDirectory(sourceDirectory, destinationDirectory, CancellationToken.None);
        }
        else
        {
            Directory.CreateDirectory(destinationDirectory);
        }
    }

    private static void CopyDirectoryIfExists(
        string sourceDirectory,
        string destinationDirectory,
        CancellationToken cancellationToken)
    {
        if (Directory.Exists(sourceDirectory))
        {
            CopyDirectory(sourceDirectory, destinationDirectory, cancellationToken);
        }
    }

    private static void CopyDirectory(
        string sourceDirectory,
        string destinationDirectory,
        CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(destinationDirectory);
        foreach (var directory in Directory.EnumerateDirectories(sourceDirectory, "*", SearchOption.AllDirectories))
        {
            cancellationToken.ThrowIfCancellationRequested();
            Directory.CreateDirectory(Path.Combine(destinationDirectory, Path.GetRelativePath(sourceDirectory, directory)));
        }

        foreach (var file in Directory.EnumerateFiles(sourceDirectory, "*", SearchOption.AllDirectories))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var target = Path.Combine(destinationDirectory, Path.GetRelativePath(sourceDirectory, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            CopyFile(file, target, cancellationToken);
        }
    }

    private static void CopyFile(string source, string destination, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        using var input = File.Open(source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var output = File.Create(destination);
        BackupService.CopyStream(input, output, cancellationToken, null);
    }

    private static void Report(
        IProgress<AdministrativeOperationProgress>? progress,
        RestoreOperationOptions? options,
        RestorePhase phase,
        string message,
        int processed = 0,
        int total = 0,
        bool canCancel = true,
        bool isProtectedCommit = false)
    {
        options?.PhaseObserver?.Invoke(phase);
        progress?.Report(new AdministrativeOperationProgress
        {
            Stage = phase.ToString(),
            Message = message,
            ProcessedFiles = processed,
            TotalFiles = total,
            CanCancel = canCancel,
            IsProtectedCommit = isProtectedCommit
        });
    }

    private static RestoreOperationResult BusyResult()
    {
        return new RestoreOperationResult
        {
            Outcome = RestoreOutcome.RestoreFailedBeforeCommit,
            Message = "Another backup or restore administrative operation is already running."
        };
    }

    private static void DeleteDirectoryBestEffort(string directory)
    {
        try
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
        catch
        {
        }
    }
}

internal sealed class RestoreOperationOptions
{
    public Func<string, CancellationToken, IProgress<AdministrativeOperationProgress>?, BackupOperationResult>? SafetyBackupFactory { get; init; }
    public Action<RestoreFailurePoint>? FailureInjector { get; init; }
    public Action<RestorePhase>? PhaseObserver { get; init; }
}

internal enum RestorePhase
{
    Validating,
    CreatingSafetyBackup,
    Staging,
    Verifying,
    PreparingRollback,
    ReadyToCommit,
    Committing,
    VerifyingRestore,
    RollingBack,
    Complete
}

internal enum RestoreFailurePoint
{
    AfterStagedFile,
    BeforeCommit,
    AfterDatabaseReplaced,
    AfterFirstDirectoryReplaced,
    DuringRollback
}
