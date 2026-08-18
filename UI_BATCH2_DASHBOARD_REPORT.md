# UI Batch 2 — Dashboard Redesign Verification

## Starting State

- Starting commit: `4d890d1 Complete UI Batch 1 global design system and navigation`
- Branch: `full-system-improvement`
- Initial build: Passed, 0 warnings, 0 errors
- Initial tests: 181 passed, 0 failed, 0 skipped
- Ending state: Batch 2 Dashboard changes are present in the working tree and intentionally uncommitted for review.

UI Batch 1 was reviewed and committed separately before Dashboard work began. Its checkpoint is not mixed with this batch.

## Previous Dashboard

- Layout: six large module cards, a backup reminder, and four global summary cards.
- Existing metrics: all students, photos, templates, and prints, without an explicit default-school-year scope.
- Existing actions: Import, Students, Photos, Printing, Backup, and Settings.
- Data behavior: six independent scalar SQLite reads; values were global rather than scoped to the configured school year.
- Failure behavior: infrastructure errors were caught and displayed as zero values, so failure was indistinguishable from a legitimate empty database.
- Operational gaps: no current-school-year context, no recent sections, no bounded operator-facing activity, and no intentional empty state.

## New Dashboard Structure

- Header: concise operational overview under the existing Batch 1 shell page header.
- School-year context: compact `Current School Year` panel sourced from `DefaultSchoolYear`; displays `Not configured` rather than inventing a year.
- Summary cards: Total Students, With Photos, Missing Photos, and Sections.
- Quick actions: Import Students, Student Records, Manage Photos, and Print IDs.
- Recent sections: up to five MRU Student Records sections plus `View Records`.
- Recent activity/status: latest five translated operator-facing audit events, `View Audit Log`, and compact backup-due status.
- States: intentional no-students, no-recent-sections, and no-recent-activity states; a separate load-error panel with Retry.

The Dashboard consumes Batch 1 typography, colors, cards, buttons, badges, borders, navigation, and spacing. It adds no charts, Canvas layouts, animation, polling, or heavy visual effects.

## Metric Definitions

### Total Students

- Definition: active/non-archived student records whose `SchoolYear` equals the configured `DefaultSchoolYear`.
- Data source: aggregate query over `Students`.
- Scope: current configured school year only.

### With Photos

- Definition: students in the same active/current-year scope whose normalized existing photo status is not `No Photo`.
- Normalization: null, empty, and legacy `Missing Photo` values are treated as `No Photo`; all other existing statuses indicate that a photo is available. `Needs Manual Fix` therefore remains a photo-present state, matching Photo Management semantics.
- Data source: the same aggregate query over `Students`.
- Scope: current configured school year only.

### Missing Photos

- Definition: students in the same active/current-year scope whose normalized photo status is `No Photo`.
- Data source: the same aggregate query over `Students`.
- Scope: current configured school year only.

### Sections

- Definition: distinct year-level and section pairs present across `Year1/Y1Section` through `Year4/Y4Section`, using the existing Student Records membership structure.
- Data source: aggregate CTE projection over scoped `Students`.
- Scope: current configured school year only.

No “ready to print” metric was introduced because the system has no single defensible readiness definition.

## Data Architecture

- Dashboard service/projection: `DashboardService.GetDashboard()` returns a lightweight `DashboardSnapshot` containing summary counts, school year, bounded recent sections, bounded activity, and backup status.
- Queries per load: three when there is no MRU setting; four when recent sections exist.
- Query breakdown: one settings projection, one aggregate summary, one bounded audit projection, and—only when requested—one existing optimized recent-section projection.
- Full Student objects materialized: 0.
- N+1 queries: none.
- Refresh behavior: MainWindow constructs a fresh Dashboard when the app starts or the user returns through navigation. Retry explicitly reloads after failure. There is no timer or polling loop.
- Failure behavior: a failed read hides metric data and shows a distinct error state with Retry; legitimate zero counts remain visible as zero.
- Writes on Dashboard open: none, including no viewing audit entry.

## Quick Actions

- Import Students → existing `import` route → Import Excel
- Student Records → existing `students` route → Student Records
- Manage Photos → existing `photos` route → Photo Management
- Print IDs → existing `printing` route → ID Preview and Printing

The actions navigate only; they do not start imports, photo processing, or printing. Interactive UI automation confirmed the Import Students shortcut and return to Dashboard, with the normal shell selected-state behavior retained.

## Recent Sections

- Source: existing `RecentSections` MRU setting and `StudentService.GetRecentSectionFolders`, which uses the optimized Student Records query path.
- Limit: 5.
- Ordering: stored MRU order.
- Projection: school year, year level, section identity, and efficient student count; no section student list is loaded.
- Click behavior: opens the existing Student Records module. The shell has no safe parameterized section-deep-link route, so Batch 2 does not duplicate Student Records hierarchy or membership logic.
- Empty state: explains that recently opened Student Records sections will appear here.

## Recent Activity

- Source: existing `AuditLogs` records only.
- Limit: latest 5 operator-facing entries.
- Included workflows: import, photo batch, backup/restore, template changes, ID printing, and settings changes.
- Display mapping: stored event categories are translated to concise staff-facing titles without changing stored audit semantics. Result remains explicit as Success, Failure, or Cancelled, so status does not rely on color alone.
- Duplicate handling: identical event/result/summary entries within the same minute are collapsed for display, preventing repeated initialization records from crowding the feed.
- Technical/security events are excluded from the Dashboard and remain available in Audit Log.

## Performance

Generated disposable databases used multiple grades/sections and alternating photo statuses. Measurements are single test-host observations and memory deltas are naturally noisy.

| Fixture | Load elapsed | Queries | Projected rows | Working-set delta | Private-memory delta | Handle delta |
|---:|---:|---:|---:|---:|---:|---:|
| 100 students | 2.23 ms | 4 | 13 | +679,936 B | +548,864 B | 0 |
| 500 students | 11.97 ms | 4 | 13 | +135,168 B | +24,576 B | 0 |
| 2,000 students | 42.55 ms | 4 | 13 | +917,504 B | +1,126,400 B | 0 |
| 5,000 students | 126.82 ms | 4 | 13 | +3,768,320 B | +2,904,064 B | 0 |

The query count and projection-row count remain bounded as student volume increases. The 5,000-student fixture creates no 5,000-item `Student` collection and completed well below the two-second test threshold.

## Automated Coverage

Eleven focused Dashboard cases verify:

- configured-school-year scoping;
- exact summary, photo-status, and section counts;
- legacy missing-photo normalization;
- bounded MRU order and existing membership projection;
- bounded, mapped operator-facing activity;
- quick-action destinations and recent-section route;
- intentional empty state;
- injected failure and Retry behavior;
- targeted 100/500/2,000/5,000-student loads.

The existing primary-module smoke test constructs the Dashboard and all listed primary modules with the Batch 1 resources.

## Visual Testing

- 1920×1080 at 125% scaling: Passed. Empty and populated Dashboard states were inspected at the top and lower scroll positions.
- Native 1366×768 display: Not available and not claimed.
- Constrained-size approximation: Passed using a 1366×768 WPF window at 125% scaling. Header context, all four summary cards, all four quick actions, recent sections/activity, selected sidebar state, and vertical scrolling remained usable without horizontal overflow or overlap.
- 100% scaling: Not available in this environment and not claimed.

Visual checklist result: readable counts, unclipped labels at the tested target sizes, obvious keyboard-focusable quick actions, scannable recent sections, understandable activity rows, intentional empty states, correct sidebar state, functional scrolling, and no 125% overlap. The official authenticity of the existing logo remains pending school confirmation; the asset was not changed.

## Regression

- `dotnet clean`: Passed
- `dotnet restore`: Passed
- Release build: Passed
- Warnings: 0
- Errors: 0
- Tests passed: 192
- Tests failed: 0
- Tests skipped: 0
- Full-suite duration: 2 minutes 37 seconds

## Changes

### Files created

- `Models/DashboardActivity.cs`
- `Models/DashboardSnapshot.cs`
- `SchoolIdManagementSystem.Tests/DashboardRedesignTests.cs`
- `UI_BATCH2_DASHBOARD_REPORT.md`

### Files modified

- `Models/DashboardMetric.cs`
- `Models/DashboardSummary.cs`
- `Services/DashboardService.cs`
- `ViewModels/DashboardViewModel.cs`
- `Views/DashboardView.xaml`

- Packages added: None
- Schema changes: None
- Migrations changed: No
- Core workflow semantics changed: No
- Read-only Dashboard projections/queries added: Yes
- Other module XAML/workflows redesigned: No
- Publishing/installer work performed: No

## Deferred Work

- UI Batch 3 — Student Records
- UI Batch 4 — Photo Management
- UI Batch 5 — Excel Import
- UI Batch 6 — ID Preview and Printing
- UI Batch 7 — Template Manager / Template Maker
- UI Batch 8 — Administrative screens

Batch 2 stops here pending review.
