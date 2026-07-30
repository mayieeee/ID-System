using System.IO;

namespace SchoolIdManagementSystem.Services;

public static class DiagnosticLogService
{
    private const int RetentionDays = 30;
    private static readonly object SyncRoot = new();

    public static string LogDirectory => Path.Combine(DatabaseService.DatabaseDirectory, "Logs");

    public static void Info(string component, string operation, string message, string? correlationId = null)
    {
        Write("INFO", component, operation, message, correlationId, null);
    }

    public static void Warning(string component, string operation, string message, string? correlationId = null, Exception? exception = null)
    {
        Write("WARN", component, operation, message, correlationId, exception);
    }

    public static void Error(string component, string operation, string message, string? correlationId = null, Exception? exception = null)
    {
        Write("ERROR", component, operation, message, correlationId, exception);
    }

    private static void Write(string severity, string component, string operation, string message, string? correlationId, Exception? exception)
    {
        try
        {
            Directory.CreateDirectory(LogDirectory);
            PruneOldLogs();

            var line = string.Join(" | ", new[]
            {
                DateTime.UtcNow.ToString("O"),
                severity,
                Sanitize(component),
                Sanitize(operation),
                Sanitize(correlationId ?? "-"),
                Sanitize(message),
                exception is null ? "-" : Sanitize($"{exception.GetType().Name}: {exception.Message}")
            });

            lock (SyncRoot)
            {
                File.AppendAllText(Path.Combine(LogDirectory, $"school-id-{DateTime.UtcNow:yyyyMMdd}.log"), line + Environment.NewLine);
            }
        }
        catch
        {
            // Diagnostic logging must never interrupt the user workflow.
        }
    }

    private static string Sanitize(string value)
    {
        return value.ReplaceLineEndings(" ").Replace('|', '/');
    }

    private static void PruneOldLogs()
    {
        try
        {
            var cutoff = DateTime.UtcNow.AddDays(-RetentionDays);
            foreach (var file in Directory.EnumerateFiles(LogDirectory, "school-id-*.log", SearchOption.TopDirectoryOnly)
                         .Select(path => new FileInfo(path))
                         .Where(file => file.LastWriteTimeUtc < cutoff))
            {
                file.Delete();
            }
        }
        catch
        {
            // Log retention is best effort.
        }
    }
}
