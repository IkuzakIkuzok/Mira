# Untangle the most complex PlotView methods

- Status: Approved
- Task ID: 20261204-plotview-refactor
- Branch: agents/plotview-refactor

---

## 1. Objective

Four `PlotView` methods exceed the review threshold: `DrawSeries` (26), `GetDataBounds` (25), `SetData` (21), and
`Inspect` (17). Each mixes several steps behind nested loops and conditions. Split them into named steps without
changing rendering, bounds, or hover behavior.

## 2. Requirements

- R1: Rendering (every pixel), home bounds, log floor, automatic extent, and hover/click results are identical to today.
- R2: `SetData` reads as: store state → scan bounds → equal-scale or automatic home bounds → reset/invalidate.
- R3: `GetDataBounds` separates the bounds scan from the log-axis second pass.
- R4: `DrawSeries` separates "can this point join the previous one" and segment/isolated-point drawing from the loop.
- R5: `Inspect` uses a named nearest-point search instead of a capturing local function.

## 3. Design

> Everything in this section is **Fixed**. Neither Codex nor Claude changes it without human approval.

- No change to any non-private member of `PlotView`, `PlotSeries`, `PlotPoint`, or other types.
- Private helpers only (names and signatures free under 6):
  - `SetData`: one helper computing equal-scale home bounds (returns the automatic extent; `SetData` still assigns
    `_automaticExtent` and applies `FixedExtent`), one computing automatic home bounds (padding, log-X clamps,
    non-negative X, `fixedY`, `NonnegativeY`). Assignment order of fields is unchanged.
  - `GetDataBounds`: a scan helper for finite transformed bounds, and a helper for the log-Y minimum at or above the
    floor. Field updates (`_logFloor`, `_hasDrawablePoints`) stay in `GetDataBounds`.
  - `DrawSeries`: a predicate for joining a point to the previous one (lines, previous exists, not weak,
    `CanConnect`), keeping the evaluation order and short-circuiting so `CanConnect` is called exactly as often as
    today. Pens and brushes are created and disposed as today.
  - `Inspect`: a private method that scans one series' points and updates the nearest point, its series, and the
    squared distance; scan order and the strict `<` comparison are unchanged.
- Floating-point expressions are moved verbatim.

## 4. Constraints

- Only `Mira/Controls/PlotView.cs` changes in the product. Existing tests pass without modification.
- Follow `.editorconfig`; run `dotnet format Mira.slnx` before Validation.

## 5. Non-goals

- Other `PlotView` methods (drawing of axes, legend, markers, mouse handlers other than `Inspect`), other files, and any
  performance or visual change.

## 6. Implementation freedom

- Names and signatures of private helpers.

## 7. Acceptance criteria

| ID | Condition / input | Expected result | Requirement | Verification |
|----|-------------------|-----------------|-------------|--------------|
| A1 | Existing tests (rendering, hover, wheel, equal scale, fixed I/Q range, spectrum, time domain) | Pass unchanged | R1 | Automated |
| A2 | Before/after render comparison over a fixed scenario set: linear, log-Y, log-X, fixed Y, non-negative Y, decimated spectrum (> 3 points per pixel), NaN gaps and isolated points, marker trajectories with order colors, weak points and `CanConnect`, equal scale with vector, ellipse and fixed extent, empty data, zoomed/panned views, and hover at several locations (highlight, neighborhood, muted series) | Bitmaps (`DrawToBitmap`) byte-identical; home bounds, log floor, automatic extent, and hovered tags identical | R1 | Manual (by Claude with a temporary harness test that is never committed; result in the completion report) |

For reference only, the completion report lists S3776 values before and after.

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
