# Full School ID System — Stability and Performance Audit

Audit date: 2026-08-14  
Scope: identification, protection, baseline build/startup, architecture inspection, and stability/performance audit only.  
No application code, schema, user data, templates, or UI behavior was changed.

## 1. Project identification and protection

The workspace contains one executable School ID project and one test project. There is no separate `SchoolIdSystemLite` project directory.

- Solution path: no `.sln` or `.slnx` file is present; the project is built directly from the `.csproj`.
- Main project path: `C:\Users\Marielle\Downloads\school id system\SchoolIdManagementSystem.csproj`
- Test project path: `C:\Users\Marielle\Downloads\school id system\SchoolIdManagementSystem.Tests\SchoolIdManagementSystem.Tests.csproj`
- Target framework: `net8.0-windows` (resolved by the SDK as `net8.0-windows7.0`), WPF enabled
- Main executable project: `SchoolIdManagementSystem`
- Release executable: `C:\Users\Marielle\Downloads\school id system\bin\Release\net8.0-windows\SchoolIdManagementSystem.exe`
- Baseline branch: `v1-stable-lite`
- Baseline commit: `ec52e2b7efb6e615e2cdc0cc6580eba280f902f0` — `Complete school id system before simplifying`
- Audit/improvement branch created from the clean baseline: `full-system-improvement`

Although the baseline branch name contains “lite,” its commit message and source tree identify it as the complete system before simplification. It contains Student Records, Excel import, Photo Management, Template Manager/Maker, printing, backup/restore, storage, audit, settings, and dashboard modules. No competing executable project exists in the workspace.

## 2. Data locations

- Data root: `C:\Users\Marielle\AppData\Roaming\SchoolIDManagement`
- Database: `C:\Users\Marielle\AppData\Roaming\SchoolIDManagement\school_id_system.db`
- Original photos: `...\Storage\Photos\Original`
- Processed photos: `...\Storage\Photos\Processed`
- Preview photos: `...\Storage\Photos\Previews`
- Deleted-photo holding folder: `...\Storage\Photos\Deleted`
- Signatures: `...\Storage\Signatures`
- Templates: `...\Templates`
- Template layouts: `...\TemplateLayouts`
- Diagnostics: `...\Logs`
- Default backups: `Documents\School ID Backups`, unless changed in settings

`SCHOOL_ID_SYSTEM_DATA_DIR` can override the data root for tests and diagnostics. The real data root was only inspected read-only. It currently contains a 184,320-byte database, 97 active students, 4 original photos, 2 processed photos, 4 previews, 44 deleted-photo files, 5 template images, and 4 template-layout files. SQLite `quick_check` returned `ok`.

## 3. Baseline results

Commands completed:

```powershell
dotnet clean
dotnet restore
dotnet build -c Release
dotnet test .\SchoolIdManagementSystem.Tests\SchoolIdManagementSystem.Tests.csproj -c Release --no-restore
```

Results:

- Clean: passed, 0 warnings, 0 errors
- Restore: passed
- Release build: passed, 0 warnings, 0 errors
- Tests: 11 passed, 0 failed, 0 skipped
- Isolated startup smoke check: the Release process remained alive and responsive after six seconds, initialized a temporary database/template root, and did not touch the real data root.
- Empty-data startup sample: approximately 86 MiB working set, 35 MiB private memory, and 421 handles.
- GUI limitation: the automation environment did not expose a window title, so interactive login, navigation, dialogs, and appearance were not claimed as passed.
- Printing limitation: no physical printer or print-to-PDF job was performed.
- Memory limitation: repeated-navigation and 100/500/2,000/5,000-student working-set tests were not performed. No claim of long-run memory stability is made.

## 4. Current architecture

### Application and navigation

The application is a single-process WPF desktop application with an MVVM-like structure:

- XAML views and small code-behind classes
- ViewModels using `INotifyPropertyChanged` and `RelayCommand`
- Static service classes for SQLite, files, rendering, import, printing, and administration
- No dependency-injection container and no repository/unit-of-work layer
- Shared colors and control styles in `Resources/Theme.xaml`

`MainWindowViewModel` owns the navigation list and creates a new `UserControl` on each navigation. It does not maintain a WPF `Frame`, journal, or permanent page cache. The current navigation is:

1. Dashboard
2. Import Excel
3. Student Records
4. Photo Management
5. ID Preview and Printing
6. Template Manager
7. Backup and Restore
8. Storage Manager
9. Audit Log
10. Settings

Access/login is the initial view. Crop Editor, Template Field Editor, and Print Preview are secondary windows.

### Current modules

- Access/passcode and inactivity timeout
- Dashboard and quick links
- Excel preview/import with duplicate handling
- School-year/section/student record explorer
- Photo matching, smart crop, manual crop, replacement, webcam capture, and preview cache
- Template metadata, front/back PNG assets, JSON field layouts, validation, and field editor
- Student selection, template selection, front/back/both, printer, paper size/orientation, spacing, IDs per page, preview, and direct printing
- Backup creation/validation, staged restore, pre-restore safety backup, and rollback attempt
- Storage sizing, preview/deleted-photo cleanup, old-backup deletion, and school-year purge
- Audit log and diagnostic text logs
- Settings for printer, template, backup, passcode, facilitator, and timeout

### Database

The system uses `Microsoft.Data.Sqlite` with one local SQLite file. Most operations open a short-lived connection and correctly dispose the connection, command, and reader. Startup creates/repairs tables and indexes inside a transaction and tracks three schema migrations.

The current database uses SQLite `DELETE` journal mode. The application connection string enables foreign keys but does not explicitly configure WAL, a busy timeout, or an application-level retry policy.

Existing useful indexes include student LRN, name, school year, Year1/Year2, Y1/Y2 section, photo status, template status, and audit fields. The unique constraint on `Students.Lrn` already creates a unique SQLite index, so the explicit `IX_Students_Lrn` is redundant. The index on the `SchemaMigrations` primary key is also redundant. There is no `PhotoLogs(StudentLrn, Id)` index even though that lookup is performed once per student on Photo Management startup.

The student hierarchy is denormalized across `Year1`/`Y1Section` through `Year4`/`Y4Section`. Current section navigation generally loads all students and filters in C#, so a conventional `(SchoolYear, GradeLevel, Section)` composite index cannot be added safely without first aligning the schema/query model.

### Images and photos

- Managed thumbnails are generated at 300 × 400 JPEG using OpenCV.
- Smart-crop output is 600 × 800 JPEG.
- `PhotoPreviewControl` uses `BitmapCacheOption.OnLoad`, closes its file stream, freezes the bitmap, and normally binds to the preview path.
- Crop, template, and renderer image streams are also generally disposed and frozen.
- OpenCV `Mat`, `CascadeClassifier`, `VideoCapture`, and cloned webcam frames are generally disposed.
- If a preview is missing, `Student.DisplayPhotoPath` falls back to processed and then original full-resolution images.
- Board/card layouts use `WrapPanel`, which does not virtualize its children.

### Templates

Template metadata lives in SQLite; front/back background images are PNG/JPEG files; field positions and styling live in front/back JSON files. `TemplateRendererService` is shared by Template Manager previews, Template Field Editor sample previews, and print preparation, which is a good centralization point. Each rendered side currently reparses JSON and reloads its background and student image.

### Printing

Printing is an eager two-stage raster pipeline:

1. Render both front and back ID bitmaps for every selected student at the template pixel dimensions (commonly 850 × 550 at 96 DPI).
2. Compose every paper page as another 96-DPI `RenderTargetBitmap`, retain every page in `PreviewPages`, then print those same preview bitmaps through a `FixedDocument`.

The same 96-DPI page rasters are used for screen preview and actual printing. There is no separate low-resolution screen path and print-quality path.

### Backup and restore

Backup uses SQLite's backup API for a database snapshot, ZIPs managed data, and records file sizes and SHA-256 hashes in a manifest. Restore validates hashes, stages extraction in a temporary directory, checks the staged database, creates a safety backup, takes a temporary rollback copy, replaces live data, and attempts rollback on caught errors. This is materially safer than a direct blind extraction.

## 5. Findings ranked by priority

### CRITICAL — F01: Eager print rendering can exhaust memory and freeze the UI

**Problem:** Print preview renders every selected student's front and back card before page composition, creates every paper page, retains all page bitmaps, and performs the entire operation synchronously on the UI thread.

**Evidence:** `IdPreviewPrintingViewModel.GeneratePreview` loops through all selected students and calls `RenderTemplate`; `RenderTemplate` always renders both sides; `PrintLayoutService.CreatePreviewPages` then renders all pages; `PreviewPages` retains them. A single 850 × 550 32-bit bitmap is about 1.78 MiB. Front and back for 500 students are about 1.74 GiB before paper-page images, decoded source photos, and WPF overhead. One 96-DPI A4 page is roughly 3.4 MiB; 100 retained pages add roughly 340 MiB.

**Likely impact:** Severe UI hangs, garbage-collection pressure, process termination from out-of-memory conditions, or apparent crashes when previewing large selections. This is the strongest code-backed candidate for instability after heavy/prolonged use.

**Recommended fix:** Introduce a bounded, cancelable preview job. Render only the current/nearby screen-preview page at reduced resolution, render only the required side, cache with a strict size limit, and release pages when selection/settings change or the preview closes. Build actual print pages separately at print quality and stream/paginate them instead of retaining the whole job.

**Risk of changing it:** High. Physical dimensions, duplex ordering, page order, and print output must be regression-tested.

**Files involved:** `ViewModels/IdPreviewPrintingViewModel.cs`, `Services/TemplateRendererService.cs`, `Services/PrintLayoutService.cs`, `Services/DirectPrintService.cs`, `Models/RenderedIdCard.cs`, `Models/PrintPreviewPage.cs`, `Views/PrintPreviewWindow.xaml(.cs)`

### CRITICAL — F02: School-year purge is not an atomic data operation

**Problem:** Purge moves linked files one by one, silently ignores move failures, deletes all matching student rows anyway, and allows the operator to continue without a recent backup.

**Evidence:** `MoveFileToDeleted` catches every exception and continues. `PurgeSchoolYearAsync` then issues `DELETE FROM Students` and `VACUUM` without a transaction tying the record deletion to verified file handling. The UI presents “Continue Anyway” when no recent backup exists.

**Likely impact:** Irrecoverable student-record loss without a backup, orphaned files, and a partially completed purge if the process or disk fails between operations.

**Recommended fix:** Require and verify a successful safety backup for purge, stage/record file moves, execute database deletion in a transaction, fail safely when a required move cannot be completed, and write a recovery manifest. Run `VACUUM` separately after successful completion.

**Risk of changing it:** High because this is destructive administration logic. It needs copied-data failure-injection tests.

**Files involved:** `Services/StorageManagerService.cs`, `ViewModels/StorageManagerViewModel.cs`, `Services/BackupService.cs`

### HIGH — F03: Bulk photo processing scopes crop work to all photographed students

**Problem:** A selected folder batch is matched and copied, but smart crop then processes every active student with any original photo, including records unrelated to the new batch.

**Evidence:** `StartAutoMatchAndCrop` calls `SmartCropService.ProcessMatchedPhotos()` without a student/batch argument. That method loads all students with `PhotoOriginalPath` and rewrites processed images, previews, statuses, photo logs, and audit logs for every one.

**Likely impact:** Runtime grows with the entire historical dataset, existing processed photos are repeatedly regenerated, unnecessary disk/database writes accumulate, and operators can see unrelated records change after a small batch import.

**Recommended fix:** Pass only confirmed matched LRNs to crop processing; skip unchanged photos using source metadata/hash; batch database writes and logs; report per-batch progress.

**Risk of changing it:** Medium. Photo status transitions and replacement behavior need regression coverage.

**Files involved:** `ViewModels/PhotoManagementViewModel.cs`, `Services/PhotoMatchingService.cs`, `Services/SmartCropService.cs`, `Services/StudentService.cs`, `Services/PhotoLogService.cs`

### HIGH — F04: Photo batch work is re-entrant, uncancelled, and outlives navigation

**Problem:** The bulk command is `async void`, has no busy guard or cancellation token, remains clickable, and continues after the user leaves the page.

**Evidence:** `StartAutoMatchAndCrop` launches `Task.Run` without retaining a task/cancellation source. No `IsBusy` check disables the command. `PhotoManagementView.Unloaded` stops only the camera, not batch processing.

**Likely impact:** Multiple crop jobs can overlap, compete for SQLite and the same photo files, duplicate logs/writes, and hold retired ViewModels alive until completion. This is a concrete lifetime/concurrency risk, not proof of a permanent memory leak.

**Recommended fix:** Use a task-returning command, one-operation semaphore/busy state, cancellation token, progress reporting, and an unload/navigation policy that cancels or safely detaches the operation.

**Risk of changing it:** Medium.

**Files involved:** `ViewModels/PhotoManagementViewModel.cs`, `Views/PhotoManagementView.xaml(.cs)`, `Helpers/RelayCommand.cs`

### HIGH — F05: Application startup synchronously scans all students and rebuilds previews

**Problem:** Startup blocks the UI thread while loading all students, decoding source photos, generating missing previews, and updating each row separately.

**Evidence:** `App.OnStartup` directly calls `StudentService.EnsureMissingPhotoPreviews`. That method calls `GetAllStudents`, filters in memory, runs OpenCV per matching photo, and opens a new SQLite connection for every update.

**Likely impact:** Slow or apparently hung startup after preview-cache cleanup, migration, restore, or a large photo import. Startup time scales with the full student/photo set.

**Recommended fix:** Do not regenerate the full preview cache before showing the main window. Query only rows needing previews, generate lazily or through one bounded background maintenance job, batch updates in a transaction, and expose progress/cancellation if user-visible.

**Risk of changing it:** Low to medium; missing previews must still fall back safely.

**Files involved:** `App.xaml.cs`, `Services/StudentService.cs`, `Services/ImagePreviewService.cs`

### HIGH — F06: Photo Management startup uses repeated full loads, an N+1 log query, and synchronous camera probing

**Problem:** Merely opening Photo Management performs redundant full-student queries and one latest-warning query per student, then probes up to six webcams on the UI thread.

**Evidence:** The constructor calls `LoadPhotoPreviewCards`, `LoadWebcamStudents`, `LoadWebcamSchoolYears`, and `LoadWebcamDevices`. `LoadPhotoPreviewCards` loads all students and `CreatePhotoCard` calls `PhotoLogService.GetLatestWarningMessage` per student. The current query plan scans `PhotoLogs` because no `StudentLrn` index exists. `DetectDeviceIndexes` opens devices 0–5 synchronously.

**Likely impact:** Page-open latency increases sharply with students/photo logs and may hang while unavailable camera drivers time out. Repeated navigation repeats the cost.

**Recommended fix:** Load the required student projection once, retrieve latest warnings in one SQL query, add an evidence-backed `PhotoLogs(StudentLrn, Id DESC)` index, and probe cameras only when the webcam tab/action is used and off the UI thread.

**Risk of changing it:** Low to medium.

**Files involved:** `ViewModels/PhotoManagementViewModel.cs`, `Services/PhotoLogService.cs`, `Services/WebcamCaptureService.cs`, `Services/DatabaseService.cs`

### HIGH — F07: Excel preview/import is synchronous, query-heavy, and non-transactional

**Problem:** Excel parsing and saving run on the UI thread. Preview queries SQLite once per row. Save queries once per row, then performs separate student and audit writes without a batch transaction.

**Evidence:** `ImportExcelViewModel.SelectFiles` calls `PreviewFiles` synchronously; `ImportRows` calls `SavePreviewRows` synchronously. `PreviewFile` calls `GetStudentByLrn` for each row. Save repeats that lookup, then calls add/update and audit services that each open additional connections. Row exceptions are swallowed into counts, so an interrupted import can leave a partial batch.

**Likely impact:** Long UI freezes and poor performance at 2,000–5,000 rows; partial imports after errors, shutdown, or process failure.

**Recommended fix:** Parse and validate off the UI thread, fetch existing LRNs in one query, save each confirmed file/batch in a transaction with prepared commands, support cancellation before commit, and retain an explicit partial-result policy.

**Risk of changing it:** Medium to high because duplicate-update and logging semantics must remain correct.

**Files involved:** `ViewModels/ImportExcelViewModel.cs`, `Services/ExcelImportService.cs`, `Services/StudentService.cs`, `Services/AuditLogService.cs`, `Services/ImportLogService.cs`

### HIGH — F08: Backup, validation, and restore block the UI thread

**Problem:** The dedicated Backup & Restore page executes full ZIP creation, hashing, validation, safety backup, extraction, file replacement, and rollback synchronously on the UI thread.

**Evidence:** `BackupRestoreViewModel.CreateBackup`, `ValidateRestoreFile`, and `RestoreBackup` directly call their services. Only Storage Manager's separate “Create Backup First” path uses `Task.Run`.

**Likely impact:** The application can appear frozen for large photo libraries. Users may force-close it during restore, a failure mode that cannot be handled by in-process rollback and can leave live folders partially replaced even though a safety backup exists.

**Recommended fix:** Use a single exclusive, cancel-aware administrative operation with progress. Allow cancellation before live replacement, disallow it during the commit phase, flush/close data consumers, and show a clear non-interruptible restore phase.

**Risk of changing it:** High for restore; medium for backup/validation.

**Files involved:** `ViewModels/BackupRestoreViewModel.cs`, `Services/BackupService.cs`, `Services/RestoreService.cs`

### HIGH — F09: Built-in “Proposed Template” backgrounds are overwritten on startup

**Problem:** The app copies packaged `proposed_front.png` and `proposed_back.png` over managed template files every startup, while the field editor can save user-selected images back to those same filenames.

**Evidence:** `TemplateService.EnsureBuiltInTemplateFiles` calls `SyncProjectTemplateAsset(... overwrite: true)` for both proposed images. `DatabaseService.SeedDefaults` calls this on every startup, and Template Manager calls it again on page construction. `TemplateFieldEditorViewModel` reuses an existing side filename and overwrites it when saving.

**Likely impact:** User changes to a built-in proposed template background can silently disappear after restart or opening Template Manager. This violates template preservation expectations.

**Recommended fix:** Seed built-in assets only when absent, or version immutable built-in assets and duplicate them before user editing. Never overwrite a user-editable managed asset without explicit confirmation and backup.

**Risk of changing it:** Medium; built-in repair behavior must still handle genuinely missing/corrupt assets.

**Files involved:** `Services/TemplateService.cs`, `Services/DatabaseService.cs`, `ViewModels/TemplateFieldEditorViewModel.cs`, `ViewModels/TemplateManagementViewModel.cs`

### MEDIUM — F10: Student Records repeatedly loads and filters the full Students table

**Problem:** School-year and recent-section navigation derives aggregates in memory, and recent sections can cause another full-table load per school year.

**Evidence:** `GetSchoolYearFolders` uses `GetAllStudents`; `GetSectionFolders` uses `ActiveStudentsForSchoolYear`, which also uses `GetAllStudents`; `LoadRecentSections` calls `GetSectionFolders` for every displayed school year. Opening a section again loads all students before filtering.

**Likely impact:** Slower navigation and allocation churn as historical years grow, even though only counts or one section are needed.

**Recommended fix:** Replace each use with targeted aggregate/projection SQL. Preserve the contextual key `SchoolYear + YearLevel + Section`; do not add a composite index until the actual normalized/query shape is decided.

**Risk of changing it:** Medium because the Year1–Year4 interpretation must remain compatible with imported data.

**Files involved:** `Services/StudentService.cs`, `ViewModels/StudentRecordsExplorerViewModel.cs`

### MEDIUM — F11: Full-resolution fallback decoding and non-virtualized boards create allocation pressure

**Problem:** WPF image loaders do not set decode dimensions. When a preview is missing, grids/cards can decode the full processed/original file. WrapPanel board/card layouts instantiate all children rather than virtualizing.

**Evidence:** `PhotoPreviewControl`, crop loading, template loading, and renderer loading use `BitmapImage` with `OnLoad` but no `DecodePixelWidth/Height`. `Student.DisplayPhotoPath` and `SmartCropResultRow.DisplayPhotoPath` fall back to full images. Student board uses `ItemsControl` + `WrapPanel`.

**Likely impact:** High transient memory and decoding CPU when showing sections with missing previews or very large source photos. Objects should be collectible, so this is memory pressure, not a confirmed leak.

**Recommended fix:** Make thumbnail availability explicit for list/board views, set decode dimensions appropriate to the control, virtualize/paginate card boards, and reserve full-resolution loading for crop/edit/final render.

**Risk of changing it:** Low to medium; avoid reducing crop and final-print quality.

**Files involved:** `Controls/PhotoPreviewControl.xaml.cs`, `Models/Student.cs`, `Models/SmartCropResultRow.cs`, `Views/StudentRecordsExplorerView.xaml`, `ViewModels/CropEditorViewModel.cs`, `Services/TemplateRendererService.cs`

### MEDIUM — F12: Template rendering repeats JSON parsing and asset decoding for every card side

**Problem:** Every student/side reads and deserializes layout JSON and decodes the same background bitmap again.

**Evidence:** `RenderSide` calls `LoadLayout` and `LoadBitmap` on every invocation. `RenderTemplate` invokes it for front and back, and print preview invokes `RenderTemplate` for every selected student.

**Likely impact:** Avoidable file I/O, CPU, and allocation pressure during preview/print generation.

**Recommended fix:** Add a bounded cache keyed by resolved path plus last-write timestamp for parsed layouts and immutable template backgrounds. Keep student photos uncached or tightly bounded. Invalidate immediately after Template Maker saves.

**Risk of changing it:** Medium because stale-template cache bugs would be user-visible.

**Files involved:** `Services/TemplateRendererService.cs`, `ViewModels/TemplateFieldEditorViewModel.cs`, `ViewModels/TemplateManagementViewModel.cs`

### MEDIUM — F13: SQLite concurrency policy is implicit while background jobs can overlap

**Problem:** The live database uses `DELETE` journal mode and the application has no explicit busy-timeout/retry/write-serialization policy, while photo/storage tasks can access SQLite concurrently with navigation and audit logging.

**Evidence:** `DatabaseService.ConnectionString` sets only data source and foreign keys. The current database reports `journal_mode=delete`. Bulk photo work runs on a background thread and remains navigable/re-entrant.

**Likely impact:** Intermittent “database is locked” failures or long stalls under overlapping operations; catch blocks may convert some failures into generic messages or continue with partial work.

**Recommended fix:** First prevent overlapping writes at the workflow level. Then test WAL plus an explicit busy timeout on copied realistic data, use short transactions, and centralize retry only for genuinely transient lock errors. Do not switch production journal mode without restore/backup/concurrency tests.

**Risk of changing it:** Medium to high.

**Files involved:** `Services/DatabaseService.cs`, photo/import/audit/backup/storage services

### MEDIUM — F14: Actual printing reuses screen-preview raster quality

**Problem:** Final printing sends the same 96-DPI paper bitmaps used for preview.

**Evidence:** `PrintLayoutService` uses `Dpi = 96`; `DirectPrintService.CreateFixedDocument` places `PrintPreviewPage.Image` directly on each printed page.

**Likely impact:** Text/photo softness and quality loss despite correct nominal physical dimensions. Increasing every retained preview page to print DPI would worsen F01 dramatically.

**Recommended fix:** Keep lightweight screen pages, but render/stream final output at printer-target quality or as vector WPF visuals while preserving exact 8.5 × 5.5 cm placement.

**Risk of changing it:** High; requires real printer and print-to-PDF measurement tests.

**Files involved:** `Services/PrintLayoutService.cs`, `Services/DirectPrintService.cs`

### LOW — F15: Template display-path resolution bypasses the configured data-root abstraction

**Problem:** `IdTemplate.ResolvedFrontImagePath` and `ResolvedBackImagePath` hardcode `%APPDATA%\SchoolIDManagement` instead of using `DatabaseService.DatabaseDirectory`.

**Evidence:** `Models/IdTemplate.cs` builds the AppData path directly. Other template services support `SCHOOL_ID_SYSTEM_DATA_DIR` and the test override.

**Likely impact:** Incorrect thumbnails/previews in isolated tests, portable/custom data roots, or future migration tooling.

**Recommended fix:** Route path resolution through one storage/path service.

**Risk of changing it:** Low.

**Files involved:** `Models/IdTemplate.cs`, `Services/AppStorageService.cs`, `Services/TemplateRendererService.cs`

### LOW — F16: Some indexes are redundant while one proven lookup index is missing

**Problem:** The schema maintains indexes that duplicate primary/unique indexes, while the per-student latest PhotoLog query has no supporting index.

**Evidence:** SQLite schema shows the LRN unique auto-index plus `IX_Students_Lrn`, and the `SchemaMigrations.Version` primary-key index plus `IX_SchemaMigrations_Version`. Query planning shows a scan of `PhotoLogs` for the latest warning lookup.

**Likely impact:** Small unnecessary write/storage overhead; the missing PhotoLogs index amplifies F06.

**Recommended fix:** Verify query plans on a copied realistic database, add only the PhotoLogs composite index that matches the query, and remove redundant indexes in a safe migration only if measurement justifies it.

**Risk of changing it:** Low to medium.

**Files involved:** `Services/DatabaseService.cs`, `Services/PhotoLogService.cs`

## 6. Lifetime and leak assessment

No permanent memory leak was proven in this audit.

Positive evidence:

- Most SQLite connections, commands, and readers use `using`.
- Most WPF image streams use `BitmapCacheOption.OnLoad`, are disposed, and the resulting images are frozen.
- OpenCV resources are normally disposed.
- Photo Management stops the camera timer and capture device on unload.
- Navigation creates fresh pages but does not retain a navigation journal or unbounded page cache.
- No static application event was found holding page ViewModels.

Risks still present:

- An uncancelled photo task temporarily retains its ViewModel after navigation.
- A still-open Print Preview window intentionally retains its printing ViewModel and all preview pages.
- Main-window inactivity timer subscriptions last for the main window lifetime, which is expected.
- `StudentRecordsExplorerView` does not unsubscribe from its own ViewModel's `PropertyChanged`, but the view and ViewModel form a collectible cycle; this alone is not evidence of a leak.
- Repeated large bitmap allocations may keep process working set high even after GC. That must be measured before and after the F01/F11 fixes.

## 7. Risk summary by category

- Suspected causes of observed long-run crashes: F01 eager print allocation; F03/F04 repeated/re-entrant crop processing; F05/F06 repeated full-data/photo work; F11 full-resolution decoding.
- Confirmed causes of severe resource pressure: F01, F03, F05, F06, F07, F11, F12.
- Confirmed data-safety risks: F02 and F09; F07 can leave a deliberate but potentially surprising partial import.
- Database-performance risks: F03, F05, F06, F07, F10, F13, F16.
- UI-thread blocking risks: F01, F05, F06 camera probing, F07, and F08.
- Navigation/lifetime risks: F04; otherwise current navigation does not show an unbounded cache.

## 8. Recommended implementation order

1. **Contain print preview memory and UI blocking (F01)** with behavior-preserving page virtualization/cancellation before adding print-quality separation.
2. **Make destructive purge safe (F02)** and protect user-edited proposed templates (F09).
3. **Scope and serialize photo batch work (F03/F04)**; add cancellation and stop processing unrelated students.
4. **Remove startup preview regeneration (F05)** and optimize Photo Management loading/camera probing (F06/F16).
5. **Batch and transact Excel import (F07)**.
6. **Move backup/restore off the UI thread with a protected commit phase (F08)**.
7. **Replace full-table Student Records queries with targeted SQL (F10)**.
8. **Add bounded thumbnail/template caches and decode sizing (F11/F12)**.
9. **Test and adopt an explicit SQLite concurrency policy (F13)**.
10. **Separate screen preview from final print-quality rendering (F14)** using real physical-output tests.

After each small group: build Release, run relevant automated tests, exercise only the affected workflow on copied data, and record working set/private memory/handle counts where memory behavior is involved.

## 9. Stop point

The requested audit is complete. No stability fix, schema migration, navigation redesign, UI redesign, publish, or installer work has been started. The next action should be selected only after review of the findings above.
