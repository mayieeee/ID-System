# Commercial Hardening Phase 1 Notes

## First-Run Passcode Setup

Fresh installations no longer use a known default passcode. When no secure passcode hash and no legacy passcode exist, the access screen opens in first-run setup mode and requires a new administrator passcode plus confirmation.

Current minimum length: 8 characters.

The app stores only:

- Password hash.
- Random salt.
- Hash algorithm/version.
- Iteration count.

The passcode itself is not stored in the database, audit logs, diagnostics, or dialogs.

## Changing the Passcode

Open `Settings > Access`.

To change the passcode:

1. Enter the current passcode.
2. Enter the new passcode.
3. Confirm the new passcode.
4. Set the session timeout minutes if needed.
5. Click `Change Passcode`.

The current passcode is required before any change is accepted.

## Temporary Login Lockout

Five failed login attempts trigger a temporary lockout. The user sees a friendly message without internal security details. Successful login resets the failed-attempt counter.

## Session Timeout

The app returns to the access screen after inactivity.

Default timeout: 15 minutes.

The timeout can be changed in `Settings > Access`.

## Legacy Passcode Migration

Existing installations that already have a plaintext `SystemPasscode` can still use that passcode once. After successful verification, the app stores a PBKDF2-SHA256 hash and removes the plaintext value.

The known old defaults `admin123` and `1234` are not seeded. During migration startup, those known default values are removed instead of preserved.

## Audit Logs

The app now has an `AuditLogs` database table and an authenticated `Audit Log` screen.

Audit records include:

- UTC timestamp.
- Event type.
- Category.
- Result.
- Entity type and entity ID when practical.
- Windows username or local operator identifier.
- Non-sensitive summary.
- Correlation ID for grouped operations.

Audit logs intentionally avoid passwords, complete student addresses, birth dates, and full backup contents.

The Audit Log screen supports:

- Date filtering.
- Event filtering.
- Result filtering.
- Text search.
- Read-only event details.
- CSV export with a privacy warning.

## Backup Confidentiality

Normal ZIP backups are not encrypted.

Backup files may contain:

- SQLite database.
- Student records.
- Student photos.
- Signatures.
- Templates.
- Template layout files.

Store backups only in secure locations such as encrypted drives or protected school storage.

## Safe Backup Behavior

Before creating a backup, the app runs SQLite `PRAGMA integrity_check`.

The backup manifest now includes:

- Backup schema version.
- Application name/version.
- Creation timestamp.
- Database schema version.
- Confidentiality notice.
- Expected relative file paths.
- File sizes.
- SHA-256 hashes.

Only managed AppData storage folders are included.

## Safe Restore Behavior

Restore is staged before production data is replaced.

The restore process:

1. Validates the selected ZIP.
2. Creates an automatic pre-restore safety backup.
3. Extracts into a unique temporary staging folder.
4. Rejects unsafe ZIP paths.
5. Verifies manifest entries, file sizes, and SHA-256 hashes.
6. Checks backup schema compatibility.
7. Runs SQLite integrity checking against the staged database.
8. Confirms required tables exist.
9. Replaces production data only after validation succeeds.
10. Rolls back from a temporary snapshot if replacement fails.
11. Cleans staging folders on success or failure when possible.

## Recovery After Failed Restore

If restore fails, the app returns a user-friendly message and writes technical details to the diagnostic log.

The app attempts to preserve or roll back to the previous data. A pre-restore backup is also created before replacement.

## Database Location

Production database:

```text
%AppData%\SchoolIDManagement\school_id_system.db
```

Managed storage folders are under:

```text
%AppData%\SchoolIDManagement\
```

## Diagnostic Log Location

Diagnostic logs are stored under:

```text
%AppData%\SchoolIDManagement\Logs
```

Logs include:

- Timestamp.
- Severity.
- Component.
- Operation.
- Correlation ID.
- Non-sensitive message.
- Exception type/message when needed.

Passwords and unnecessary student PII must not be written to diagnostics.

Log retention is currently 30 days.

## Schema Migration Process

The app now maintains a `SchemaMigrations` table.

Each migration has:

- Sequential version.
- Name.
- Applied UTC timestamp.

Current latest schema version: 3.

New tables added:

- `SchemaMigrations`
- `AuditLogs`

New/updated settings:

- `SystemPasscodeHash`
- `SystemPasscodeSalt`
- `SystemPasscodeHashAlgorithm`
- `SystemPasscodeIterations`
- `LoginFailedAttempts`
- `LoginLockoutUntilUtc`
- `InactivityTimeoutMinutes`

## Test Execution

Run the automated test project:

```powershell
dotnet test SchoolIdManagementSystem.Tests\SchoolIdManagementSystem.Tests.csproj
```

Run the application build:

```powershell
dotnet build
```

Run a release build:

```powershell
dotnet build -c Release
```

Tests use temporary databases and temporary storage folders, not the real AppData database.

## Known Limitations

- Single-computer operation.
- No multi-user account system yet.
- No role-based authorization yet.
- No cloud synchronization.
- No application-level SQLite encryption yet.
- Normal ZIP backups are not encrypted.
- Audit logs identify the Windows user/local operator, not a named in-app user account.
- Some existing workflows still rely on broad UI-level manual validation and need more automated tests over time.
