using Microsoft.Data.Sqlite;
using SchoolIdManagementSystem.Services;
using Xunit;

namespace SchoolIdManagementSystem.Tests;

public sealed class AuthenticationTests : IDisposable
{
    private readonly TestDatabaseFixture _fixture = new();

    public void Dispose() => _fixture.Dispose();

    [Fact]
    public void NewPasscode_IsHashedAndNotStoredInPlaintext()
    {
        PasscodeService.SetInitialPasscode("CorrectHorse1", "CorrectHorse1");

        Assert.True(PasscodeService.VerifyForLogin("CorrectHorse1").Success);
        Assert.False(PasscodeService.VerifyForLogin("wrong-pass").Success);
        Assert.Null(SettingsService.GetSetting("SystemPasscode"));
        Assert.NotEqual("CorrectHorse1", SettingsService.GetSetting("SystemPasscodeHash"));
        Assert.False(string.IsNullOrWhiteSpace(SettingsService.GetSetting("SystemPasscodeSalt")));
    }

    [Fact]
    public void LegacyPlaintextPasscode_MigratesAfterSuccessfulVerification()
    {
        SettingsService.SetSetting("SystemPasscode", "legacy-passcode");

        var result = PasscodeService.VerifyForLogin("legacy-passcode");

        Assert.True(result.Success);
        Assert.True(result.MigratedLegacyPasscode);
        Assert.Null(SettingsService.GetSetting("SystemPasscode"));
        Assert.True(PasscodeService.VerifyForLogin("legacy-passcode").Success);
    }

    [Fact]
    public void Lockout_ActivatesAfterRepeatedFailures()
    {
        PasscodeService.SetInitialPasscode("CorrectHorse1", "CorrectHorse1");

        for (var i = 0; i < 5; i++)
        {
            PasscodeService.VerifyForLogin("bad-passcode");
        }

        var result = PasscodeService.VerifyForLogin("CorrectHorse1");
        Assert.False(result.Success);
        Assert.True(result.IsLockedOut);
    }

    [Fact]
    public void Database_ReachesLatestMigrationVersion()
    {
        Assert.Equal(DatabaseService.LatestSchemaVersion, DatabaseService.GetAppliedSchemaVersion());
    }

    [Fact]
    public void CompletedMigrations_DoNotRerun()
    {
        var before = CountMigrations();
        DatabaseService.InitializeDatabase();
        var after = CountMigrations();

        Assert.Equal(before, after);
    }

    private static int CountMigrations()
    {
        using var connection = DatabaseService.CreateConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM SchemaMigrations;";
        return Convert.ToInt32(command.ExecuteScalar());
    }
}
