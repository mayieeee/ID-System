# Version 1.1 Notes

## Focus

Version 1.1 focuses on maintainability, storage management, deployment readiness, and user convenience.

## Added

- Storage Manager sidebar module
- Storage usage summary
- Open Data Folder button
- Open Photos Folder button
- Open Templates Folder button
- Open Backups Folder button
- Safe cleanup tools
- Backup ZIP management
- Preview cache cleanup
- Deleted photos cleanup
- School year purge workflow
- App information section
- Copy Database Path
- Copy System Info
- Deployment guide
- User manual

## Improved

- Storage scans run asynchronously so large folders are less likely to freeze the UI.
- Cleanup actions use custom confirmation dialogs.
- Backup/restore storage awareness now includes deleted photos.
- Version label updated to 1.1.

## Still Excluded

- Attendance system
- Barcode generation
- QR generation
- Cloud backup
- Multi-computer/network database
- Full user account system
- Advanced Canva-like template designer

## Testing Priorities

- Confirm Storage Manager opens and scans correctly.
- Confirm folder open buttons launch Windows Explorer.
- Confirm backup ZIP list is correct.
- Confirm deleting old backups does not remove the latest needed backup.
- Confirm preview cache can be cleared and Student Records falls back to processed/original photos.
- Confirm purge school year workflow only affects the selected school year.
- Confirm backup is created before any real purge.

## Deployment Reminder

Publish with:

```powershell
dotnet publish -c Release -r win-x64 --self-contained true -o ".\publish\SchoolIDSystem"
```

Copy the entire published folder, not only the `.exe`.
