# F14 Final Print Quality Report

## Starting State

```text
Starting F14 commit: d820173 Complete F13 SQLite concurrency hardening
Ending F14 implementation commit: 7ddc07d Complete F14 final print quality hardening
Branch: full-system-improvement
Preview DPI before F14: approximately 96 DPI
Final-print DPI before F14: approximately 96 DPI (same raster page as preview)
Current physical card dimensions: 85 mm × 55 mm, or 55 mm × 85 mm by orientation
Current supported paper presets: A4, Short / Letter, Long / 8.5 x 13, Legal / 8.5 x 14
```

The F14 starting tree contained five incomplete, F14-scoped changes. They were inspected, completed, tested, and included in the implementation commit. No unrelated changes were present.

## Previous Print Architecture

- `TemplateRendererService` interpreted each template side and produced a raster at the template background's pixel dimensions, tagged at 96 DPI.
- `PrintLayoutService` composed an entire paper page into a 96-DPI `RenderTargetBitmap` using centimeter-to-DIP calculations.
- The preview cache retained only the current/previous/next page, as required by F01.
- The on-demand print paginator requested a page as needed, but wrapped that same 96-DPI preview bitmap in a WPF `Image`; therefore the printer received preview-quality raster content.
- Paper size was passed to `PrintTicket`, but the path did not explicitly request 100% scaling or validate reported media/imageable-area capability before submission.
- Front/back sequence was paired per student chunk: Front 1, Back 1, Front 2, Back 2.

## New Architecture

- `PhysicalPageLayout` is the shared source of truth for paper dimensions, card rectangles, margins, gaps, capacity, ordering, and rotation. Measurements are stored as `double` millimeters and converted centrally through `PhysicalUnitConverter`.
- Preview remains a 96-DPI full-page raster with the F01 three-bitmap cache and cancellation/version behavior unchanged.
- Final print renders each card side at 300 DPI from the same `TemplateRendererService`, then places those card rasters on a physically dimensioned WPF `DrawingVisual` page. A full 300-DPI paper bitmap is not created.
- The final paginator renders only the page requested by the printer and retains zero completed pages. Its measured peak was one concurrent page render.
- Final card rendering reads the full cached template background and the student's processed photo (original-photo fallback remains unchanged); it does not read `PhotoPreviewPath`.
- The print ticket requests the selected media, orientation, 100% scaling, and high output quality. Reported unsupported media or insufficient imageable area blocks submission rather than shrinking cards. Unreadable capabilities produce a warning while exact application geometry is preserved.
- The design remains one template engine. Existing template coordinate semantics are scaled into the physical card rectangle; nonstandard background aspect ratios retain the previous stretch-to-card policy.

This is a pragmatic hybrid: 300-DPI raster cards for compatibility with the existing template engine, positioned on a vector/DIP paper page. It improves text/photo/template sharpness without creating high-resolution bitmaps for every sheet.

## Physical Geometry

```text
Card long edge: 85.0 mm
Card short edge: 55.0 mm
Layout margin: 4.5 mm
Default horizontal gap: 2.5 mm
Default vertical gap: 2.5 mm
Internal mathematical tolerance: 0.01 mm
Physical acceptance tolerance: ±0.5 mm

A4: 210.0 × 297.0 mm
Short / Letter: 215.9 × 279.4 mm
Long / 8.5 x 13: 215.9 × 330.2 mm
Legal / 8.5 x 14: 215.9 × 355.6 mm
```

Landscape swaps physical page width and height before layout. Tests fill every supported paper/orientation to calculated capacity and verify that no card bounds overflow. No preset correction was needed.

## Preview vs Print

```text
Preview DPI: 96
Final print DPI: 300

Preview physical card size: 85 × 55 mm (or 55 × 85 mm by orientation)
Print physical card size: 85 × 55 mm (or 55 × 85 mm by orientation)

Preview retained-page limit: 3 page bitmaps
Final-print retained-page behavior: 0 completed pages retained; 1 page rendered on demand
```

Preview zoom remains display-only and does not mutate the shared physical layout, print DPI, margins, gaps, or card count.

## Front/Back Behavior

```text
Front only: front pages in ascending student-chunk order
Back only: back pages in ascending student-chunk order
Front + back: Front 1, Back 1, Front 2, Back 2, ...
Back-side ordering: same student offsets and slot rectangles as the corresponding front
Mirroring: none
Implicit rotation: none
Explicit rotation: existing Rotate 90° for Printing option rotates cards 90°
```

No new duplex convention was invented. Operators must validate the correct manual paper-flip direction for each printer using the checklist.

## DPI Evaluation

Warm-cache representative landscape card with text fields:

```text
96 DPI:  2.730 ms, 321 × 208 px, approximately 0.25 MiB active bitmap
150 DPI: 4.514 ms, 502 × 325 px, approximately 0.62 MiB active bitmap
300 DPI: 16.188 ms, 1004 × 650 px, approximately 2.49 MiB active bitmap
600 DPI: not tested; not required for the selected policy
```

`FINAL PRINT QUALITY POLICY:` Render card sides at 300 DPI. This produces the expected approximately 1004 × 650 pixels for an 85 × 55 mm landscape card, provides materially more detail than preview, and keeps a ten-card active page practical. 600 DPI was not selected because it would quadruple card bitmap memory over 300 DPI without demonstrated school-office benefit.

## Large Job Measurements

These measurements use generated disposable students, one representative page rendered at each quality, and descriptor-only preparation for the complete job. Process figures include the .NET test host and WPF runtime; they are observations, not hard product limits.

```text
10 IDs:
  Pages: 2; preview preparation: 0.049 ms; 96-DPI page: 55.451 ms;
  300-DPI page: 194.417 ms; working set: 124.4 MiB; private: 75.2 MiB;
  handles: 438; retained high-resolution pages: 0; peak concurrent renders: 1

100 IDs:
  Pages: 20; preview preparation: 0.116 ms; 96-DPI page: 58.496 ms;
  300-DPI page: 182.026 ms; working set: 123.9 MiB; private: 74.3 MiB;
  handles: 438; retained high-resolution pages: 0; peak concurrent renders: 1

500 IDs:
  Pages: 100; preview preparation: 3.320 ms; 96-DPI page: 148.820 ms (cold WPF sample);
  300-DPI page: 184.539 ms; working set: 122.0 MiB; private: 74.5 MiB;
  handles: 433; retained high-resolution pages: 0; peak concurrent renders: 1

1,000 IDs:
  Pages: 200; preview preparation: 0.643 ms; 96-DPI page: 57.386 ms;
  300-DPI page: 171.213 ms; working set: 123.2 MiB; private: 75.1 MiB;
  handles: 438; retained high-resolution pages: 0; peak concurrent renders: 1
```

Job descriptor count grows with total pages, as intended, but rendered page retention does not. Full student photos are loaded per card render and are not added to a global cache. The F12 template layout/background cache remains bounded and reuses the single full-quality background.

## Print-to-PDF

```text
Status: Print-to-PDF: Blocked by interactive Windows Save dialog
Printer: Microsoft Print to PDF (installed)
Port: PORTPROMPT:
Paper: Not submitted
Pages: Not produced
Geometry result: Automated mathematical geometry passed; PDF geometry was not measured
Limitation: unattended output requires interaction with the Windows Save dialog
```

No PDF job was submitted, so PDF output is not claimed as validated.

## Physical Validation

```text
Physical printer validation: Not performed
Card width measured: Not measured
Card height measured: Not measured
Margin/gap result: Not measured
Front/back result: Not measured
```

Installed physical printers were only enumerated. No physical print job was sent. The test-only calibration renderer and `F14_MANUAL_PRINT_ACCEPTANCE.md` are ready for a separately authorized printer/driver acceptance session.

## Automated Tests

All new F14 tests passed:

1. 25.4 mm equals one inch.
2. One inch equals 96 WPF DIPs, including reverse conversion.
3. 85 × 55 mm pixel dimensions derive correctly at 96, 150, and 300 DPI.
4. One landscape card is exactly 85 × 55 mm.
5. DPI changes pixel density, not physical dimensions.
6. Preview and print share the same physical layout/card bounds.
7. Every supported paper preset has the verified physical dimensions.
8. Landscape swaps page width and height.
9. Full-capacity layouts never overflow any supported paper/orientation.
10. Exact capacity yields one page and capacity plus one yields two.
11. Final rendering uses 300 DPI rather than preview DPI.
12. Processed student photo is selected instead of the UI thumbnail.
13. Full template background remains in the bounded F12 cache with one decode.
14. A known field rectangle is positioned correctly at 300 DPI using pixel probes.
15. F01 descriptors do not pre-render and preview cache limit remains three.
16. Final paginator retains zero rendered pages.
17. A 500-ID paired job remains bounded at zero retained/one active print page.
18. Front-only ordering is stable.
19. Back-only ordering is stable.
20. Front/back ordering is paired per chunk.
21. Back mapping uses the same slots with no implicit mirroring/rotation.
22. Preview zoom does not mutate print geometry.
23. Print-dialog cancellation creates no page, paginator render, or submission.
24. Insufficient imageable area rejects the job without shrinking cards.
25. Unknown capabilities continue with an explicit exact-geometry warning.
26. Landscape media capability accepts drivers that report portrait media dimensions.
27. Calibration sheet uses selected physical paper dimensions.
28. Large-job profiles for 10, 100, 500, and 1,000 IDs report bounded behavior.
29. Warm-cache 96/150/300-DPI comparison reports derived dimensions, timing, and active bitmap memory.

## Regression

```text
dotnet clean: Passed
dotnet restore: Passed
Release build: Passed
Warnings: 0
Errors: 0

Full automated suite:
Tests passed: 180
Tests failed: 0
Tests skipped: 0
Duration: 1 minute 44 seconds

Explicit F01–F13/F16 and primary-module regression rerun:
Tests passed: 142
Tests failed: 0
Tests skipped: 0
Duration: 1 minute 36 seconds
```

The full run includes all existing tests, F14 tests, authentication tests, and primary-module smoke tests.

## Changes

Created:

- `Models/PhysicalPageLayout.cs`
- `Models/PrintRenderOptions.cs`
- `Models/PrintSubmissionResult.cs`
- `Services/PhysicalUnitConverter.cs`
- `Services/PrintCalibrationSheetService.cs`
- `SchoolIdManagementSystem.Tests/F14PrintQualityTests.cs`
- `SchoolIdManagementSystem.Tests/F14PrintPerformanceTests.cs`
- `F14_MANUAL_PRINT_ACCEPTANCE.md`

Modified:

- `Models/PrintPreviewPage.cs`
- `Services/PrintLayoutService.cs`
- `Services/TemplateRendererService.cs`
- `Services/DirectPrintService.cs`
- `ViewModels/IdPreviewPrintingViewModel.cs`

```text
Schema changes: None
New packages: None
Database policy changes: None
Template JSON semantic changes: None
UI redesign: None
Publish/installer work: None
```

Compatibility impact: existing templates, print modes, preview cache, rotation option, and printer selection remain in place. The print path now refuses a reported incompatible exact-size layout instead of submitting a silently scaled sheet. Unknown printer capabilities produce a warning because not every driver reports trustworthy values.

## Known Limitations

- Printer drivers can override application `PrintTicket` requests such as 100% scaling or high quality. Only a measured calibration print proves a specific driver/printer combination.
- Physical printer validation was not performed and remains required for real-school printer calibration.
- Microsoft Print to PDF is installed, but unattended validation is blocked by its interactive Save dialog; no PDF output was produced or measured.
- Media capability names and imageable areas vary by driver. Unreported capabilities cannot be conclusively validated before submission.
- Existing nonstandard template background aspect ratios retain the established stretch-to-card behavior.
- The application does not introduce automatic duplex mirroring; manual flip direction remains printer-specific.
- Power loss or force-kill during spooling can leave printer-driver state or a partially submitted external spool job. F14 adds no persistent print cache and changes no database transaction/power-loss policy.
- 600-DPI output and every paper/printer combination were not tested.

F14 is complete. No publishing, installer creation, database change, or later optimization batch was started.
