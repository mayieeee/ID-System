# School ID Management and Printing System - Version 1 Testing Checklist

Print Logs are skipped in Version 1.

| Test Case ID | Module | Test Scenario | Test Steps | Expected Result | Actual Result | Status |
|---|---|---|---|---|---|---|
| TC-ACCESS-001 | Access Screen | Correct passcode | Open app, enter the correct passcode, click access/login. | Dashboard opens successfully. |  |  |
| TC-ACCESS-002 | Access Screen | Incorrect passcode | Open app, enter a wrong passcode, click access/login. | Access is denied with a friendly message. |  |  |
| TC-ACCESS-003 | Access Screen | Empty passcode | Leave passcode empty, click access/login. | App asks user to enter the passcode. |  |  |
| TC-ACCESS-004 | Access Screen | Changed passcode from Settings | Change passcode in Settings, restart app, log in with old and new passcodes. | Old passcode fails; new passcode works. |  |  |
| TC-DASH-001 | Dashboard | Dashboard loads successfully | Log in and wait for Dashboard. | Dashboard shows welcome text, module cards, and quick summary. |  |  |
| TC-DASH-002 | Dashboard | Module cards open correct pages | Click each dashboard module card. | Each card opens the matching page. |  |  |
| TC-DASH-003 | Dashboard | Backup reminder appears when needed | Set reminder days to 1 and remove/age last backup date in Settings/database. Open Dashboard. | Reminder/backup status is visible where implemented. |  |  |
| TC-DASH-004 | Dashboard | Access/Login is not shown in sidebar | Check sidebar after login. | Sidebar does not include Access/Login. |  |  |
| TC-IMPORT-001 | Excel Import | Valid Excel file imports successfully | Select a valid Excel file, preview, confirm import. | Records save to SQLite and appear in Student Records. |  |  |
| TC-IMPORT-002 | Excel Import | Missing required columns | Select Excel missing Fullname or ID No./LRN. | Preview shows clear missing-column error. |  |  |
| TC-IMPORT-003 | Excel Import | Duplicate LRN | Import a file containing an LRN already in database. | Duplicate is detected; skip/update option controls behavior. |  |  |
| TC-IMPORT-004 | Excel Import | Empty LRN | Import a row with blank ID No./LRN. | Row is rejected and shown in error list. |  |  |
| TC-IMPORT-005 | Excel Import | Empty Fullname | Import a row with blank Fullname. | Row is rejected and shown in error list. |  |  |
| TC-IMPORT-006 | Excel Import | Invalid Birth Date format | Import row with unusual birth date text. | App imports safely or shows row warning without crashing. |  |  |
| TC-IMPORT-007 | Excel Import | Re-import same file with update option | Import file, edit source data, re-import with update duplicates. | Existing student records update. |  |  |
| TC-IMPORT-008 | Excel Import | Re-import same file with skip duplicates option | Import same file with skip duplicates. | Existing records are not changed; summary shows duplicates. |  |  |
| TC-STUD-001 | Student Records Explorer | School year folders load | Open Student Records. | School year folders show from imported data. |  |  |
| TC-STUD-002 | Student Records Explorer | Section folders load | Open a school year folder. | Section folders show section name, year level, total students. |  |  |
| TC-STUD-003 | Student Records Explorer | Student list view loads | Open a section folder. | List view shows LRN, Fullname, Sex, Track Code, Photo Status, Actions. |  |  |
| TC-STUD-004 | Student Records Explorer | Board / Photo view loads | Click Board / Photo View. | Student photo cards show clean previews and names. |  |  |
| TC-STUD-005 | Student Records Explorer | Board view scrolls vertically and wraps cards | Open a section with many students and switch to board view. | Cards wrap into rows; board scrolls vertically without horizontal scrollbar. |  |  |
| TC-STUD-006 | Student Records Explorer | Right-side Student Details panel opens | Click a row/card. | Details panel opens on the right. |  |  |
| TC-STUD-007 | Student Records Explorer | Right-side panel closes properly | Click Close in details panel. | Panel hides and selected student is cleared. |  |  |
| TC-STUD-008 | Student Records Explorer | Edit student information | Change a field in the details panel. | Edited value remains visible before save. |  |  |
| TC-STUD-009 | Student Records Explorer | Save changes | Edit student data and click Save Changes. | SQLite updates and refreshed list shows saved data. |  |  |
| TC-STUD-010 | Student Records Explorer | Add / Replace Photo | Click Add / Replace Photo and choose valid image. | Photo is copied to managed storage and preview refreshes. |  |  |
| TC-STUD-011 | Student Records Explorer | Crop Photo | Click Crop Photo for a student with photo. | Manual Crop Editor opens with original photo. |  |  |
| TC-STUD-012 | Student Records Explorer | Add / Replace Signature | Click Add / Replace Signature and choose valid image. | Signature path saves to student record. |  |  |
| TC-STUD-013 | Student Records Explorer | Send to Print Preview | Click Send to Print Preview. | ID Preview and Printing opens or shows clear placeholder if not wired. |  |  |
| TC-STUD-014 | Student Records Explorer | Archive Student | Click Archive Student and confirm. | Student is archived and removed from active section view. |  |  |
| TC-PHOTO-001 | Auto Match & Crop | Select photo folder | Click Select Photo Folder and choose folder. | Folder path appears on page. |  |  |
| TC-PHOTO-002 | Auto Match & Crop | Match photos by LRN filename | Use photos named like student LRNs and start processing. | Matching count increases. |  |  |
| TC-PHOTO-003 | Auto Match & Crop | Unmatched photos are counted | Include image with filename not matching any LRN. | Unmatched count increases. |  |  |
| TC-PHOTO-004 | Auto Match & Crop | Matched photos copied to Original folder | Process matched photos. | Original files appear in app managed Original folder. |  |  |
| TC-PHOTO-005 | Auto Match & Crop | Auto crop saves processed photos | Process matched photos with detectable faces. | Processed JPGs appear in Processed folder and student paths update. |  |  |
| TC-PHOTO-006 | Auto Match & Crop | Summary cards show counts | Complete processing. | Photos Found, Matched, Cropped, Unmatched, Errors update. |  |  |
| TC-PHOTO-007 | Auto Match & Crop | Open Student Records button works | Click Open Student Records. | Student Records page opens. |  |  |
| TC-PHOTO-008 | Auto Match & Crop | No Photo Preview tab exists | Open Photo Management. | Only Auto Match & Crop and Webcam Capture tabs are shown. |  |  |
| TC-PHOTO-009 | Auto Match & Crop | Smart crop runs in background only | Run Auto Match & Crop. | No separate smart crop results/review workflow appears. |  |  |
| TC-CROP-001 | Manual Crop Editor | Opens with original photo | Open Crop Photo for student with original and processed photo. | Editor loads original photo by default. |  |  |
| TC-CROP-002 | Manual Crop Editor | Crop box maintains 3:4 ratio | Resize crop box. | Crop box remains portrait 3:4. |  |  |
| TC-CROP-003 | Manual Crop Editor | User can drag crop box | Drag crop box around photo. | Crop box moves within image area. |  |  |
| TC-CROP-004 | Manual Crop Editor | User can resize crop box | Drag resize handle. | Crop box resizes while staying 3:4. |  |  |
| TC-CROP-005 | Manual Crop Editor | User can zoom image | Click Zoom In/Out. | Image zoom changes under crop box. |  |  |
| TC-CROP-006 | Manual Crop Editor | User can move image | Use move controls. | Image pans as expected. |  |  |
| TC-CROP-007 | Manual Crop Editor | Save Crop creates processed photo | Save crop and confirm. | Processed JPG is created at 600 x 800. |  |  |
| TC-CROP-008 | Manual Crop Editor | Save Crop updates Student.PhotoProcessedPath | Save crop, reopen student. | Student PhotoProcessedPath points to processed JPG. |  |  |
| TC-CROP-009 | Manual Crop Editor | Save Crop refreshes Student Records photo preview | Save crop and close editor. | Details panel and board/list photo preview show new image. |  |  |
| TC-CROP-010 | Manual Crop Editor | Re-crop from Original works | Click Re-crop from Original after processed exists. | Original source reloads; processed file is not deleted until save. |  |  |
| TC-CROP-011 | Manual Crop Editor | Cancel does not change processed photo | Adjust crop then cancel. | Existing processed photo remains unchanged. |  |  |
| TC-WEBCAM-001 | Webcam Capture | Student selection by School Year, Grade Level, Section, Student | Select each dropdown in order. | Student dropdown loads matching students. |  |  |
| TC-WEBCAM-002 | Webcam Capture | Year Level dropdown shows only Grade 11 and Grade 12 | Open year level dropdown. | Only Grade 11 and/or Grade 12 values appear. |  |  |
| TC-WEBCAM-003 | Webcam Capture | Search by LRN works | Type a known LRN. | Matching student appears. |  |  |
| TC-WEBCAM-004 | Webcam Capture | Search by Fullname works | Type part of a student name. | Matching students appear. |  |  |
| TC-WEBCAM-005 | Webcam Capture | Selected Student panel shows current photo and details | Select a student. | Panel shows photo, fullname, LRN, grade, section, track, status. |  |  |
| TC-WEBCAM-006 | Webcam Capture | Capture disabled if no student selected | Clear selection and inspect buttons. | Capture/Save are disabled or show clear warning. |  |  |
| TC-WEBCAM-007 | Webcam Capture | Webcam initializes | Select camera and click Initialize Camera. | Live preview starts or friendly camera error appears. |  |  |
| TC-WEBCAM-008 | Webcam Capture | Capture saves original photo | Capture selected student photo. | Original webcam image saves in managed Original folder. |  |  |
| TC-WEBCAM-009 | Webcam Capture | Captured photo attaches to selected student | Save captured photo. | Student PhotoOriginalPath updates. |  |  |
| TC-WEBCAM-010 | Webcam Capture | Crop editor or auto-crop process works after capture | Save captured photo. | Auto-crop runs or crop editor opens when manual fix is needed. |  |  |
| TC-WEBCAM-011 | Webcam Capture | Preview refreshes after capture | Save/crop captured photo. | Selected Student preview refreshes. |  |  |
| TC-TEMPLATE-001 | Template Management and Rendering | Add Current Template | Add template named Current Template with images and JSON. | Template saves or duplicate/default behavior is clear. |  |  |
| TC-TEMPLATE-002 | Template Management and Rendering | Add Proposed Template | Add template named Proposed Template with images and JSON. | Template saves or duplicate/default behavior is clear. |  |  |
| TC-TEMPLATE-003 | Template Management and Rendering | Upload front image | Select front image when adding template. | File path is accepted and copied on save. |  |  |
| TC-TEMPLATE-004 | Template Management and Rendering | Upload back image | Select back image when adding template. | File path is accepted and copied on save. |  |  |
| TC-TEMPLATE-005 | Template Management and Rendering | Upload front layout JSON | Select front JSON. | JSON validates successfully if correct. |  |  |
| TC-TEMPLATE-006 | Template Management and Rendering | Upload back layout JSON | Select back JSON. | JSON validates successfully if correct. |  |  |
| TC-TEMPLATE-007 | Template Management and Rendering | Set default template | Select template and set default. | Template becomes default for preview/printing. |  |  |
| TC-TEMPLATE-008 | Template Management and Rendering | Preview template with sample student | Click Preview. | Front/back rendered previews appear. |  |  |
| TC-TEMPLATE-009 | Template Management and Rendering | Invalid JSON shows friendly error | Select invalid JSON and validate/preview. | Friendly validation error appears; app does not crash. |  |  |
| TC-TEMPLATE-010 | Template Management and Rendering | Missing template image shows friendly error | Use missing image path in template record or JSON. | Friendly missing-image error appears. |  |  |
| TC-PRINT-001 | ID Preview and Direct Printing | Select individual student | Search and check one student. | Selected count updates. |  |  |
| TC-PRINT-002 | ID Preview and Direct Printing | Select multiple students | Check multiple students. | Selected count updates correctly. |  |  |
| TC-PRINT-003 | ID Preview and Direct Printing | Select students by section | Filter by school year/year/section and select filtered. | Matching section students are selected. |  |  |
| TC-PRINT-004 | ID Preview and Direct Printing | Select template | Choose a template. | Selected template is used for preview. |  |  |
| TC-PRINT-005 | ID Preview and Direct Printing | Preview front ID | Choose Print Front Only and generate preview. | A4 page shows front IDs. |  |  |
| TC-PRINT-006 | ID Preview and Direct Printing | Preview back ID | Choose Print Back Only and generate preview. | A4 page shows back IDs. |  |  |
| TC-PRINT-007 | ID Preview and Direct Printing | Print Front Only | Generate preview and print front only. | Only front page(s) are sent to printer. |  |  |
| TC-PRINT-008 | ID Preview and Direct Printing | Print Back Only | Generate preview and print back only. | Only back page(s) are sent to printer. |  |  |
| TC-PRINT-009 | ID Preview and Direct Printing | Print Front and Back | Generate preview for front and back. | Front pages and back pages are generated. |  |  |
| TC-PRINT-010 | ID Preview and Direct Printing | Maximum 10 IDs per A4 page | Select more than 10 students and set IDs per page to 10. | Preview paginates with max 10 IDs per page. |  |  |
| TC-PRINT-011 | ID Preview and Direct Printing | Warning if student has no photo | Select student without photo and print. | Warning appears before printing. |  |  |
| TC-PRINT-012 | ID Preview and Direct Printing | Warning if no printer selected | Clear printer selection and try print. | App asks user to select printer. |  |  |
| TC-PRINT-013 | ID Preview and Direct Printing | Printed ID size remains 8.5 cm x 5.5 cm | Print test page and measure one ID. | ID measures approximately 8.5 cm x 5.5 cm. |  |  |
| TC-BACKUP-001 | Backup and Restore | Create backup successfully | Choose destination and create backup. | ZIP file is created. |  |  |
| TC-BACKUP-002 | Backup and Restore | Backup ZIP contains database | Open ZIP. | school_id_system.db is included. |  |  |
| TC-BACKUP-003 | Backup and Restore | Backup ZIP contains original photos | Open ZIP. | Storage/Photos/Original files are included. |  |  |
| TC-BACKUP-004 | Backup and Restore | Backup ZIP contains processed photos | Open ZIP. | Storage/Photos/Processed files are included. |  |  |
| TC-BACKUP-005 | Backup and Restore | Backup ZIP contains signatures | Open ZIP. | Storage/Signatures files are included. |  |  |
| TC-BACKUP-006 | Backup and Restore | Backup ZIP contains templates | Open ZIP. | Templates files are included. |  |  |
| TC-BACKUP-007 | Backup and Restore | Backup ZIP contains layout JSON files | Open ZIP. | TemplateLayouts files are included. |  |  |
| TC-BACKUP-008 | Backup and Restore | Restore valid backup | Select valid ZIP, confirm restore. | Data and managed folders restore successfully. |  |  |
| TC-BACKUP-009 | Backup and Restore | Reject invalid backup ZIP | Select unrelated ZIP. | Friendly invalid backup message appears. |  |  |
| TC-BACKUP-010 | Backup and Restore | Restore confirmation appears | Click Restore Backup. | Warning confirmation appears before overwrite. |  |  |
| TC-BACKUP-011 | Backup and Restore | Last backup date updates | Create backup. | Last backup date updates in Backup and Settings. |  |  |
| TC-BACKUP-012 | Backup and Restore | Backup reminder appears after configured days | Set reminder days low and simulate old backup date. | Reminder message appears. |  |  |
| TC-SETTINGS-001 | Settings | Change current school year | Edit Current School Year and save. | Setting saves and is used by import defaults. |  |  |
| TC-SETTINGS-002 | Settings | Change default template | Select template and save. | Confirmation appears; default template updates. |  |  |
| TC-SETTINGS-003 | Settings | Change default printer | Select printer and save. | Default printer setting saves. |  |  |
| TC-SETTINGS-004 | Settings | Change backup location | Browse/select backup folder and save. | Backup location setting saves. |  |  |
| TC-SETTINGS-005 | Settings | Change backup reminder days | Enter valid days and save. | Reminder days setting saves. |  |  |
| TC-SETTINGS-006 | Settings | Change main passcode | Enter new passcode and save. | Confirmation appears; new passcode works on next login. |  |  |
| TC-SETTINGS-007 | Settings | Add facilitator | Enter facilitator name and add. | Facilitator appears in list. |  |  |
| TC-SETTINGS-008 | Settings | Edit facilitator | Select facilitator, edit fields, update. | Facilitator record updates. |  |  |
| TC-SETTINGS-009 | Settings | Remove facilitator | Select facilitator and remove. | Facilitator is deleted from list. |  |  |
| TC-SETTINGS-010 | Settings | Optional school name saves | Enter school name and save. | SchoolName setting saves; no logo/address required. |  |  |
| TC-SETTINGS-011 | Settings | School logo and school address are not required | Leave logo/address absent and save all settings. | Settings save successfully. |  |  |
