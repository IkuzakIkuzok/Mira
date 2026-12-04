# Zoom to a dragged area in every plot

- Status: Approved
- Task ID: 20261204-box-zoom
- Branch: agents/box-zoom

---

## 1. Objective

Plots zoom only with Ctrl+wheel, which scales both axes around the pointer by the same factor. Users often want to
"look at this range": selecting a rectangle with the mouse and showing exactly that area is much faster and lets the
two axes change independently. Add Shift+left-drag area zoom to `PlotView`, so it works in every plot (spectrum,
Phase evolution, Complex plane, Long-term, Time domain).

## 2. Requirements

- R1: Shift+left-drag inside the plot area selects a rectangle; on release the view shows exactly that rectangle
  (independently on each axis), except on equal-scale plots, which keep equal scales (see 3.2).
- R2: While dragging, the area that will be shown is drawn over the plot.
- R3: A drag that is too small, or that is canceled, leaves the view unchanged.
- R4: Existing gestures are unchanged: left click/drag on the spectrum selects a frequency, left click on markers
  inspects/clicks points (Ctrl+click toggles time-domain blocks), Ctrl+wheel zooms, right-drag pans, double-click and
  **Reset axes** restore the view. Only a left press **with Shift alone** changes meaning.
- R5: Every on-screen gesture hint and the README mention the new gesture, and every hint line still fits at the
  window's minimum size.

## 3. Design

> Everything in this section is **Fixed**. Neither Codex nor Claude changes it without human approval.

### 3.1 Public API

No new public or internal members are required. `PlotView.IsViewAdjusted` becomes true after an area zoom that changes
the view, exactly as after Ctrl+wheel or panning.

### 3.2 Behavioral contract

- Start: left button pressed inside the plot area while `ModifierKeys == Keys.Shift` (Shift only; Shift+Ctrl or
  Shift+Alt do nothing new and keep today's behavior). The plot takes focus and mouse capture, clears the hover
  highlight, and does **not** raise `XSelected` or `PointClicked` for this press. The cursor is a cross while dragging.
- Dragging: the current corner is the pointer position clamped to the plot area. No hover inspection, frequency
  selection or panning happens during the drag. The area that would be shown (after the equal-scale adjustment below)
  is drawn with a 1 px dashed outline in `PlotStyle.SelectionCursor` and a light translucent fill of the same color,
  clipped to the plot area.
- Release of the left button: if the dragged rectangle is narrower or shorter than 5 px, nothing changes. Otherwise
  the view becomes the rectangle converted to axis coordinates (log10 on logarithmic axes, as for Ctrl+wheel).
- Equal-scale plots (`EqualScale`, the Complex plane): the start point stays fixed as one corner of a square whose
  side, in axis units, is the longer side of the dragged rectangle; the square extends from the start point toward the
  pointer on both axes, so it always contains the pointer (the shorter side is lengthened in the pointer's direction).
  The square may extend beyond the plot area on the shorter side; the rubber band is clipped there, and the shown view
  is the whole square. The 5 px rule below applies to the dragged rectangle, not to the square.
- Limits: the same validity rules as Ctrl+wheel — the new X range must be valid for the axis (positive on a log axis),
  all bounds finite, and each range at least 1e-18 axis units. Otherwise nothing changes.
- On a change: `IsViewAdjusted` becomes true, the hover highlight is cleared, and the plot repaints. The selected
  frequency, fixed I/Q range settings, and data are unaffected.
- Cancel (view unchanged, rubber band removed): Escape while dragging, pressing the right button while dragging (this
  does not start a pan), or losing mouse capture. Escape also reaches the main window's existing Escape handling,
  which cancels running work as before.
- Exceptions / null / threading: UI thread only, as today; no new exceptions.

### 3.3 Structure

- Project / namespace: `Mira` / `Mira.Controls` (`PlotView`); hint texts in `MainForm`, `LongTermAnalysisForm`,
  `TimeDomainAnalysisForm`; `README.md`.
- Hint texts (exact):
  - `MainForm.NavigationHint`:
    `Spectrum wheel: select frequency   Ctrl+Wheel: zoom   Shift+drag: zoom to area   Right-drag: pan   Double-click: reset axes`
  - `LongTermAnalysisForm` notes, second line:
    `Ctrl+wheel: zoom   Shift+drag: zoom to area   Right-drag: pan   Double-click: reset. Recording times are software timestamps.`
  - `TimeDomainAnalysisForm` notes become four lines (the gestures get their own line, because adding them to the
    second line would exceed the minimum width):
    1. `Equal-weight average of the used acquisitions after each one's preprocessing; no window is applied.`
    2. `Components not phase-locked to the acquisition start average toward zero.`
    3. `Ctrl+wheel: zoom   Shift+drag: zoom to area   Right-drag: pan   Double-click: reset.`
    4. `Ctrl+click a Phase evolution or Complex plane point in the main window to toggle its block.`
  - Measured at 96 DPI in Segoe UI 9: 653 px (status, within the 1080 px minimum main window), 667 px (Long-term,
    760 px minimum), at most 709 px (Time domain, 760 px minimum; four lines fit the 80 px notes row).
- README: the main-window navigation step and the Long-term and Time-domain sections mention
  "Shift+drag to zoom to an area" next to Ctrl+wheel.

## 4. Constraints

- Compatibility: no change to public or internal APIs or to persisted settings.
- Dependencies: none added.
- Do not modify: data analysis code, `AxisTicks`, axis/grid rendering, Ctrl+wheel and right-drag behavior.
- Conventions: follow `.editorconfig`; run `dotnet format Mira.slnx` before Validation. Keep `OnMouseDown`,
  `OnMouseMove` and `OnMouseUp` readable (one level of abstraction; extract the area-zoom steps into named methods).
- Design rules (`docs/DEVELOPMENT.md`, Units and coordinates): view bounds and navigation use axis coordinates
  (log10 on logarithmic axes); selections that leave the plot use physical units. The area zoom stays in axis
  coordinates and raises no selection.
- UI tests open real windows: they must not depend on the real keyboard state; set modifiers the way
  `MouseWheelInput` does (temporary keyboard state around the handler call).

## 5. Non-goals

- Zoom history / undo of an individual zoom (double-click and **Reset axes** remain the way back).
- Single-axis zoom gestures (for example wheel over an axis), zoom-out by dragging, or touch gestures.
- Changing which button or modifier existing gestures use.
- Linking the zoom between plots.

## 6. Implementation freedom

- Field names and helper methods inside `PlotView`; how the rubber band is stored and invalidated.
- The exact alpha of the translucent fill (light enough that data stays visible).
- Test file layout (a new `PlotAreaZoomTests` run from the existing UI test entry points is expected).

## 7. Acceptance criteria

All automated cases are UI tests (`Category=UI`). Mouse handlers are invoked on the test UI thread; Shift is applied
only around the press, like `MouseWheelInput.Press`.

| ID | Condition / input | Expected result | Requirement | Verification |
|----|-------------------|-----------------|-------------|--------------|
| A1 | Spectrum (linear axes): Shift+press at 25 %/25 % of the plot area, move to 75 %/60 %, release | X and Y bounds equal the axis values at those pixel positions (relative error ≤ 1e-9); X and Y spans change by different factors; `IsViewAdjusted` true; selected bin unchanged; `XSelected` not raised | R1, R4 | Automated |
| A2 | Spectrum with Log amplitude and Log frequency on, same drag | Bounds equal the log10 axis values at those pixels | R1 | Automated |
| A3 | Complex plane: drag a rectangle twice as wide as tall, once toward each of the four quadrants (right-down, right-up, left-down, left-up) and once taller than wide | View is square in axis units with side equal to the rectangle's longer side; the start point is the square's corner, and the square lies on the pointer's side on both axes | R1 | Automated |
| A4 | Spectrum: release outside the plot area (beyond the right and bottom edges) | Bounds use the plot area's right and bottom edges | R1 | Automated |
| A5 | Drags of 4×100 px and 100×4 px, and a Shift+click without movement on the Complex plane over a marker | View unchanged; `IsViewAdjusted` unchanged; `PointClicked` and `XSelected` not raised | R3, R4 | Automated |
| A6 | Start a drag, then (a) Escape, (b) right-button press, (c) capture lost; then release | View unchanged in each case; after (b), the next ordinary right-drag pans as before | R3, R4 | Automated |
| A7 | Current X span 2e-18 axis units, drag 10 % of the width | View unchanged | 3.2 Limits | Automated |
| A8 | Without Shift: left press on the spectrum selects a frequency; Ctrl+click on a Phase-evolution marker raises `PointClicked` with Control; Ctrl+wheel and right-drag still change the view | As today | R4 | Automated |
| A9 | After an area zoom: double-click | Home view restored, `IsViewAdjusted` false | R4 | Automated |
| A10 | Time-domain window: area zoom, then a block change that refreshes the plot | The zoomed view is kept (existing `IsViewAdjusted` behavior) | R1 | Automated |
| A11 | Hint texts | Equal the exact strings in 3.3; each line's `TextRenderer` width fits its label at the form's minimum size | R5 | Automated |
| A12 | Real mouse, each plot (spectrum, Phase evolution, Complex plane, Long-term, Time domain): Shift+drag | Cross cursor and dashed translucent rectangle while dragging (on the Complex plane a square anchored at the start point that follows the pointer), the area is shown on release; Esc during a drag cancels; ordinary clicks, Ctrl+click, right-drag pan and double-click work as before | R1–R4 | Manual: open `samples/sample_data.bin`, open Long-term and Time domain, try each gesture |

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

- None (Shift+left-drag was approved by the human).
