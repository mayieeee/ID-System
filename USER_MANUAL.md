# School ID Management and Printing System User Manual

## Basic Workflow

1. Open the app.
2. Enter the system passcode.
3. Import student records from Excel.
4. Match or capture student photos.
5. Review/edit records in Student Records.
6. Choose or adjust a fixed ID template.
7. Preview and print IDs.
8. Create backups regularly.

## Student Records

Student Records works like folders:

```text
School Year > Section > Students
```

Use List View for record editing and Board View for checking photos.

The right-side Student Details panel lets you:

- Edit student information
- Add or replace photo
- Crop photo
- Remove photo
- Add or replace signature
- Send student to print preview

## Photo Management

Use **Auto Match & Crop** when photos are already named by LRN.

Example:

```text
123456789012.jpg
```

The filename should match the student's LRN.

Use **Webcam Capture** when taking a photo directly in the app. Always select an existing student first.

## Template Manager

Templates are fixed PNG designs with editable JSON field positions.

Use Template Manager to:

- Add a fixed front/back template
- Edit field positions
- Preview sample data
- Set the default template
- Disable/delete templates from the active list

The template image should already contain static design elements like the school logo, school name, labels, borders, and background.

## ID Preview and Printing

1. Select students.
2. Choose template.
3. Choose print type.
4. Choose paper size and orientation.
5. Choose IDs per page.
6. Generate preview.
7. Print.

Check the physical printed ID with a ruler. Portrait ID size should be:

```text
5.5 cm x 8.5 cm
```

## Backup and Restore

Create backups before major imports, cleanup, purge, or moving computers.

Backup includes:

- Database
- Original photos
- Processed photos
- Preview photos
- Deleted photo holding folder
- Signatures
- Templates
- TemplateLayouts
- Settings inside the database

## Storage Manager

Storage Manager shows:

- Database location
- Folder locations
- Storage usage
- Backup ZIP list
- Safe cleanup tools
- Purge old school year records
- App information for troubleshooting

Use Storage Manager instead of manually deleting app files.

## Safe Cleanup

Safe cleanup options:

- Empty Deleted Photos
- Clear Preview Cache
- Delete old backup ZIPs

Preview cache cleanup does not delete original or processed photos.

## Purge School Year

Use this only for old records and only after creating a backup.

Purge removes student records for the selected school year and moves linked files to the deleted-photo holding folder when possible.
