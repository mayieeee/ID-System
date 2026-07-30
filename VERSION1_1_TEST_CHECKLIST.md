# Version 1.1 Test Checklist

| Test ID | Module | Test Scenario | Steps | Expected Result | Actual Result | Status | Notes |
|---|---|---|---|---|---|---|---|
| SM-001 | Storage Manager | Page opens | Click Storage Manager in sidebar. | Page opens without errors. |  |  |  |
| SM-002 | Storage Manager | Shows paths | Check database and folder path sections. | Database path and main data folder path are visible. |  |  |  |
| SM-003 | Storage Manager | Calculates sizes | Click Refresh Storage Info. | Database, photo, template, layout, backup, and total sizes update. |  |  |  |
| SM-004 | Storage Manager | Open data folder | Click Open Data Folder. | Windows Explorer opens `%AppData%\SchoolIDManagement`. |  |  |  |
| SM-005 | Storage Manager | Open photos folder | Click Open Photos Folder. | Windows Explorer opens photos/original storage folder. |  |  |  |
| SM-006 | Storage Manager | Open templates folder | Click Open Templates Folder. | Windows Explorer opens Templates folder. |  |  |  |
| SM-007 | Storage Manager | Open backups folder | Click Open Backups Folder. | Windows Explorer opens configured backup folder. |  |  |  |
| CL-001 | Cleanup | Empty deleted photos | Add test file to Deleted Photos, click Empty Deleted Photos, confirm. | Files inside Deleted folder are removed; folder remains. |  |  |  |
| CL-002 | Cleanup | Clear preview cache | Click Clear Preview Cache, confirm. | Preview files are removed; original/processed photos remain. |  |  |  |
| CL-003 | Cleanup | Preview recovery | Open Student Records after clearing preview cache. | Student previews fall back to processed/original photos or regenerate later. |  |  |  |
| BK-001 | Backup Management | Backup list loads | Create backup, open Storage Manager. | Backup ZIP appears with name, date, and size. |  |  |  |
| BK-002 | Backup Management | Delete selected backup | Select non-critical backup ZIP and delete it. | Confirmation appears; selected ZIP is deleted only after confirmation. |  |  |  |
| BK-003 | Backup Management | Delete backups older than days | Set days value, click Delete Old Backups. | Only ZIP files older than selected days are removed. |  |  |  |
| PG-001 | Purge | School year dropdown loads | Open Storage Manager and check Purge Old School Year dropdown. | School years from active student records are listed. |  |  |  |
| PG-002 | Purge | Affected summary loads | Select a school year. | Student count and linked file counts/sizes are shown. |  |  |  |
| PG-003 | Purge | Backup warning | Try purge with no recent backup. | Warning appears recommending backup first. |  |  |  |
| PG-004 | Purge | Create Backup First | Click Create Backup First. | Backup ZIP is created in backup folder. |  |  |  |
| PG-005 | Purge | Purge selected year | Select test school year, confirm purge. | Only selected year records are removed; linked files move to Deleted when possible. |  |  | Use test data first. |
| AI-001 | App Info | Copy database path | Click Copy Database Path. Paste into Notepad. | Correct database path is copied. |  |  |  |
| AI-002 | App Info | Copy system info | Click Copy System Info. Paste into Notepad. | App name, version, database, data folder, default template, and printer are copied. |  |  |  |
| DOC-001 | Deployment Docs | Deployment guide exists | Open README_DEPLOYMENT.md. | Publish and transfer instructions are present. |  |  |  |
| DOC-002 | User Manual | User manual exists | Open USER_MANUAL.md. | Basic teacher workflow is documented. |  |  |  |
| DOC-003 | Version Notes | Version notes exist | Open VERSION_1_1_NOTES.md. | Version 1.1 changes and exclusions are documented. |  |  |  |
