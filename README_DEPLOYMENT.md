# School ID Management and Printing System Deployment Guide

## Publish Command

Run this from the project folder:

```powershell
dotnet publish -c Release -r win-x64 --self-contained true -o ".\publish\SchoolIDSystem"
```

This creates a deployable Windows folder at:

```text
publish\SchoolIDSystem
```

## Important Deployment Rule

Copy the **whole published folder**, not only the `.exe`.

The app needs its supporting `.dll` files and runtime files. If only the `.exe` is copied, the app may not open correctly.

## Creating a Desktop Shortcut

1. Open the published folder.
2. Find `SchoolIdManagementSystem.exe`.
3. Right-click it.
4. Choose **Send to > Desktop (create shortcut)**.
5. Rename the shortcut if desired.

## Creating A Real Windows Installer

Version 1.1 includes an Inno Setup script:

```text
installer\SchoolIDSystem.iss
```

Installer output:

```text
installer\Output\SchoolIDSystem_Setup.exe
```

Basic installer workflow:

1. Publish the app first:

```powershell
dotnet clean
dotnet restore --ignore-failed-sources
dotnet build -c Release
dotnet publish -c Release -r win-x64 --self-contained true -o ".\publish\SchoolIDSystem"
```

2. Confirm this file exists:

```text
publish\SchoolIDSystem\SchoolIdManagementSystem.exe
```

3. Optional but recommended: add app icon:

```text
Assets\app_icon.ico
```

If you only have a PNG icon, convert it to `.ico` first.

4. Open this file in Inno Setup:

```text
installer\SchoolIDSystem.iss
```

5. Click **Compile**.

The setup installer can then be copied to the target computer and run like a normal Windows installer.

More details are in:

```text
installer\INSTALLER_GUIDE.md
```

## Where Data Is Stored

The live data is stored in the Windows AppData folder:

```text
%AppData%\SchoolIDManagement
```

Important files and folders:

```text
school_id_system.db
Storage\Photos\Original
Storage\Photos\Processed
Storage\Photos\Previews
Storage\Photos\Deleted
Storage\Signatures
Templates
TemplateLayouts
```

The database stores student records and file paths. The folders store photos, signatures, templates, and layout files.

## Moving To Another Computer

Recommended method:

1. On the old computer, open **Backup and Restore**.
2. Create a backup ZIP.
3. Copy the published app folder to the new computer.
4. Open the app on the new computer once.
5. Open **Backup and Restore**.
6. Restore the backup ZIP.
7. Restart the app and verify students, photos, templates, and settings.

## Do Not Delete

Do not manually delete these folders unless you are intentionally resetting the system:

```text
Data
Storage
Templates
TemplateLayouts
Backups
```

For cleanup, use **Storage Manager** inside the app.

## Version 1.1 Notes

Version 1.1 remains a standalone desktop system. It does not add attendance, barcode generation, cloud backup, network database access, full user accounts, or an advanced design editor.
