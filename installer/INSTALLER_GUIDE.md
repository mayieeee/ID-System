# Installer Guide

This project uses **Inno Setup** to create a real Windows installer:

```text
SchoolIDSystem_Setup.exe
```

## 1. Install Inno Setup

Download and install Inno Setup from:

```text
https://jrsoftware.org/isinfo.php
```

Use the normal stable Inno Setup installer.

## 2. Publish The App First

Open PowerShell in the project folder and run:

```powershell
dotnet clean
dotnet restore --ignore-failed-sources
dotnet build -c Release
dotnet publish -c Release -r win-x64 --self-contained true -o ".\publish\SchoolIDSystem"
```

## 3. Confirm The Published Folder Exists

Check that this folder exists:

```text
publish/SchoolIDSystem/
```

It should contain:

```text
SchoolIdManagementSystem.exe
.dll files
.json runtime files
Assets/
Templates/
TemplateLayouts/
other required published files/folders
```

Important: the installer copies the whole published folder, not only the `.exe`.

## 4. Confirm The Main EXE Exists

Check:

```text
publish/SchoolIDSystem/SchoolIdManagementSystem.exe
```

If this file is missing, publish did not complete correctly.

## 5. Prepare The App Icon

Preferred icon path:

```text
Assets/app_icon.ico
```

The installer and shortcuts will use this `.ico` file if it exists.

If you only have a PNG image, such as:

```text
Assets/app_icon.png
```

convert it to `.ico` first and save it as:

```text
Assets/app_icon.ico
```

Recommended icon sizes inside the `.ico`:

```text
16x16
32x32
48x48
64x64
128x128
256x256
```

If `Assets/app_icon.ico` is missing, the installer will still compile, but Windows may use the default executable icon.

## 6. Compile The Installer

1. Open Inno Setup.
2. Open:

```text
installer/SchoolIDSystem.iss
```

3. Click **Compile**.

The generated installer will be placed in:

```text
installer/Output/
```

Expected file:

```text
SchoolIDSystem_Setup.exe
```

## 7. Install On A Target Computer

1. Copy `SchoolIDSystem_Setup.exe` to the target computer.
2. Run the installer.
3. Follow the setup wizard.
4. Choose whether to create a desktop shortcut.
5. Open the app from the desktop shortcut or Start Menu.

Start Menu folder:

```text
School ID Management and Printing System
```

Desktop shortcut:

```text
School ID Management and Printing System
```

## 8. Data Storage Rule

The installer only installs program files into:

```text
Program Files/School ID Management and Printing System
```

The app's writable data remains in:

```text
%AppData%/SchoolIDManagement
```

This includes:

```text
school_id_system.db
Storage/Photos/Original
Storage/Photos/Processed
Storage/Photos/Previews
Storage/Photos/Deleted
Storage/Signatures
Templates
TemplateLayouts
Settings inside the database
```

Do not store writable user data only inside Program Files.

## 9. Transferring Data To Another Computer

If the school already has data from another computer:

1. On the old computer, open the app.
2. Go to **Backup and Restore**.
3. Create a backup ZIP.
4. Install the app on the new computer.
5. Open the app once.
6. Go to **Backup and Restore**.
7. Restore the backup ZIP.
8. Restart the app.
9. Check students, photos, templates, and settings.

## 10. Update Behavior

When installing a newer version over an older version:

- Program files may be replaced.
- AppData user data remains untouched.
- Existing database and photos are not deleted.

## 11. Uninstall Behavior

Uninstall removes:

- Installed app files
- Desktop shortcut
- Start Menu shortcut

Uninstall does **not** remove:

- AppData database
- Student records
- Photos
- Templates
- Backups

If the school wants to remove all data permanently, create a backup first, then manually delete:

```text
%AppData%/SchoolIDManagement
```

Only do this after clear confirmation from the school.

## 12. Version 1.1 Exclusions

This installer does not add:

- Attendance system
- Barcode generation
- QR generation
- Cloud backup
- Multi-computer/network database
- Full user account system
- Advanced template designer
