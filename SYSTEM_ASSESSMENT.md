# School ID Management System Assessment

## 1. System Summary

The School ID Management and Printing System is a Windows desktop application built with .NET 8 and WPF. It is designed for local school ID workflows: importing student records from Excel, managing student photos and signatures, cropping/processing ID photos, managing fixed ID templates, previewing and printing IDs, creating backups, restoring backups, and checking storage usage.

The application stores records in a local SQLite database under the current Windows user's AppData folder:

```text
%AppData%\SchoolIDManagement\school_id_system.db
```

Associated files such as photos, signatures, templates, layouts, and backups are stored in local folders managed by the app.

## 2. Main Technology Stack

- .NET 8 WPF for the desktop user interface.
- SQLite through `Microsoft.Data.Sqlite` for local persistent data.
- `ExcelDataReader` and `ClosedXML` for Excel import workflows.
- `OpenCvSharp4.Windows` for webcam/photo and face-related processing.
- Inno Setup for creating a Windows installer.
- MVVM-style structure using Views, ViewModels, Models, Services, and Helpers.

## 3. Project Structure

### Root Application Files

- `App.xaml` and `App.xaml.cs`: WPF application startup. Initializes the database and prepares missing photo previews.
- `MainWindow.xaml` and `MainWindow.xaml.cs`: Main app shell and navigation host.
- `SchoolIdManagementSystem.csproj`: Project configuration, package references, target framework, and content asset copy rules.
- `AssemblyInfo.cs`: WPF/theme assembly metadata.

### Views

The `Views` folder contains the visual screens and windows:

- `AccessView`: passcode login screen.
- `DashboardView`: main dashboard/module entry screen.
- `ImportExcelView`: Excel student import workflow.
- `StudentRecordsExplorerView`: search, view, and manage student records.
- `PhotoManagementView`: photo matching, photo status review, and crop workflow entry.
- `CropEditorView` / `CropEditorWindow`: manual photo cropping interface.
- `TemplateManagementView`: add, preview, edit, set default, and archive ID templates.
- `TemplateFieldEditorWindow`: visual field placement over template images.
- `IdPreviewPrintingView`: select students/templates and generate print previews.
- `PrintPreviewWindow`: preview generated print pages before printing.
- `BackupRestoreView`: create and restore ZIP backups.
- `StorageManagerView`: view app storage locations and clean/purge selected data.
- `SettingsView`: general settings such as passcode, school year, default template, printer, and backup reminder.
- `CustomDialogWindow`: reusable styled dialog window.
- `PlaceholderView`, `PrintLogsView`, `SectionBoardView`: placeholder/informational screens for future or simple modules.

### ViewModels

The `ViewModels` folder contains UI state and command logic:

- `MainWindowViewModel`: navigation and access gating.
- `AccessViewModel`: passcode validation.
- `DashboardViewModel`: dashboard module list.
- `ImportExcelViewModel`: file selection, preview, duplicate handling, and import saving.
- `StudentRecordsExplorerViewModel`: student search/filter/edit/photo/signature actions.
- `PhotoManagementViewModel`: photo scanning, matching, cropping, and status workflow.
- `CropEditorViewModel`: crop editor state and save logic.
- `TemplateManagementViewModel`: template CRUD, preview, validation, and editor launch.
- `TemplateFieldEditorViewModel`: visual template layout editor.
- `TemplateEditorFieldViewModel`: individual template field state.
- `IdPreviewPrintingViewModel`: print selection, layout options, preview generation, and print execution.
- `BackupRestoreViewModel`: backup/restore UI flow.
- `StorageManagerViewModel`: storage info, backup listing, cleanup, and school-year purge flow.
- `SettingsViewModel`: settings form and persistence.
- `ViewModelBase`: property-change base class.

### Services

The `Services` folder contains most business logic:

- `DatabaseService`: SQLite connection, schema creation, migrations, seed data, and database helpers.
- `StudentService`: student CRUD, photo paths, photo preview maintenance, and school year/section queries.
- `ExcelImportService`: Excel parsing, column alias matching, preview errors, duplicate detection, and saving imported students.
- `ImportLogService`, `PhotoLogService`, `PrintLogService`: workflow logging.
- `PhotoMatchingService`: matches image files to students using LRN/name-related logic.
- `SmartCropService`: automated crop/face-related processing.
- `WebcamCaptureService`: webcam device/capture support.
- `ImagePreviewService`: image loading and preview helper logic.
- `TemplateService`: built-in template repair, template records, file paths, and default template handling.
- `TemplateRendererService`: renders student data onto template images.
- `PrintLayoutService`: builds print preview page layout.
- `DirectPrintService`: sends rendered pages to printer.
- `BackupService`: creates ZIP backups containing database, photos, signatures, templates, and layouts.
- `RestoreService`: restores from validated ZIP backups.
- `StorageManagerService`: storage location reporting, backup cleanup, preview cache cleanup, and school-year purge.
- `SettingsService`: key/value setting persistence.
- `DashboardService`: dashboard counts/summary.
- `DialogService`: reusable dialogs.
- `NavigationContextService`: preserves return/navigation context between screens.
- `FacilitatorService`: facilitator data.
- `AppStorageService`: standard AppData folder paths.
- `WindowIconService`: applies the application icon to windows.

### Models

The `Models` folder contains data structures for:

- Students and selected students.
- Excel import rows, preview results, import errors, duplicate actions, and import logs.
- Photo matching rows, scan results, summaries, statuses, and logs.
- Smart crop results and summaries.
- Templates, template layouts, template fields, rendered ID cards, and validation results.
- Print preview pages, print logs, paper size options, and rendered template output.
- Dashboard modules, metrics, and summaries.
- Backup operation results and backup file info.
- Storage location info and school-year purge summaries.
- Navigation items, app settings, facilitators, dialogs, webcam devices, and crop editor results.

### Assets, Templates, and Layouts

- `Assets`: school logo, app icon, and OpenCV face cascade XML.
- `Templates`: built-in front/back template image files.
- `TemplateLayouts`: JSON files defining where dynamic student fields are placed on templates.
- `Resources/Theme.xaml`: shared WPF styling/theme resources.

### Installer and Operations Files

- `installer/SchoolIDSystem.iss`: Inno Setup installer definition.
- `installer/INSTALLER_GUIDE.md`: installer creation guide.
- `tools/clean-temp.ps1`: safe cleanup script for generated build/publish/cache outputs.
- `README_DEPLOYMENT.md`, `USER_MANUAL.md`, and test checklist files: deployment, usage, and manual QA documentation.

## 4. Core Workflows

### Startup

1. WPF launches.
2. `DatabaseService.InitializeDatabase()` creates or updates SQLite tables.
3. Default settings, facilitators, and built-in templates are seeded.
4. Missing photo previews are prepared.
5. User lands on the passcode screen.

### Login

1. User enters a passcode.
2. On a fresh install, `AccessViewModel` shows first-run administrator passcode setup.
3. The app stores a PBKDF2-SHA256 hash, random salt, algorithm/version, and iteration count.
4. Existing non-default plaintext passcodes are accepted once and migrated to secure hash storage after successful verification.
5. Matching passcode grants access to the dashboard.

### Import Students

1. User selects Excel files.
2. `ExcelImportService` maps supported column aliases.
3. Required columns are validated: Fullname and LRN.
4. Rows are previewed with errors and duplicate warnings.
5. User chooses whether to skip or update duplicates.
6. Valid records are inserted or updated in SQLite.
7. Import logs are written.

### Photo Management

1. Photos are scanned from selected folders.
2. The app attempts to match photos to students.
3. Photos can be approved, auto-cropped, or sent for manual crop.
4. Original, processed, preview, deleted, and signature files are managed in AppData storage.

### Template Management

1. Built-in templates are ensured on startup.
2. Users can add blank front/back image templates.
3. Layout JSON files define where dynamic student fields are drawn.
4. The field editor allows visual placement and preview.
5. Templates can be set as default or archived.

### ID Preview and Printing

1. User selects students and a template.
2. `TemplateRendererService` renders student data onto front/back template images.
3. `PrintLayoutService` arranges rendered IDs onto pages.
4. User previews pages.
5. `DirectPrintService` sends output to the selected printer.
6. Print logs are saved.

### Backup and Restore

1. Backup creates a ZIP containing a SQLite database snapshot plus photos, signatures, templates, and layouts.
2. Restore validates that the ZIP has a manifest and database file.
3. Restore replaces the current database and managed storage folders with backup contents.

### Storage Management

1. Shows sizes and locations for database, photos, signatures, templates, layouts, and backups.
2. Can clear preview cache.
3. Can empty deleted photos.
4. Can delete old backups.
5. Can purge records/files for a selected school year.

## 5. What Makes the System Strong

- Clear separation of concerns: Views, ViewModels, Services, Models, Assets, Templates, and installer files are organized in understandable layers.
- Local-first operation: The app can run without a server, which is useful for schools with unreliable internet.
- SQLite is appropriate for a single-machine desktop system.
- Uses parameterized SQL in most database commands, reducing SQL injection risk.
- Startup schema migration is practical for small deployments because tables and missing columns are created automatically.
- Good workflow coverage: import, record management, photo management, templates, printing, backup, restore, storage cleanup, and settings are all represented.
- Built-in template repair reduces setup friction and helps avoid missing default templates.
- Backup includes both database and external file storage, which is important because image paths alone are not enough.
- Storage manager gives visibility into where sensitive files are located.
- Cleanup script exists and protects important data folders.
- Manual testing checklists and deployment notes already exist, which is a strong sign of operational thinking.
- The installer script is separated from source code and uses a publish folder as input.

## 6. Weaknesses and Technical Debt

- Authentication is very weak. It is a single shared passcode, stored as plaintext, with a known default value.
- There is no user account system, role separation, or audit trail for who changed records.
- Local SQLite and image files are not encrypted by the application.
- Backups are ZIP files without encryption or tamper protection.
- Restore trusts backup contents after only minimal validation.
- There are no automated tests in the project. Validation appears to rely mainly on manual checklists.
- Services are mostly static, which makes unit testing and dependency injection harder.
- Database schema migration is embedded in application startup, which is convenient but can become risky as schema complexity grows.
- Some workflows catch broad exceptions and continue, which keeps the UI alive but may hide operational failures.
- The app appears designed for one local operator at a time; concurrent multi-user use is not supported.
- Long-running work can be expensive if done repeatedly over many files, especially photo scanning, storage sizing, template rendering, and backup creation.
- Some placeholder views indicate incomplete modules or future planned screens.
- Sensitive student data, birth dates, addresses, guardian names, and photos are all stored locally, increasing the importance of machine-level security.

## 7. Security Lapses and Risks

### Critical

1. Plaintext default passcode

   Phase 1 hardening removed default passcode seeding and direct plaintext comparison. Existing non-default legacy plaintext passcodes can still be migrated after successful verification, so upgraded installations should be checked to confirm migration completed.

2. No forced first-run passcode change

   If staff never change the default passcode, the system remains protected by a known password.

3. No lockout or rate limiting

   The passcode screen does not appear to limit failed attempts. Repeated guessing is possible.

4. Unencrypted local database and files

   Student PII and photos are stored on disk in readable local files. Windows account access becomes the real security boundary.

5. Unencrypted backups

   Backup ZIP files include the database, photos, signatures, templates, and layouts. If copied to USB or cloud storage, they can expose student data.

### High

6. No per-user accountability

   The app does not know which person imported, edited, deleted, restored, or printed records. This limits investigation after mistakes or misuse.

7. Restore can overwrite current data

   Restore replaces the database and folders. Although confirmation exists in the UI, the backend restore path is powerful and should be treated as high-risk.

8. Backup validation is minimal

   The backup check confirms a manifest and database entry, but it does not verify hashes, expected paths, schema compatibility, or malicious ZIP contents beyond normal extraction behavior.

9. File paths are stored in the database

   If paths become stale, manipulated, or point outside managed folders, file operations may behave unexpectedly unless every service consistently validates paths.

10. Sensitive error details may be shown

   Several services return exception messages to the UI. This helps troubleshooting but can reveal local file paths and internal details.

### Medium

11. No database integrity verification before restore or backup

   The app does not appear to run `PRAGMA integrity_check` before backup or after restore.

12. No backup signing or checksum manifest

   Users cannot prove a backup was created by the app and has not been altered.

13. No automatic secure deletion

   Deleted photos are moved into a deleted folder and can remain recoverable until manually emptied.

14. No privacy mode for screen display

   Student PII and photos may be visible on-screen without masking controls.

15. Installer requires admin privileges

   Admin install may be appropriate, but it increases deployment responsibility and should be documented clearly.

## 8. Recommended Security Improvements

### Priority 1

- Replace plaintext passcode storage with a salted password hash using PBKDF2, bcrypt, scrypt, or Argon2.
- Force passcode creation/change on first run instead of seeding `admin123`.
- Remove known default credentials from production builds.
- Add lockout or increasing delay after failed login attempts.
- Add a setting to require passcode again after inactivity.
- Encrypt backups or require users to set a backup password.
- Add a warning that backup ZIP files contain student PII and photos.

### Priority 2

- Add audit logs for sensitive operations:
  - Login success/failure.
  - Student create/update/delete.
  - Photo approval/crop/delete.
  - Template changes.
  - Print actions.
  - Backup and restore.
  - School-year purge.
- Add role levels if more than one staff type will use the app:
  - Viewer.
  - Encoder.
  - ID printer.
  - Administrator.
- Validate all file operations to ensure paths stay within approved storage folders unless explicitly imported.
- Add backup manifest hashes for every file in the ZIP.
- Add schema versioning to backups and block incompatible restores.
- Run SQLite `PRAGMA integrity_check` before backup and after restore.

### Priority 3

- Consider SQLCipher or Windows DPAPI for encrypting the SQLite database or sensitive settings.
- Store secrets using Windows DPAPI instead of plain settings values.
- Add privacy controls for student PII on-screen.
- Add export/import warnings and consent reminders for handling student photos.
- Document who is allowed to access the installed machine and backup folder.

## 9. Optimization Opportunities

### Database

- Add a formal schema version table instead of relying only on `CREATE TABLE IF NOT EXISTS` and `EnsureColumn`.
- Consider indexes for common combined filters, such as `SchoolYear + Year/Section + PhotoStatus`.
- Use transactions for bulk student imports to reduce repeated SQLite writes.
- Use transactions for bulk photo status updates and purge operations.
- Run `VACUUM` only when needed. It can be expensive on large databases.
- Add `PRAGMA journal_mode=WAL` if the app needs better read/write responsiveness.

### File and Image Processing

- Cache image thumbnails and invalidate them only when the source image changes.
- Avoid recalculating full directory sizes too often in Storage Manager.
- Process large photo batches with progress reporting and cancellation.
- Limit image dimensions during preview to reduce memory use.
- Reuse loaded templates during print preview generation instead of repeatedly reading image files.
- Add validation for maximum file sizes and supported image formats during import/photo selection.

### UI Responsiveness

- Keep all long-running work off the UI thread:
  - Excel import preview.
  - Photo scanning.
  - Smart crop.
  - Backup/restore.
  - Directory size calculation.
  - Print preview rendering.
- Add cancellation buttons to long-running operations.
- Add progress indicators for batch imports, batch crops, and backup/restore.
- Disable destructive buttons while an operation is running.

### Printing

- Cache rendered ID cards per selected student/template/layout until inputs change.
- Add a print calibration/test page.
- Add printer profile presets for common paper sizes and margins.
- Add stronger validation before printing, such as missing photo/signature/template warnings.

## 10. Reliability Improvements

- Add automated tests for:
  - Excel column mapping.
  - Duplicate import behavior.
  - Student CRUD.
  - Template path resolution.
  - Template JSON validation.
  - Backup validation.
  - Restore into a temporary folder.
  - School-year purge summary and file movement.
- Add sample test data that does not contain real student information.
- Add structured logs to a local log file for troubleshooting.
- Add safer restore behavior:
  - Create an automatic pre-restore backup.
  - Restore into a staging folder first.
  - Validate database schema and integrity.
  - Swap files only after validation succeeds.
- Add a recovery guide for corrupted database or failed restore.
- Add more specific exception handling in places where broad `catch` blocks currently hide details.

## 11. Data Privacy Notes

The app handles personally identifiable information:

- Student names.
- LRN/student ID numbers.
- Addresses.
- Sex/gender.
- Birth dates.
- Guardian names.
- School year and section.
- Student photos.
- Signatures.
- Print history.

Operationally, the school should treat the app data folder and backup folder as confidential records. The backup ZIP is especially sensitive because it can contain nearly the entire system state.

Recommended privacy practices:

- Use a dedicated Windows account for authorized school staff.
- Require a strong Windows password on the machine.
- Keep backups on encrypted drives or secure cloud folders.
- Do not send backup ZIPs through unsecured messaging apps.
- Remove test data before production use.
- Avoid using real student data in screenshots, demos, or troubleshooting reports.
- Keep an access log outside the app if the app is shared by multiple staff members.

## 12. Installer and Deployment Notes

The Inno Setup script expects a published app folder:

```text
publish\SchoolIDSystem
```

Typical publish command:

```powershell
dotnet publish -c Release -r win-x64 --self-contained true -o publish\SchoolIDSystem
```

Then compile:

```text
installer\SchoolIDSystem.iss
```

Generated installer output should remain ignored:

```text
installer\Output\
```

The installer currently uses admin privileges. This is acceptable for a managed school PC, but staff should understand that app data still lives under the Windows user's AppData folder, not necessarily inside the install directory.

## 13. Cleanup and Repository Hygiene

The following are generated artifacts and should not be committed:

- `bin/`
- `obj/`
- `publish/`
- `installer/Output/`
- `.vs/`
- database files such as `*.db`, `*.sqlite`, `*.sqlite3`
- backups such as `*.zip`
- installer executables such as `*.exe`
- live photo/storage folders

The cleanup script can be run with:

```powershell
powershell -ExecutionPolicy Bypass -File tools\clean-temp.ps1
```

Use dry-run mode first if unsure:

```powershell
powershell -ExecutionPolicy Bypass -File tools\clean-temp.ps1 -DryRun
```

## 14. Suggested Development Roadmap

### Short Term

- Replace default plaintext passcode behavior.
- Add first-run passcode setup.
- Add failed-login delay or lockout.
- Add automatic pre-restore backup.
- Add backup encryption warning at minimum.
- Add tests for Excel import and backup validation.

### Medium Term

- Add password hashing and audit logs.
- Add schema versioning and database integrity checks.
- Improve restore validation.
- Add progress/cancel support to all long-running operations.
- Add stronger file path validation.

### Long Term

- Add role-based access if multiple staff roles use the system.
- Add encrypted database or encrypted sensitive settings.
- Add centralized admin/export tools if the system will be used across multiple computers.
- Add richer reporting for print logs, photo completion, section readiness, and yearly cleanup.

## 15. Overall Assessment

The system is strong as a practical local desktop tool. It covers the actual school ID workflow end to end: student import, records, photos, templates, preview, printing, backup, restore, and storage cleanup. The project structure is understandable, and the use of SQLite plus local file storage is reasonable for a small-to-medium school deployment.

The largest concern is security. The current access control is closer to a convenience gate than a strong security boundary. Because the system stores student personal information and photos, the passcode, database, backups, and Windows machine itself need stronger protection before production use.

The best next improvement is to harden authentication and backups first, then add automated tests around import, templates, backup, restore, and purge workflows.
