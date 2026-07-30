# Commercial Readiness Checklist

## Security Checks

- [ ] Fresh install requires first-run administrator passcode setup.
- [ ] No known default passcode is accepted on a fresh install.
- [ ] Passcode is stored only as hash, salt, algorithm/version, and iteration count.
- [ ] Legacy plaintext passcode migrates after successful login.
- [ ] Plaintext passcode value is removed after migration.
- [ ] Five failed login attempts trigger temporary lockout.
- [ ] Session timeout returns the user to the access screen.
- [ ] Change passcode requires the current passcode.
- [ ] Passwords do not appear in audit logs, diagnostics, dialogs, screenshots, or sample data.

## Privacy Checks

- [ ] Backup confidentiality warning is visible to users.
- [ ] Audit summaries do not include complete addresses, birth dates, passwords, or full backup contents.
- [ ] Diagnostic logs do not include unnecessary student PII.
- [ ] Test data contains no real student information.
- [ ] Exported audit CSV is stored in a secure location.

## Backup and Restore Checks

- [ ] Backup runs database integrity check before writing ZIP.
- [ ] Backup manifest contains app version, schema version, timestamp, file paths, sizes, and SHA-256 hashes.
- [ ] Modified backup files fail validation.
- [ ] Missing required backup files fail validation.
- [ ] Unsafe ZIP paths are rejected.
- [ ] Restore creates a pre-restore safety backup.
- [ ] Restore uses staging before replacing production data.
- [ ] Restore validates staged database integrity.
- [ ] Failed restore preserves or rolls back previous data.
- [ ] Successful restore returns expected records and files.

## Printing Checks

- [ ] Template preview renders front and back correctly.
- [ ] Print preview generation creates audit records.
- [ ] Direct printing creates print logs and audit records.
- [ ] Missing photo/signature warnings are still shown before printing.
- [ ] Printed ID dimensions match the selected layout.

## Installer Checks

- [ ] Release build succeeds.
- [ ] Publish folder is generated with the expected app executable.
- [ ] Inno Setup script points to the correct publish folder.
- [ ] Installer uses the correct app icon.
- [ ] Installer does not include generated test outputs.
- [ ] Uninstall preserves AppData user data unless explicitly documented otherwise.

## Clean-Machine Installation Test

- [ ] Install on a Windows machine without prior AppData for this app.
- [ ] First-run setup appears.
- [ ] New passcode unlocks the dashboard.
- [ ] Built-in templates are available.
- [ ] Database and storage folders are created.
- [ ] Backup can be created.
- [ ] App restarts successfully.

## Upgrade Test From Previous Database

- [ ] Copy an older database into `%AppData%\SchoolIDManagement`.
- [ ] Start the app.
- [ ] Schema migrations complete.
- [ ] Legacy plaintext passcode works once.
- [ ] Legacy passcode is migrated to secure hash.
- [ ] Existing students, photos, templates, and settings remain usable.
- [ ] Backup and restore still work after upgrade.

## User Acceptance Test

- [ ] Staff can import Excel records.
- [ ] Staff can search and update student records.
- [ ] Staff can add/replace/crop photos.
- [ ] Staff can add/replace signatures.
- [ ] Staff can manage templates.
- [ ] Staff can generate print preview.
- [ ] Staff can print cards.
- [ ] Staff can create a backup.
- [ ] Staff can restore from a verified backup.
- [ ] Staff can review audit logs.
- [ ] Staff can understand lockout and timeout behavior.

## Release Sign-Off

- [ ] Automated tests pass.
- [ ] Debug build passes with 0 errors.
- [ ] Release build passes with 0 errors.
- [ ] Manual test checklist completed.
- [ ] Backup/restore test completed using non-real sample data.
- [ ] Installer test completed.
- [ ] User manual updated.
- [ ] Known limitations accepted by project owner.
- [ ] Release approved by authorized school representative.
