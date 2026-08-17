using System.Data;
using System.IO;
using Microsoft.Data.Sqlite;
using SchoolIdManagementSystem.Helpers;

namespace SchoolIdManagementSystem.Services;

public static class DatabaseService
{
    private static string? _databaseDirectoryOverride;

    public const int LatestSchemaVersion = 4;

    // F13 measurements found no practical contention in the guarded desktop workflows.
    // Keep DELETE mode, tolerate brief lock overlap for three seconds, and do not retry commands.
    public const int BusyTimeoutSeconds = 3;
    public const string JournalMode = "delete";

    public static string DatabaseDirectory =>
        _databaseDirectoryOverride ??
        Environment.GetEnvironmentVariable("SCHOOL_ID_SYSTEM_DATA_DIR") ??
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SchoolIDManagement");

    public static string DatabasePath => Path.Combine(DatabaseDirectory, "school_id_system.db");

    public static string ConnectionString => BuildConnectionString(DatabasePath, SqliteOpenMode.ReadWriteCreate, pooling: true);

    public static void UseDatabaseDirectoryForTests(string databaseDirectory)
    {
        _databaseDirectoryOverride = databaseDirectory;
        SqliteConnection.ClearAllPools();
    }

    public static void ClearDatabaseDirectoryOverride()
    {
        _databaseDirectoryOverride = null;
        SqliteConnection.ClearAllPools();
    }

    public static void InitializeDatabase()
    {
        var isNewDatabase = !File.Exists(DatabasePath);
        Directory.CreateDirectory(DatabaseDirectory);

        using var connection = CreateConnection();
        connection.Open();

        try
        {
            ApplyLiveJournalMode(connection);
            using var transaction = connection.BeginTransaction();
            CreateTables(connection, transaction);
            RunMigrations(connection, transaction);
            transaction.Commit();
        }
        catch (Exception ex)
        {
            DiagnosticLogService.Error(nameof(DatabaseService), nameof(InitializeDatabase), "Database initialization or migration failed.", null, ex);
            throw new InvalidOperationException("The local database could not be prepared. Your previous data was left in place. Please contact support or restore from a verified backup.", ex);
        }

        SeedDefaults(isNewDatabase);
    }

    public static SqliteConnection CreateConnection()
    {
        var connection = new SqliteConnection(ConnectionString);
        connection.CreateFunction<string?, string>("student_name_sort_key", StudentNameSorter.SortKey);
        connection.CreateCollation(
            "ORDINAL_NOCASE",
            (left, right) => StringComparer.OrdinalIgnoreCase.Compare(left, right));
        connection.CreateCollation(
            "DOTNET_CURRENT",
            (left, right) => StringComparer.CurrentCulture.Compare(left, right));
        return connection;
    }

    internal static SqliteConnection CreateValidationConnection(string databasePath)
    {
        return new SqliteConnection(BuildConnectionString(databasePath, SqliteOpenMode.ReadOnly, pooling: false));
    }

    internal static SqliteConnection CreateSnapshotDestinationConnection(string databasePath)
    {
        return new SqliteConnection(BuildConnectionString(databasePath, SqliteOpenMode.ReadWriteCreate, pooling: false));
    }

    public static string GetDatabaseStatusMessage()
    {
        return File.Exists(DatabasePath)
            ? $"Database ready: {DatabasePath}"
            : $"Database not found: {DatabasePath}";
    }

    public static bool TestConnection()
    {
        try
        {
            using var connection = CreateConnection();
            connection.Open();

            using var command = connection.CreateCommand();
            command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table';";
            var tableCount = Convert.ToInt32(command.ExecuteScalar());

            return tableCount >= 7;
        }
        catch
        {
            return false;
        }
    }

    internal static int ExecuteNonQuery(string sql, params SqliteParameter[] parameters)
    {
        try
        {
            using var connection = CreateConnection();
            connection.Open();

            using var command = connection.CreateCommand();
            command.CommandText = sql;
            command.Parameters.AddRange(parameters);

            return command.ExecuteNonQuery();
        }
        catch (SqliteException ex)
        {
            throw new InvalidOperationException($"Database command failed: {ex.Message}", ex);
        }
    }

    internal static object? ExecuteScalar(string sql, params SqliteParameter[] parameters)
    {
        try
        {
            using var connection = CreateConnection();
            connection.Open();

            using var command = connection.CreateCommand();
            command.CommandText = sql;
            command.Parameters.AddRange(parameters);

            return command.ExecuteScalar();
        }
        catch (SqliteException ex)
        {
            throw new InvalidOperationException($"Database query failed: {ex.Message}", ex);
        }
    }

    internal static SqliteParameter Parameter(string name, object? value)
    {
        return new SqliteParameter(name, value ?? DBNull.Value);
    }

    private static void CreateTables(SqliteConnection connection, SqliteTransaction transaction)
    {
        ExecuteSchemaCommand(connection, transaction, """
            CREATE TABLE IF NOT EXISTS Students (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Lrn TEXT UNIQUE NOT NULL,
                Fullname TEXT NOT NULL,
                Address TEXT,
                Sex TEXT,
                BirthDate TEXT,
                TrackCode TEXT,
                Guardian TEXT,
                Year1 TEXT,
                Y1Section TEXT,
                Year2 TEXT,
                Y2Section TEXT,
                Year3 TEXT,
                Y3Section TEXT,
                Year4 TEXT,
                Y4Section TEXT,
                SchoolYear TEXT,
                PhotoOriginalPath TEXT,
                PhotoProcessedPath TEXT,
                PhotoPreviewPath TEXT,
                SignaturePath TEXT,
                PhotoStatus TEXT DEFAULT 'No Photo',
                RecordStatus TEXT DEFAULT 'Active',
                CreatedAt TEXT,
                UpdatedAt TEXT
            );
            """);

        EnsureColumn(connection, transaction, "Students", "Year3", "TEXT");
        EnsureColumn(connection, transaction, "Students", "Y3Section", "TEXT");
        EnsureColumn(connection, transaction, "Students", "Year4", "TEXT");
        EnsureColumn(connection, transaction, "Students", "Y4Section", "TEXT");
        EnsureColumn(connection, transaction, "Students", "PhotoPreviewPath", "TEXT");
        EnsureColumn(connection, transaction, "Students", "SignaturePath", "TEXT");
        NormalizePhotoStatuses(connection, transaction);

        ExecuteSchemaCommand(connection, transaction, """
            CREATE TABLE IF NOT EXISTS ImportLogs (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                FileName TEXT,
                SchoolYear TEXT,
                TotalRows INTEGER,
                SuccessfulImports INTEGER,
                Duplicates INTEGER,
                Errors INTEGER,
                ImportedAt TEXT
            );
            """);

        ExecuteSchemaCommand(connection, transaction, """
            CREATE TABLE IF NOT EXISTS PhotoLogs (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                StudentLrn TEXT,
                OriginalFileName TEXT,
                OriginalPath TEXT,
                ProcessedPath TEXT,
                Status TEXT,
                WarningMessage TEXT,
                ApprovedAt TEXT
            );
            """);

        ExecuteSchemaCommand(connection, transaction, """
            CREATE TABLE IF NOT EXISTS PrintLogs (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                StudentLrn TEXT,
                StudentName TEXT,
                Facilitator TEXT,
                TemplateUsed TEXT,
                PrintType TEXT,
                IdsPerPage INTEGER,
                PrintedAt TEXT
            );
            """);

        ExecuteSchemaCommand(connection, transaction, """
            CREATE TABLE IF NOT EXISTS Templates (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                TemplateName TEXT NOT NULL,
                TemplateCategory TEXT,
                FrontImagePath TEXT NOT NULL,
                BackImagePath TEXT NOT NULL,
                FrontLayoutJsonPath TEXT NOT NULL,
                BackLayoutJsonPath TEXT NOT NULL,
                IsDefault INTEGER DEFAULT 0,
                IsActive INTEGER DEFAULT 1,
                CreatedAt TEXT,
                UpdatedAt TEXT
            );
            """);
        EnsureColumn(connection, transaction, "Templates", "TemplateCategory", "TEXT");
        EnsureColumn(connection, transaction, "Templates", "FrontImagePath", "TEXT");
        EnsureColumn(connection, transaction, "Templates", "BackImagePath", "TEXT");
        EnsureColumn(connection, transaction, "Templates", "FrontLayoutJsonPath", "TEXT");
        EnsureColumn(connection, transaction, "Templates", "BackLayoutJsonPath", "TEXT");
        EnsureColumn(connection, transaction, "Templates", "IsDefault", "INTEGER DEFAULT 0");
        EnsureColumn(connection, transaction, "Templates", "IsActive", "INTEGER DEFAULT 1");
        EnsureColumn(connection, transaction, "Templates", "CreatedAt", "TEXT");
        EnsureColumn(connection, transaction, "Templates", "UpdatedAt", "TEXT");

        ExecuteSchemaCommand(connection, transaction, """
            CREATE TABLE IF NOT EXISTS Settings (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                SettingKey TEXT UNIQUE,
                SettingValue TEXT
            );
            """);

        ExecuteSchemaCommand(connection, transaction, """
            CREATE TABLE IF NOT EXISTS SchemaMigrations (
                Version INTEGER PRIMARY KEY,
                Name TEXT NOT NULL,
                AppliedAtUtc TEXT NOT NULL
            );
            """);

        ExecuteSchemaCommand(connection, transaction, """
            CREATE TABLE IF NOT EXISTS AuditLogs (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                TimestampUtc TEXT NOT NULL,
                EventType TEXT NOT NULL,
                Category TEXT NOT NULL,
                Result TEXT NOT NULL,
                EntityType TEXT,
                EntityId TEXT,
                Actor TEXT NOT NULL,
                Summary TEXT NOT NULL,
                CorrelationId TEXT NOT NULL
            );
            """);

        ExecuteSchemaCommand(connection, transaction, """
            CREATE TABLE IF NOT EXISTS Facilitators (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Name TEXT,
                Department TEXT
            );
            """);

        CreateIndexes(connection, transaction);
    }

    private static void ExecuteSchemaCommand(SqliteConnection connection, SqliteTransaction transaction, string sql)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private static void EnsureColumn(SqliteConnection connection, SqliteTransaction transaction, string tableName, string columnName, string columnType)
    {
        using var checkCommand = connection.CreateCommand();
        checkCommand.Transaction = transaction;
        checkCommand.CommandText = $"PRAGMA table_info({tableName});";

        using var reader = checkCommand.ExecuteReader();
        while (reader.Read())
        {
            if (string.Equals(reader.GetString(1), columnName, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
        }

        using var alterCommand = connection.CreateCommand();
        alterCommand.Transaction = transaction;
        alterCommand.CommandText = $"ALTER TABLE {tableName} ADD COLUMN {columnName} {columnType};";
        alterCommand.ExecuteNonQuery();
    }

    private static void NormalizePhotoStatuses(SqliteConnection connection, SqliteTransaction transaction)
    {
        ExecuteSchemaCommand(connection, transaction, """
            UPDATE Students
            SET PhotoStatus = CASE
                WHEN PhotoStatus IS NULL OR TRIM(PhotoStatus) = '' OR PhotoStatus = 'Missing Photo' THEN 'No Photo'
                WHEN PhotoStatus IN ('Auto-Cropped', 'Approved') THEN 'Cropped'
                WHEN PhotoStatus IN ('Needs Review', 'Manual Crop Needed', 'Failed', 'Ready for Crop') THEN 'Needs Manual Fix'
                WHEN PhotoStatus = 'Manual-Cropped' THEN 'Manual'
                ELSE PhotoStatus
            END;
            """);
    }

    private static void CreateIndexes(SqliteConnection connection, SqliteTransaction transaction)
    {
        var indexes = new[]
        {
            "CREATE INDEX IF NOT EXISTS IX_Students_Lrn ON Students(Lrn);",
            "CREATE INDEX IF NOT EXISTS IX_Students_Fullname ON Students(Fullname);",
            "CREATE INDEX IF NOT EXISTS IX_Students_SchoolYear ON Students(SchoolYear);",
            "CREATE INDEX IF NOT EXISTS IX_Students_Year1 ON Students(Year1);",
            "CREATE INDEX IF NOT EXISTS IX_Students_Y1Section ON Students(Y1Section);",
            "CREATE INDEX IF NOT EXISTS IX_Students_Year2 ON Students(Year2);",
            "CREATE INDEX IF NOT EXISTS IX_Students_Y2Section ON Students(Y2Section);",
            "CREATE INDEX IF NOT EXISTS IX_Students_PhotoStatus ON Students(PhotoStatus);",
            "CREATE INDEX IF NOT EXISTS IX_PhotoLogs_StudentLrn_Id ON PhotoLogs(StudentLrn, Id DESC);",
            "CREATE INDEX IF NOT EXISTS IX_Templates_IsDefault ON Templates(IsDefault);",
            "CREATE INDEX IF NOT EXISTS IX_Templates_IsActive ON Templates(IsActive);",
            "CREATE INDEX IF NOT EXISTS IX_AuditLogs_TimestampUtc ON AuditLogs(TimestampUtc);",
            "CREATE INDEX IF NOT EXISTS IX_AuditLogs_EventType ON AuditLogs(EventType);",
            "CREATE INDEX IF NOT EXISTS IX_AuditLogs_Result ON AuditLogs(Result);",
            "CREATE INDEX IF NOT EXISTS IX_SchemaMigrations_Version ON SchemaMigrations(Version);"
        };

        foreach (var sql in indexes)
        {
            ExecuteSchemaCommand(connection, transaction, sql);
        }
    }

    private static void SeedDefaults(bool isNewDatabase)
    {
        SeedSetting("DefaultSchoolYear", "2025-2026");
        SeedSetting("InactivityTimeoutMinutes", PasscodeService.DefaultInactivityTimeoutMinutes.ToString());

        if (isNewDatabase || Convert.ToInt32(ExecuteScalar("SELECT COUNT(*) FROM Facilitators;")) == 0)
        {
            FacilitatorService.AddFacilitator("ID Facilitator", "Registrar");
            FacilitatorService.AddFacilitator("School Admin", "Administration");
        }

        TemplateService.EnsureBuiltInTemplateFiles();

        if (isNewDatabase || Convert.ToInt32(ExecuteScalar("SELECT COUNT(*) FROM Templates;")) == 0)
        {
            var now = DateTime.UtcNow.ToString("O");
            var current = TemplateService.CreateBuiltInTemplate("Current Template", "Built-in Fixed Template", isDefault: true);
            var proposed = TemplateService.CreateBuiltInTemplate("Proposed Template", "Built-in Fixed Template", isDefault: false);
            TemplateService.AddTemplate(current.TemplateName, current.TemplateCategory, current.FrontImagePath, current.BackImagePath, current.FrontLayoutJsonPath, current.BackLayoutJsonPath, current.IsDefault == 1, now);
            TemplateService.AddTemplate(proposed.TemplateName, proposed.TemplateCategory, proposed.FrontImagePath, proposed.BackImagePath, proposed.FrontLayoutJsonPath, proposed.BackLayoutJsonPath, proposed.IsDefault == 1, now);
        }
    }

    private static void SeedSetting(string key, string value)
    {
        ExecuteNonQuery(
            """
            INSERT OR IGNORE INTO Settings (SettingKey, SettingValue)
            VALUES (@SettingKey, @SettingValue);
            """,
            Parameter("@SettingKey", key),
            Parameter("@SettingValue", value));
    }

    public static int GetAppliedSchemaVersion()
    {
        var value = ExecuteScalar("SELECT COALESCE(MAX(Version), 0) FROM SchemaMigrations;");
        return Convert.ToInt32(value);
    }

    public static bool IntegrityCheck(string? databasePath = null)
    {
        using var connection = CreateValidationConnection(databasePath ?? DatabasePath);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA integrity_check;";
        return string.Equals(Convert.ToString(command.ExecuteScalar()), "ok", StringComparison.OrdinalIgnoreCase);
    }

    public static bool RequiredTablesExist(string? databasePath = null)
    {
        var requiredTables = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Students",
            "Settings",
            "Templates",
            "ImportLogs",
            "PhotoLogs",
            "PrintLogs",
            "Facilitators",
            "SchemaMigrations",
            "AuditLogs"
        };

        using var connection = CreateValidationConnection(databasePath ?? DatabasePath);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table';";
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            requiredTables.Remove(reader.GetString(0));
        }

        return requiredTables.Count == 0;
    }

    private static string BuildConnectionString(string databasePath, SqliteOpenMode mode, bool pooling)
    {
        return new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            ForeignKeys = true,
            DefaultTimeout = BusyTimeoutSeconds,
            Mode = mode,
            Pooling = pooling
        }.ToString();
    }

    private static void ApplyLiveJournalMode(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA journal_mode=DELETE;";
        var actualMode = Convert.ToString(command.ExecuteScalar());
        if (!string.Equals(actualMode, JournalMode, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"The database journal mode could not be set to the required '{JournalMode}' policy. SQLite reported '{actualMode ?? "unknown"}'.");
        }
    }

    private static void RunMigrations(SqliteConnection connection, SqliteTransaction transaction)
    {
        ApplyMigration(connection, transaction, 1, "Baseline schema tracking", static (conn, tx) =>
        {
            // Existing CREATE TABLE/EnsureColumn startup logic prepares the baseline schema.
        });

        ApplyMigration(connection, transaction, 2, "Secure passcode settings", static (conn, tx) =>
        {
            ExecuteSchemaCommand(conn, tx, "INSERT OR IGNORE INTO Settings (SettingKey, SettingValue) VALUES ('InactivityTimeoutMinutes', '15');");
            ExecuteSchemaCommand(conn, tx, "DELETE FROM Settings WHERE SettingKey = 'SystemPasscode' AND SettingValue IN ('admin123', '1234');");
        });

        ApplyMigration(connection, transaction, 3, "Audit log indexes", static (conn, tx) =>
        {
            ExecuteSchemaCommand(conn, tx, "CREATE INDEX IF NOT EXISTS IX_AuditLogs_Category ON AuditLogs(Category);");
            ExecuteSchemaCommand(conn, tx, "CREATE INDEX IF NOT EXISTS IX_AuditLogs_CorrelationId ON AuditLogs(CorrelationId);");
        });

        ApplyMigration(connection, transaction, 4, "Latest photo log lookup index", static (conn, tx) =>
        {
            ExecuteSchemaCommand(conn, tx, "CREATE INDEX IF NOT EXISTS IX_PhotoLogs_StudentLrn_Id ON PhotoLogs(StudentLrn, Id DESC);");
        });
    }

    private static void ApplyMigration(SqliteConnection connection, SqliteTransaction transaction, int version, string name, Action<SqliteConnection, SqliteTransaction> apply)
    {
        using var checkCommand = connection.CreateCommand();
        checkCommand.Transaction = transaction;
        checkCommand.CommandText = "SELECT COUNT(*) FROM SchemaMigrations WHERE Version = @Version;";
        checkCommand.Parameters.Add(Parameter("@Version", version));
        if (Convert.ToInt32(checkCommand.ExecuteScalar()) > 0)
        {
            return;
        }

        apply(connection, transaction);

        using var insertCommand = connection.CreateCommand();
        insertCommand.Transaction = transaction;
        insertCommand.CommandText = """
            INSERT INTO SchemaMigrations (Version, Name, AppliedAtUtc)
            VALUES (@Version, @Name, @AppliedAtUtc);
            """;
        insertCommand.Parameters.Add(Parameter("@Version", version));
        insertCommand.Parameters.Add(Parameter("@Name", name));
        insertCommand.Parameters.Add(Parameter("@AppliedAtUtc", DateTime.UtcNow.ToString("O")));
        insertCommand.ExecuteNonQuery();
    }
}
