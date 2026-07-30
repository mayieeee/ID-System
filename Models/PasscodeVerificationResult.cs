namespace SchoolIdManagementSystem.Models;

public sealed class PasscodeVerificationResult
{
    public bool Success { get; init; }
    public bool RequiresSetup { get; init; }
    public bool IsLockedOut { get; init; }
    public bool MigratedLegacyPasscode { get; init; }
    public string Message { get; init; } = string.Empty;
    public TimeSpan? RemainingLockout { get; init; }

    public static PasscodeVerificationResult Ok(bool migrated = false) => new()
    {
        Success = true,
        MigratedLegacyPasscode = migrated,
        Message = migrated ? "Access granted. Your passcode was upgraded securely." : "Access granted."
    };

    public static PasscodeVerificationResult Fail(string message) => new()
    {
        Message = message
    };
}
