# Optional fixed axis range for the complex plane

- Status: Approved
- Task ID: 20261203-iq-fixed-range
- Branch: agents/iq-fixed-range

---

## 1. Objective

The complex plane (I/Q plot) always scales its axes to the current data, so comparing I/Q distributions
across frequencies (or block sizes, files) by eye is unreliable. Let the user fix the half-range `R` so both
axes show exactly `[−R, +R]`. By default nothing changes: the plot keeps scaling automatically, and the
fixed range applies only while the user has explicitly turned it on.

## 2. Requirements

- R1: By default (fixed range off) the complex plane's home bounds are computed exactly as today.
- R2: While fixed range is on with half-range `R` volts, the complex plane's home bounds are
  `(−R, R, −R, R)` for every selection, regardless of the data, mean vector, or covariance ellipse.
  This holds across frequency changes, block size / unwrap changes, trajectory toggles, population
  (clipped exclusion) changes, reanalysis (window / preprocess), and loading another file.
- R3: Ctrl+wheel zoom and right-drag pan keep working; **Reset axes** and double-click restore `±R`
  while fixed, or the automatic bounds while not fixed.
- R4: While not fixed, the range input shows the current automatic half-range (3.4), so the user
  can see it and start from it.
- R5: Editing the range value or unit turns fixed range on with the edited value. Unchecking
  **Fixed range** returns to automatic scaling for the current data immediately.
- R6: While fixed, if any analyzed point lies outside `±R` on either axis, the plot title states how many.
- R7: README is updated as described in "Documentation" at the end of this spec.

## 3. Design

> Everything in this section is **Fixed**. Neither Codex nor Claude changes it without human approval.
> Rule of thumb: **every externally observable decision** is made here.

### 3.1 Public API

```csharp
namespace Mira.Controls;

internal sealed class PlotView : Control
{
    // New. Half-range in axis units (volts for the complex plane) used for the home bounds
    // (−value, value, −value, value) of an EqualScale plot. Null = automatic (current behavior).
    // Ignored when EqualScale is false. Setting does not recompute or reset the view by itself;
    // the next SetData call applies it (same convention as Vector / CovarianceEllipse).
    // Setting a value that is not finite or not > 0 throws ArgumentOutOfRangeException.
    internal double? FixedExtent { get; set; }

    // New. Half-range of the automatic home bounds computed by the last SetData call for an
    // EqualScale plot (the current `extent` value), whether or not FixedExtent is set.
    // Before any SetData call: null. Always null when EqualScale is false.
    internal double? AutomaticExtent { get; }
}
```

No other signature changes. `SetData`'s existing `fixedY` parameter keeps its meaning (ignored for
equal-scale plots).

### 3.2 Behavioral contract

- Exceptions: only `ArgumentOutOfRangeException` from the `FixedExtent` setter (NaN, ±∞, 0, negative).
- Null / empty: `FixedExtent = null` restores automatic home bounds at the next `SetData`. With
  `FixedExtent` set and no drawable points, home bounds are still `±FixedExtent`.
- Thread safety: UI thread only, like every other `PlotView` member.
- Ownership / lifetime: no new disposable resources other than the new WinForms controls, which are
  owned by the form's control tree as today.
- Persistence: the fixed-range state lives only for the lifetime of the `MainForm`. It is not written to
  or read from `Mira.settings.json`.

### 3.3 Structure

- `Mira/Controls/PlotView.cs`: `FixedExtent`, `AutomaticExtent`; in `SetData`'s `EqualScale` branch the
  automatic `extent` is still computed (stored as `AutomaticExtent`), then replaced by `FixedExtent` when set.
- `Mira/MainForm.cs`: new controls in the complex plane header (3.4), the state handling, and the
  title count (3.5). `RenderSelection` sets `this._iq.FixedExtent` before `this._iq.SetData(...)`.
- `README.md`: documentation (end of spec).

### 3.4 UI

The complex plane's `HeaderControl` becomes a non-wrapping, auto-sized `FlowLayoutPanel` (right-aligned at
the top right of the plot as today) containing, left to right:

1. `CheckBox` **Fixed range** — field `_iqFixedRange`, `AccessibleName = "Fixed I/Q range"`, unchecked at start.
2. `Label` "±".
3. `LogarithmicNumericUpDown` — field `_iqRange`, `AccessibleName = "I/Q half-range"`,
   `Minimum = 0.01m`, `Maximum = 999.99m`, `DecimalPlaces = 2`, initial `Value = 1m`.
4. `ComboBox` (DropDownList) — field `_iqRangeUnit`, `AccessibleName = "I/Q half-range unit"`,
   items exactly `"V"`, `"mV"`, `"µV"`, `"nV"` (factors 1, 1e−3, 1e−6, 1e−9; `µ` is U+00B5 as in `SiUnits`),
   initial `"V"`.
5. The existing `_covarianceEllipse` checkbox (unchanged behavior).

`R` (volts) = `(double)_iqRange.Value × unit factor`.

Tooltip on `_iqFixedRange` and `_iqRange`: "Fix both complex-plane axes to ±R so different frequencies can be
compared on the same scale. While unchecked, the box shows the automatic range. Editing the value fixes the range."

State rules:

- **Auto display (R4)**: after every complex-plane `SetData` while `_iqFixedRange` is unchecked, set the
  input to the plot's `AutomaticExtent` `A`: choose the largest unit among V/mV/µV/nV whose factor is ≤ `A`
  (nV if none), then `Value` = `A / factor` **rounded up** to 2 decimal places and clamped to
  [`Minimum`, `Maximum`]. These programmatic updates must not trigger R5. If `AutomaticExtent` is null,
  the input is left unchanged.
- **Edit → fixed (R5)**: a user change of `_iqRange.Value` (typing + commit, spin buttons, wheel) or of
  `_iqRangeUnit.SelectedIndex` checks `_iqFixedRange` (if not already) and re-renders the complex plane with
  the new `R`. Changing the unit keeps the numeric value (e.g. 2 mV → 2 µV).
- **Check**: checking `_iqFixedRange` fixes `R` at the value currently shown and re-renders.
- **Uncheck**: sets `FixedExtent = null`, re-renders (automatic bounds for the current data), and resumes
  the auto display.
- Re-rendering means the same path as `RenderSelection` for the complex plane (`SetData` with view reset).
  With no published selection, only the state changes; it applies at the next render.
- The controls stay enabled while busy, like `_covarianceEllipse`.

### 3.5 Out-of-range indicator (R6)

While fixed, count analyzed points of the current selection (`selection.Points`, the complete data, not the
display-decimated `IqPoints`) with `|Re| > R` or `|Im| > R`. If the count `n > 0`, the complex plane title is
`$"Complex plane — {n:N0} points outside range"`; otherwise (or when not fixed) it is `"Complex plane"`.
The mean vector and covariance ellipse are not counted.

## 4. Constraints

- Compatibility: no behavior change while **Fixed range** is unchecked (R1). Existing tests must pass unchanged.
- Dependencies: no new packages.
- Do not modify: `Mira.Core`, `PlotSettings` / JSON format, `SelectionPlotData`, CSV export, the spectrum
  and phase plots, `LogarithmicNumericUpDown`.
- Conventions: follow `.editorconfig` and existing style (`this.` qualification, XML doc comments on new
  members, English).
- Design rules (from docs/DEVELOPMENT.md):
  - Units: `FixedExtent`, `AutomaticExtent` and all stored values are in base units (volts). The unit combo box
    only scales user entry/display; never store prefixed values.
  - Acquisition identity / display reduction: the out-of-range count uses the complete selection points,
    not the decimated display points.
  - Layering: `PlotView` (Controls) does not know about MainForm's controls or wording; the title text and
    state policy live in `MainForm`.
  - Published display caches are immutable: do not modify `SelectionPlotData` or its lists.

## 5. Non-goals

- Independent I and Q ranges, non-centered ranges, or fixed ranges for the spectrum / phase plots.
- Saving the fixed range to `Mira.settings.json` or across sessions.
- Changing zoom/pan behavior, tick generation, the automatic extent formula (×1.15 margin), or layout of other rows.
- Refactoring `PlotView`, `MainForm`, or existing tests beyond what this feature needs.

## 6. Implementation freedom

> Anything not externally observable belongs here by default. Record each decision as one line in decisions.md.

- Splitting and naming of private methods, and how programmatic updates are suppressed (e.g. reuse of `_suppressEvents` or a dedicated flag).
- Exact margins/spacing of the header controls, provided they do not overlap the title at the minimum window size.
- Where in `Mira.UiTests` the new tests live, following the existing `MainFormTests` + helper-class pattern.

## 7. Acceptance criteria

> Define test cases **before implementation**. Codex implements these as tests.
> "View bounds" = PlotView's private `_xMin/_xMax/_yMin/_yMax` after reset (tests may read them by reflection,
> as existing tests do). Compare doubles with a relative tolerance of 1e-12.

| ID | Condition / input | Expected result | Requirement | Verification |
|----|-------------------|-----------------|-------------|--------------|
| A1 | Sample loaded, fixed unchecked; select two frequencies whose selections have different max \|I\|,\|Q\| | View bounds differ between them and each equals `±AutomaticExtent`, where `AutomaticExtent` = 1.15 × max(\|coordinates\| of points, mean vector, ellipse) (≥ 1e-9 × 1.15) | R1 | Automated |
| A2 | Set value 2.00 and unit mV (fixed checked) | View bounds = (−0.002, 0.002, −0.002, 0.002) | R2, R5 | Automated |
| A3 | From A2: change frequency; change block size; toggle trajectory; toggle clipped exclusion; change window function | After each, once the selection is published, view bounds are still ±0.002 | R2 | Automated |
| A4 | From A2: zoom via `PlotView` wheel with Ctrl (or pan), then `ResetView()` / double-click | Bounds change while zoomed; reset restores ±0.002 | R3 | Automated |
| A5 | From A2: uncheck **Fixed range** | View bounds = ±`AutomaticExtent` of current data; title is "Complex plane" | R5, R1 | Automated |
| A6 | Fixed unchecked, after a selection is rendered | Input shows `A` per 3.4: unit is the largest of V/mV/µV/nV with factor ≤ A; displayed R (value × factor) ≥ A and < A + 0.01 × factor | R4 | Automated |
| A7 | Fixed unchecked; frequency change updates the auto display | `_iqFixedRange` stays unchecked (programmatic update does not trigger R5) | R4, R5 | Automated |
| A8 | Fixed unchecked; user sets `_iqRange.Value` (or changes the unit) | `_iqFixedRange` becomes checked and bounds = ± the new R | R5 | Automated |
| A9 | Fixed checked with a unit change 2 mV → 2 µV | Numeric value still 2.00; bounds ±2e-6 | R5 | Automated |
| A10 | Fixed with R smaller than some analyzed points (e.g. half of max \|coord\|) | Title = `Complex plane — {n:N0} points outside range` with n = count over `selection.Points` computed independently in the test; with R ≥ all points title = "Complex plane" | R6 | Automated |
| A11 | Fixed at ±0.002, load the sample file again | After load, bounds ±0.002, `_iqFixedRange` still checked | R2 | Automated |
| A12 | `PlotView.FixedExtent` set to 0, −1, NaN, +∞ | `ArgumentOutOfRangeException`; previous value retained | 3.2 | Automated |
| A13 | `PlotView` with `EqualScale = false`, `FixedExtent = 1`, `SetData` | Bounds equal those with `FixedExtent = null`; `AutomaticExtent` null | 3.1 | Automated |
| A14 | Standalone `PlotView` (`EqualScale = true`), `FixedExtent = 3`, `SetData` with no points | Bounds ±3 | 3.2 | Automated |
| A15 | Run the app at minimum window size (1080×820) and at default size with the sample | Header controls (Fixed range, ±, value, unit, Covariance ellipse) do not overlap the "Complex plane" title or each other; with fixed range on, switching frequencies with the spectrum wheel keeps the I/Q axes fixed | 3.4 | Manual: `dotnet run --project Mira -c Release -- .\samples\sample_data.bin`, resize to minimum, check header; tick Fixed range and scroll frequencies |

## 8. Validation

```sh
dotnet build Mira.slnx -c Release -warnaserror
dotnet test Mira.slnx -c Release
```

## 9. Open questions

- None.

## Documentation

README: in the navigation step (step 7, near "**Reset axes** to restore the view") and/or the **Complex plane**
bullet, add 2–3 sentences: **Fixed range** fixes both I/Q axes to ±R for comparing frequencies on the same
scale; while unchecked the box shows the automatic range; editing the value or unit turns it on; Reset axes
returns to ±R; the title reports points outside the range. Match the existing README tone.
