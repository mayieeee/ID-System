# Version 1 Manual Testing Workflow

Use this checklist on the target computer before presentation or deployment. Fill in **Actual Result**, **Status**, and **Notes** while testing.

Status suggestions: `Pass`, `Fail`, `Needs Fix`, `Retest`.

| Test ID | Module | Test Scenario | Steps | Expected Result | Actual Result | Status | Notes |
|---|---|---|---|---|---|---|---|
| WC-001 | Webcam Capture | Detect camera devices | Open Photo Management > Webcam Capture. Check webcam dropdown. | Available cameras are listed, or a friendly no-camera message appears. |  |  |  |
| WC-002 | Webcam Capture | Select existing student by filters | Choose School Year, Grade Level, Section, then Student. | Selected Student panel shows fullname, LRN, grade, section, track, photo status, and current photo/placeholder. |  |  |  |
| WC-003 | Webcam Capture | Select student by search | Search by LRN or fullname and select a result. | Correct student appears in Selected Student panel. |  |  |  |
| WC-004 | Webcam Capture | Block capture without selected student | Clear selection, then try Capture Photo. | Capture is blocked with friendly message: select a student first. |  |  |  |
| WC-005 | Webcam Capture | Initialize camera | Select camera and click Initialize Camera. | Live preview appears without freezing the app. |  |  |  |
| WC-006 | Webcam Capture | Capture and save photo | Select student, initialize camera, capture photo, proceed to crop/auto-crop. | Original photo saves to `Storage/Photos/Original`; processed photo saves to `Storage/Photos/Processed`; preview updates. |  |  |  |
| WC-007 | Webcam Capture | Refresh Student Records preview | After webcam capture, open Student Records Board View. | Student card and details panel show the new photo, not an old cached image. |  |  |  |
| PR-001 | Printer / Size | A4 portrait, 1 ID | Select A4, Portrait, 1 cm spacing, 1 ID per page, Front Only. Generate preview and print test page. | ID prints at 5.5 cm x 8.5 cm for portrait template, not stretched. |  |  | Measure with ruler. |
| PR-002 | Printer / Size | A4, 10 IDs max | Select A4, suitable orientation/rotation, 10 IDs per page, 1 cm spacing. | Preview fits without compressing IDs, or shows warning if layout cannot fit. |  |  |  |
| PR-003 | Printer / Size | Short / Letter paper | Select Short/Letter 8.5 x 11, generate preview. | Preview uses selected paper size and keeps ID real-world size. |  |  |  |
| PR-004 | Printer / Size | Portrait orientation | Select Portrait paper orientation and generate preview. | Page preview changes to portrait paper orientation. |  |  |  |
| PR-005 | Printer / Size | Landscape orientation | Select Landscape paper orientation and generate preview. | Page preview changes to landscape paper orientation. |  |  |  |
| PR-006 | Printer / Size | Rotate 90 degrees | Select Rotate 90° for Printing and generate preview. | IDs rotate on paper while keeping actual size. |  |  |  |
| PR-007 | Printer / Size | Print Front Only | Select Front Only and print/preview. | Only front pages are generated/printed. |  |  |  |
| PR-008 | Printer / Size | Print Back Only | Select Back Only and print/preview. | Only back pages are generated/printed. |  |  |  |
| PR-009 | Printer / Size | Print Front and Back | Select Front and Back and generate preview. | Front and back pages are generated in order. |  |  |  |
| PR-010 | Printer / Size | Printer scaling check | In Windows print dialog, ensure scale is 100% / Actual Size if available. Print sample. | Physical ID remains 5.5 cm x 8.5 cm. |  |  | Printer drivers may alter margins. |
| BR-001 | Backup / Restore | Create backup ZIP | Open Backup and Restore, choose destination, click Create Backup. | ZIP is created successfully. |  |  |  |
| BR-002 | Backup / Restore | Backup contents | Open ZIP and inspect entries. | ZIP includes database, Original, Processed, Previews, Deleted, Signatures, Templates, TemplateLayouts. |  |  |  |
| BR-003 | Backup / Restore | Restore backup safely | Close app, reopen app, choose valid ZIP, restore with confirmation. | Restore completes with friendly success message. |  |  | Prefer testing on copied data. |
| BR-004 | Backup / Restore | Database restored | After restore, open Student Records. | Students and edits from backup are present. |  |  |  |
| BR-005 | Backup / Restore | Photos restored | Open Student Records Board View. | Student photos/previews return correctly. |  |  |  |
| BR-006 | Backup / Restore | Templates restored | Open Template Manager and ID Preview. | Templates and TemplateLayouts return correctly. |  |  |  |
| BR-007 | Backup / Restore | Settings restored | Check Settings page. | passcode/default template/printer/backup reminder values are restored. |  |  |  |
| EX-001 | Excel Import | Import 100 records | Import valid Excel file with 100 rows. | Preview loads, import completes, Student Records shows records. |  |  |  |
| EX-002 | Excel Import | Import 500 records | Import valid Excel file with 500 rows. | Import completes without app freeze or crash. |  |  |  |
| EX-003 | Excel Import | Import 1000+ records | Import valid Excel file with 1000+ rows. | Import completes; search and section navigation remain usable. |  |  |  |
| EX-004 | Excel Import | Duplicate LRN update | Re-import same file with update duplicates enabled. | Confirmation appears; existing records update. |  |  |  |
| EX-005 | Excel Import | Duplicate LRN skip | Re-import same file with skip duplicates. | Duplicates are skipped and summary shows duplicate count. |  |  |  |
| EX-006 | Excel Import | Missing LRN | Import file with blank LRN row. | Row appears in error list and is not imported. |  |  |  |
| EX-007 | Excel Import | Missing Fullname | Import file with blank Fullname row. | Row appears in error list and is not imported. |  |  |  |
| EX-008 | Excel Import | Missing required columns | Import file without Fullname or ID No./LRN column. | Import does not crash; friendly missing column message appears. |  |  |  |
| PH-001 | Auto Match & Crop | Match LRN filenames | Select folder with files named as student LRNs. Start Auto Match & Crop. | Matching summary counts matched photos correctly. |  |  |  |
| PH-002 | Auto Match & Crop | Unmatched files | Include image with filename not matching any LRN. | Unmatched count increases; app continues. |  |  |  |
| PH-003 | Auto Match & Crop | Duplicate photo filenames | Include duplicate LRN photos if possible. | Duplicate/unhandled file is reported or skipped safely. |  |  |  |
| PH-004 | Auto Match & Crop | JPG/JPEG/PNG support | Include `.jpg`, `.jpeg`, and `.png` files. | Supported images are scanned and processed. |  |  |  |
| PH-005 | Auto Match & Crop | Many photos at once | Process a large folder of photos. | App remains responsive enough and shows summary when done. |  |  |  |
| PH-006 | Auto Match & Crop | Preview refresh | After processing, open Student Records Board View. | Cards show clean preview/processed photos. |  |  |  |
| TM-001 | Template Manager | Add template | Open Template Manager > Add Template. Enter name, front image, back image, orientation, ID size. Save. | Template appears in Choose Template list. |  |  |  |
| TM-002 | Template Field Editor | Edit front fields | Select template, click Edit Fields, choose Front, move/resize fields, Save Layout. | Layout saves successfully. |  |  |  |
| TM-003 | Template Field Editor | Edit back fields | Choose Back, move/resize fields, Save Layout. | Back layout saves successfully. |  |  |  |
| TM-004 | Template Manager | Preview immediately after save | Save layout, then click Sample Preview. | Preview reflects latest field positions. |  |  |  |
| TM-005 | Template Manager | Persist after restart | Close and reopen app, preview same template. | Field positions remain saved. |  |  |  |
| TM-006 | Template Manager | Set default template | Select template and click Set as Default. Reopen Template Manager. | Selected template remains default; system does not force another template. |  |  |  |
| TM-007 | Template Manager | Delete/disable template | Select non-only active template, click Delete Template, confirm. | Template is removed from active list without deleting stored files. |  |  |  |
| TM-008 | ID Preview | Uses updated layout | Select same template in ID Preview and generate preview. | Rendered ID uses edited JSON layout, not fallback or stale layout. |  |  |  |
| IP-001 | ID Preview / Printing | Click row selection | Click anywhere on a student row. | Student is selected/unselected for printing with one click. |  |  |  |
| IP-002 | ID Preview / Printing | Drag row selection | Click and drag across multiple rows. | Rows touched by drag become selected/unselected consistently. |  |  |  |
| IP-003 | ID Preview / Printing | Selected count | Select and unselect students. | Selected count updates immediately. |  |  |  |
| IP-004 | ID Preview / Printing | Generate preview | Select students/template/settings and generate preview. | Preview pages render without stretching/distortion. |  |  |  |
| IP-005 | ID Preview / Printing | Page navigation | Use previous/next arrows and page number selector. | Preview changes page and disables arrows at first/last page. |  |  |  |
| IP-006 | ID Preview / Printing | Zoom controls | Use Zoom In, Zoom Out, Reset Zoom. | Preview zoom changes; controls do not move/scale. |  |  |  |
| IP-007 | ID Preview / Printing | Click-to-zoom | Click a specific ID/area in preview. | Preview zooms toward clicked area if implemented. |  |  |  |
| IP-008 | ID Preview / Printing | Print dialog | Click Print. | Standard Windows print dialog/job flow appears; missing inputs show friendly validation. |  |  |  |
| SR-001 | Student Records | Folder-style navigation | Open Student Records. | Shows Recently Opened and School Year folders. |  |  |  |
| SR-002 | Student Records | School year folders | Click a school year folder. | Section folders appear for that school year. |  |  |  |
| SR-003 | Student Records | Section folders | Click a section folder. | Students in that section load. |  |  |  |
| SR-004 | Student Records | List view | Switch to List View. | Table shows LRN, Fullname, Sex, Track Code, Photo Status, Actions. |  |  |  |
| SR-005 | Student Records | Board/photo view | Switch to Board View. | Cards wrap into rows and scroll vertically only. |  |  |  |
| SR-006 | Student Records | Details panel | Click student row/card. | Right-side details panel opens with student info and clean photo preview. |  |  |  |
| SR-007 | Student Records | Add/replace photo | Use Add / Replace Photo. | Photo saves, preview refreshes, no crop overlay appears in normal preview. |  |  |  |
| SR-008 | Student Records | Remove photo | Use Remove Photo and confirm. | DB photo paths clear, files move to Deleted if possible, No Photo placeholder appears. |  |  |  |
| SR-009 | Student Records | Add/replace signature | Use Add / Replace Signature. | Signature path saves and can be used by template rendering. |  |  |  |
| SR-010 | Student Records | Send to print preview | Open details panel and click Send to Print Preview. | ID Preview opens with selected student loaded. |  |  |  |
| SR-011 | Student Records | Return context | From ID Preview, click Back to Student Records. | Returns to same school year/section/view mode when possible. |  |  |  |

## Known Risks Before Deployment

- **Webcam driver differences:** Some cameras may not appear, may be used by another app, or may need Windows privacy permission enabled.
- **Printer margin/scale differences:** Printer drivers may shrink, fit-to-page, or enforce unprintable margins. Always test with `Actual Size` / `100%` if available.
- **Large image folder performance:** Thousands of high-resolution images may process slowly on older office computers. Test with the real expected photo folder size.
- **AppData/file path issues:** The live database, stored photos, templates, and layouts are in `%AppData%/SchoolIDManagement`. Confirm the Windows user account has write permission.
- **Backup restore safety:** Restore replaces local data. Test restore using a known backup and close other app instances before restoring.

## Final Go / No-Go Checks

- Build passes with 0 errors.
- Access passcode works.
- Import, photo matching, template rendering, print preview, backup, restore, and settings each pass at least one real workflow test.
- Physical printed ID size is confirmed with a ruler.
- A fresh backup ZIP is created before deployment.
