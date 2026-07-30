using System.IO;

namespace SchoolIdManagementSystem.Services;

public static class PathSafetyService
{
    public static string GetFullPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new ArgumentException("Path cannot be empty.", nameof(path));
        }

        return Path.GetFullPath(path);
    }

    public static bool IsInside(string candidatePath, string rootPath)
    {
        var candidate = GetFullPath(candidatePath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var root = GetFullPath(rootPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

        return candidate.Equals(root, StringComparison.OrdinalIgnoreCase) ||
               candidate.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    public static void EnsureInsideManagedStorage(string path)
    {
        AppStorageService.EnsureStorageFolders();
        var approvedRoots = new[]
        {
            DatabaseService.DatabaseDirectory,
            AppStorageService.StorageDirectory,
            AppStorageService.TemplateDirectory,
            AppStorageService.TemplateLayoutDirectory,
            BackupService.GetDefaultBackupDestination()
        };

        if (!approvedRoots.Any(root => IsInside(path, root)))
        {
            throw new UnauthorizedAccessException("The selected file path is outside approved application storage.");
        }
    }

    public static string ResolveManagedPath(string path)
    {
        var fullPath = GetFullPath(path);
        EnsureInsideManagedStorage(fullPath);
        return fullPath;
    }

    public static string SafeZipEntryPath(string entryName)
    {
        if (string.IsNullOrWhiteSpace(entryName) ||
            Path.IsPathFullyQualified(entryName) ||
            entryName.Contains("..", StringComparison.Ordinal) ||
            entryName.Contains('\\'))
        {
            throw new InvalidDataException("The backup contains an unsafe file path.");
        }

        var normalized = entryName.Replace('\\', '/').Trim('/');
        if (normalized.Length == 0 || normalized.Split('/').Any(segment => segment is "." or ".." or ""))
        {
            throw new InvalidDataException("The backup contains an unsafe file path.");
        }

        return normalized;
    }
}
