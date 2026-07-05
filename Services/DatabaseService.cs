using System.Data;
using System.IO;
using Microsoft.Data.Sqlite;

namespace SchoolIdManagementSystem.Services;

public static class DatabaseService
{
    public static string DatabaseDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SchoolIDManagement");

    public static string DatabasePath => Path.Combine(DatabaseDirectory, "school_id_system.db");

    public static string ConnectionString => new SqliteConnectionStringBuilder
    {
        DataSource = DatabasePath,
        ForeignKeys = true
    }.ToString();

    public static void InitializeDatabase()
    {
        var isNewDatabase = !File.Exists(DatabasePath);
        Directory.CreateDirectory(DatabaseDirectory);

        using var connection = CreateConnection();
        connection.Open();

        using var transaction = connection.BeginTransaction();
        CreateTables(connection, transaction);
        transaction.Commit();

        SeedDefaults(isNewDatabase);
    }

    public static SqliteConnection CreateConnection()
    {
        return new SqliteConnection(ConnectionString);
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
            "CREATE INDEX IF NOT EXISTS IX_Templates_IsDefault ON Templates(IsDefault);",
            "CREATE INDEX IF NOT EXISTS IX_Templates_IsActive ON Templates(IsActive);"
        };

        foreach (var sql in indexes)
        {
            ExecuteSchemaCommand(connection, transaction, sql);
        }
    }

    private static void SeedDefaults(bool isNewDatabase)
    {
        SeedSetting("SystemPasscode", "admin123");
        UpgradeOldDefaultPasscode();
        SeedSetting("DefaultSchoolYear", "2025-2026");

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

    private static void UpgradeOldDefaultPasscode()
    {
        var currentPasscode = SettingsService.GetSetting("SystemPasscode");
        if (currentPasscode == "1234")
        {
            SettingsService.SetSetting("SystemPasscode", "admin123");
        }
    }
}
