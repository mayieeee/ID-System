# Published Build Test Report

## Build

- Commit: `8e426a2 Complete final release report and handoff checklist`
- Build: Passed
- Warnings: 0
- Errors: 0
- Tests passed: 207
- Tests failed: 0
- Tests skipped: 0

## Publish

- Publish mode: self-contained
- Runtime: win-x64
- Self-contained: Yes
- Publish directory: `publish\SchoolIdManagementSystem`
- Main executable: `publish\SchoolIdManagementSystem\SchoolIdManagementSystem.exe`

## Transfer Requirement

For testing, transfer:

- Entire published folder required.
- The executable alone is not sufficient.
- The published build includes required .NET runtime files, WPF dependencies, native libraries, and template assets.

## Startup

- Copied outside project folder: Yes, copied to `C:\SchoolIDDeploymentTest`
- Application launched: Not verified in this environment because the current host is not a real Windows desktop session that can run the WPF app UI.
- .NET installation prompt: Not observed in project/publish inspection; clean-machine validation remains pending.
- Missing DLL: None identified during publish-folder inspection.
- Native dependency failure: None identified in the published package inspection; OpenCV native DLLs are present in the publish folder.
- Absolute developer-path dependency: No application code path was found that requires a developer machine path at runtime. The app uses `%APPDATA%\SchoolIDManagement` or the `SCHOOL_ID_SYSTEM_DATA_DIR` override, not the source-code folder.

## Data

- Production data location: `%APPDATA%\SchoolIDManagement`
- Disposable test root used: `C:\SchoolIDDeploymentTestData` via `SCHOOL_ID_SYSTEM_DATA_DIR`
- Database initialized: Not fully verified via GUI launch in this environment
- Templates initialized: Not fully verified via GUI launch in this environment

## Modules

Major module launch status from package inspection and project validation only:

- Dashboard: Not launch-verified in this host; package present and build/test green
- Import Excel: Not launch-verified in this host; package present and build/test green
- Student Records: Not launch-verified in this host; package present and build/test green
- Photo Management: Not launch-verified in this host; package present and build/test green
- ID Preview and Printing: Not launch-verified in this host; package present and build/test green
- Template Manager: Not launch-verified in this host; package present and build/test green
- Template Maker: Not launch-verified in this host; package present and build/test green
- Backup and Restore: Not launch-verified in this host; package present and build/test green
- Storage Manager: Not launch-verified in this host; package present and build/test green
- Audit Log: Not launch-verified in this host; package present and build/test green
- Settings: Not launch-verified in this host; package present and build/test green

## End-to-End

- Excel import: Not fully verified in this environment
- Student Records: Not fully verified in this environment
- Photo: Not fully verified in this environment
- Template: Not fully verified in this environment
- ID Preview: Not fully verified in this environment
- Backup: Not fully verified in this environment
- Restart: Not fully verified in this environment

## Clean Machine

- Clean-machine/second-PC test: Not performed

## .NET Requirement

- Separate .NET Desktop Runtime required: Not proven in a clean machine; configuration says self-contained, but clean-machine validation remains pending.

## Problems Found

- Deployment defects found: None from build/test plus package inspection.
- GUI runtime validation on a real Windows desktop machine remains pending.

## Notable Observations

- The published folder is a complete self-contained Windows x64 output.
- The package contains the expected native/runtime dependencies, including OpenCV native files and WPF runtime libraries.
- The application data root is configured through the normal AppData path and can also be overridden with `SCHOOL_ID_SYSTEM_DATA_DIR` for disposable testing.
- The code and package inspection support the intended self-contained deployment model, but the actual desktop launch and module smoke test require a real Windows machine/session.
