using SchoolIdManagementSystem.Models;

namespace SchoolIdManagementSystem.Services;

public static class SettingsService
{
    public static string? GetSetting(string key)
    {
        return DatabaseService.ExecuteScalar(
            "SELECT SettingValue FROM Settings WHERE SettingKey = @SettingKey LIMIT 1;",
            DatabaseService.Parameter("@SettingKey", key)) as string;
    }

    public static void SetSetting(string key, string? value)
    {
        DatabaseService.ExecuteNonQuery(
            """
            INSERT INTO Settings (SettingKey, SettingValue)
            VALUES (@SettingKey, @SettingValue)
            ON CONFLICT(SettingKey) DO UPDATE SET SettingValue = excluded.SettingValue;
            """,
            DatabaseService.Parameter("@SettingKey", key),
            DatabaseService.Parameter("@SettingValue", value));
    }

    public static List<AppSetting> GetAllSettings()
    {
        var settings = new List<AppSetting>();

        using var connection = DatabaseService.CreateConnection();
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = "SELECT * FROM Settings ORDER BY SettingKey;";

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            settings.Add(new AppSetting
            {
                Id = reader.GetInt32(reader.GetOrdinal("Id")),
                SettingKey = reader.IsDBNull(reader.GetOrdinal("SettingKey")) ? null : reader.GetString(reader.GetOrdinal("SettingKey")),
                SettingValue = reader.IsDBNull(reader.GetOrdinal("SettingValue")) ? null : reader.GetString(reader.GetOrdinal("SettingValue"))
            });
        }

        return settings;
    }
}
