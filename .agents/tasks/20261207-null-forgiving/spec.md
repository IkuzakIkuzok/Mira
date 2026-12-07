# Remove null-forgiving operators that rely on callers

- Status: Approved
- Task ID: 20261207-null-forgiving
- Branch: agents/null-forgiving

---

## 1. Objective

Product code uses the null-forgiving operator `!` in six places. Each one silences the compiler because some other
code (a caller, a sibling field, an earlier filter) is expected to have checked the value. Replace these with code whose
own structure guarantees the value, or that fails with an explicit, documented exception, so that no method depends on
an unstated promise from elsewhere. Behavior is unchanged.

## 2. Requirements

- R1: The product projects (`Mira`, `Mira.Core`) contain no null-forgiving operator except the three `SelectedItem!` casts kept in 3 (item 5): two in
  `MainForm.CurrentSettings` and one in `TimeDomainAnalysisForm.BindAsync`.
- R2: Observable behavior is unchanged for every valid input (plots, view bounds, recording-time summaries).
- R3: Where a precondition cannot be expressed in the type system, violating it throws an exception with a clear
  message at the method that owns the precondition.

## 3. Design

> Everything in this section is **Fixed**. Neither Codex nor Claude changes it without human approval.

### 3.1 Public API

No change to public or internal signatures, except the private `PlotView.AreaZoomBounds`, which takes the drag start
as a parameter.

### 3.2 Per-site changes

1. `PlotView.SeriesPainter.Add` (`_markerBrush!`, `_weakPen!`): draw a marker only when both resources exist, using
   pattern matching on the fields themselves (for example `this._weakPen is { } weakPen && this._markerBrush is
   { } brush`) instead of `this._series.Markers`. The constructor creates both exactly when `series.Markers` is true
   (the brush also for lines), so the set of drawn markers is unchanged.
2. `PlotView.AreaZoomBounds` (`_areaZoomStart!.Value`): becomes `AreaZoomBounds(PointF start)`. `FinishAreaZoom` passes
   the start it already pattern-matched; `DrawAreaZoom` replaces its `HasValue` check with
   `if (this._areaZoomStart is not { } start) return;` and passes `start`.
3. `WaveformSet` constructor (`w.RecordedAt!.Value`): `FirstRecordedAt` and `LastRecordedAt` become
   `this.Waveforms.Min(w => w.RecordedAt)` and `.Max(...)` (the generic LINQ overloads skip null and return null when
   every value is null). The intermediate array is removed. Results are identical, including null when no
   acquisition has a time.
4. `SelectionPlotData.PhasePlotPoint` (`point.ElapsedSeconds!.Value`): in elapsed mode, a block without an elapsed time
   throws `InvalidOperationException` with the message
   `"Block {BlockIndex + 1} has no elapsed time; elapsed mode requires one."` (via `?? throw`). The XML summary states
   the precondition. Today the same input already throws `InvalidOperationException` from `Nullable<T>.Value`; only the
   message and the explicitness change. All four callers keep their existing checks.
5. Kept: `MainForm.CurrentSettings` and `TimeDomainAnalysisForm.BindAsync` cast `ComboBox.SelectedItem!`.
   Reason: WinForms types `SelectedItem` as `object?`; both combo boxes are `DropDownList`, filled and given a
   selection in the same class's constructor, and nothing clears it. A broken invariant already fails immediately at
   that line (unboxing null throws). No `Debug.Assert` is added (Release-only tests would not exercise it).

## 4. Constraints

- Compatibility: no public/internal API change; no persisted-format change.
- Do not modify: anything beyond the four sites above and their tests.
- Conventions: follow `.editorconfig`; run `dotnet format Mira.slnx` before Validation.
- No `Debug.Assert` and no new suppression (`!`, `#pragma`, `SuppressMessage`).

## 5. Non-goals

- Other nullable cleanups, refactoring of the callers' checks, or changing `PhasePlotPoint`'s callers.
- Changing how missing recording times are interpreted.

## 6. Implementation freedom

- Local variable names; whether `PhasePlotPoint` keeps a single expression.
- Test file layout.

## 7. Acceptance criteria

| ID | Condition / input | Expected result | Requirement | Verification |
|----|-------------------|-----------------|-------------|--------------|
| A1 | Search `Mira` and `Mira.Core` sources for the null-forgiving operator | Only the three `SelectedItem!` casts remain | R1 | Review |
| A2 | Existing Core and UI tests | Pass unchanged | R2 | Automated |
| A3 | `WaveformSet` where no acquisition has a recording time | `FirstRecordedAt` and `LastRecordedAt` are null | R2 | Automated (Core, `WaveformSetTests`) |
| A4 | `WaveformSet` with times 5 s, missing, 2 s, 9 s (existing test) | 2 s and 9 s | R2 | Automated (existing) |
| A5 | `PhasePlotPoint(points, i, elapsed: true)` for a block without an elapsed time | `InvalidOperationException` with the exact message in 3.2 item 4; with `elapsed: false` the same block maps to its acquisition center | R3 | Automated (UI test project, next to the existing `SelectionPlotDataTests`) |
| A6 | Plots with markers, lines only, and weak points; Shift+drag area zoom on spectrum and Complex plane | Drawn and zoomed as before (covered by the existing UI tests for markers, weak points and area zoom) | R2 | Automated (existing UI) |

## 8. Validation

```sh
dotnet format Mira.slnx --verify-no-changes --severity info
dotnet build Mira.slnx -c Release -warnaserror
dotnet test Mira.slnx -c Release --filter "Category!=UI"
```

UI tests (run by Claude only after the human's go-ahead; see CLAUDE.md §1):

```sh
dotnet test Mira.slnx -c Release --filter "Category=UI"
```

## 9. Open questions

- None.
