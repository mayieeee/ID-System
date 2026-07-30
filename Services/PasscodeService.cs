using System.Security.Cryptography;
using SchoolIdManagementSystem.Models;

namespace SchoolIdManagementSystem.Services;

public static class PasscodeService
{
    public const int MinimumPasscodeLength = 8;
    public const int DefaultInactivityTimeoutMinutes = 15;
    private const string HashSettingKey = "SystemPasscodeHash";
    private const string SaltSettingKey = "SystemPasscodeSalt";
    private const string AlgorithmSettingKey = "SystemPasscodeHashAlgorithm";
    private const string IterationsSettingKey = "SystemPasscodeIterations";
    private const string LegacyPasscodeSettingKey = "SystemPasscode";
    private const string FailedAttemptsSettingKey = "LoginFailedAttempts";
    private const string LockoutUntilSettingKey = "LoginLockoutUntilUtc";
    private const string InactivityTimeoutSettingKey = "InactivityTimeoutMinutes";
    private const string Algorithm = "PBKDF2-SHA256";
    private const int SaltBytes = 32;
    private const int HashBytes = 32;
    private const int Iterations = 210_000;
    private const int MaxFailedAttempts = 5;
    private static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(5);

    public static bool RequiresFirstRunSetup()
    {
        return string.IsNullOrWhiteSpace(SettingsService.GetSetting(HashSettingKey)) &&
               string.IsNullOrWhiteSpace(SettingsService.GetSetting(LegacyPasscodeSettingKey));
    }

    public static int GetInactivityTimeoutMinutes()
    {
        var saved = SettingsService.GetSetting(InactivityTimeoutSettingKey);
        return int.TryParse(saved, out var minutes) && minutes >= 1 ? minutes : DefaultInactivityTimeoutMinutes;
    }

    public static void SetInactivityTimeoutMinutes(int minutes)
    {
        SettingsService.SetSetting(InactivityTimeoutSettingKey, Math.Max(1, minutes).ToString());
        AuditLogService.Record("SettingsChanged", "Security", AuditLogService.ResultSuccess, "Inactivity timeout setting changed.");
    }

    public static void SetInitialPasscode(string passcode, string confirmation)
    {
        ValidateNewPasscode(passcode, confirmation);
        StorePasscodeHash(passcode);
        SettingsService.SetSetting(LegacyPasscodeSettingKey, null);
        ResetFailedAttempts();
        AuditLogService.Record("PasscodeSetup", "Security", AuditLogService.ResultSuccess, "Initial administrator passcode was configured.");
    }

    public static PasscodeVerificationResult VerifyForLogin(string passcode)
    {
        if (RequiresFirstRunSetup())
        {
            return new PasscodeVerificationResult
            {
                RequiresSetup = true,
                Message = "Create an administrator passcode before opening the system."
            };
        }

        var lockoutUntil = GetLockoutUntilUtc();
        if (lockoutUntil is not null && lockoutUntil.Value > DateTime.UtcNow)
        {
            return new PasscodeVerificationResult
            {
                IsLockedOut = true,
                RemainingLockout = lockoutUntil.Value - DateTime.UtcNow,
                Message = "Too many incorrect attempts. Please wait before trying again."
            };
        }

        if (VerifyStoredHash(passcode))
        {
            ResetFailedAttempts();
            return PasscodeVerificationResult.Ok();
        }

        var legacyPasscode = SettingsService.GetSetting(LegacyPasscodeSettingKey);
        if (!string.IsNullOrWhiteSpace(legacyPasscode) && FixedTimeEquals(passcode, legacyPasscode))
        {
            StorePasscodeHash(passcode);
            SettingsService.SetSetting(LegacyPasscodeSettingKey, null);
            ResetFailedAttempts();
            AuditLogService.Record("LegacyPasscodeMigrated", "Security", AuditLogService.ResultSuccess, "Legacy plaintext passcode was migrated to a secure hash.");
            return PasscodeVerificationResult.Ok(migrated: true);
        }

        RegisterFailedAttempt();
        return PasscodeVerificationResult.Fail("Incorrect passcode. Please try again.");
    }

    public static void ChangePasscode(string currentPasscode, string newPasscode, string confirmation)
    {
        var verification = VerifyForLogin(currentPasscode);
        if (!verification.Success)
        {
            AuditLogService.Record("PasscodeChange", "Security", AuditLogService.ResultFailure, "Passcode change rejected because the current passcode was not verified.");
            throw new InvalidOperationException("The current passcode is incorrect.");
        }

        ValidateNewPasscode(newPasscode, confirmation);
        StorePasscodeHash(newPasscode);
        SettingsService.SetSetting(LegacyPasscodeSettingKey, null);
        ResetFailedAttempts();
        AuditLogService.Record("PasscodeChange", "Security", AuditLogService.ResultSuccess, "Administrator passcode was changed.");
    }

    private static void ValidateNewPasscode(string passcode, string confirmation)
    {
        if (string.IsNullOrWhiteSpace(passcode) || passcode.Length < MinimumPasscodeLength)
        {
            throw new ArgumentException($"Passcode must be at least {MinimumPasscodeLength} characters long.");
        }

        if (!string.Equals(passcode, confirmation, StringComparison.Ordinal))
        {
            throw new ArgumentException("The new passcode and confirmation do not match.");
        }
    }

    private static bool VerifyStoredHash(string passcode)
    {
        var storedHash = SettingsService.GetSetting(HashSettingKey);
        var storedSalt = SettingsService.GetSetting(SaltSettingKey);
        var iterationsText = SettingsService.GetSetting(IterationsSettingKey);
        var algorithm = SettingsService.GetSetting(AlgorithmSettingKey);

        if (string.IsNullOrWhiteSpace(storedHash) ||
            string.IsNullOrWhiteSpace(storedSalt) ||
            !int.TryParse(iterationsText, out var iterations) ||
            !string.Equals(algorithm, Algorithm, StringComparison.Ordinal))
        {
            return false;
        }

        var salt = Convert.FromBase64String(storedSalt);
        var expectedHash = Convert.FromBase64String(storedHash);
        var actualHash = Rfc2898DeriveBytes.Pbkdf2(passcode, salt, iterations, HashAlgorithmName.SHA256, expectedHash.Length);
        return CryptographicOperations.FixedTimeEquals(actualHash, expectedHash);
    }

    private static bool FixedTimeEquals(string left, string right)
    {
        var leftBytes = System.Text.Encoding.UTF8.GetBytes(left);
        var rightBytes = System.Text.Encoding.UTF8.GetBytes(right);
        var maxLength = Math.Max(leftBytes.Length, rightBytes.Length);
        var paddedLeft = new byte[maxLength];
        var paddedRight = new byte[maxLength];
        Buffer.BlockCopy(leftBytes, 0, paddedLeft, 0, leftBytes.Length);
        Buffer.BlockCopy(rightBytes, 0, paddedRight, 0, rightBytes.Length);
        return leftBytes.Length == rightBytes.Length &&
               CryptographicOperations.FixedTimeEquals(paddedLeft, paddedRight);
    }

    private static void StorePasscodeHash(string passcode)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltBytes);
        var hash = Rfc2898DeriveBytes.Pbkdf2(passcode, salt, Iterations, HashAlgorithmName.SHA256, HashBytes);

        SettingsService.SetSetting(HashSettingKey, Convert.ToBase64String(hash));
        SettingsService.SetSetting(SaltSettingKey, Convert.ToBase64String(salt));
        SettingsService.SetSetting(AlgorithmSettingKey, Algorithm);
        SettingsService.SetSetting(IterationsSettingKey, Iterations.ToString());
    }

    private static void RegisterFailedAttempt()
    {
        var attempts = int.TryParse(SettingsService.GetSetting(FailedAttemptsSettingKey), out var saved) ? saved + 1 : 1;
        SettingsService.SetSetting(FailedAttemptsSettingKey, attempts.ToString());

        if (attempts >= MaxFailedAttempts)
        {
            SettingsService.SetSetting(LockoutUntilSettingKey, DateTime.UtcNow.Add(LockoutDuration).ToString("O"));
        }
    }

    private static void ResetFailedAttempts()
    {
        SettingsService.SetSetting(FailedAttemptsSettingKey, "0");
        SettingsService.SetSetting(LockoutUntilSettingKey, null);
    }

    private static DateTime? GetLockoutUntilUtc()
    {
        return DateTime.TryParse(SettingsService.GetSetting(LockoutUntilSettingKey), out var parsed)
            ? parsed.ToUniversalTime()
            : null;
    }
}
