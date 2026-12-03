# Auto-rescale the time-domain plot until the user adjusts the view

- Status: Approved
- Task ID: 20261203-td-autoscale
- Branch: agents/td-autoscale (based on agents/time-domain-blocks)

---

## 1. Objective

In the time-domain window, adding or removing block waveforms (or toggling **Mean**) currently keeps the previous
viewport. Block waveforms, especially single shots, usually have a much larger amplitude than the mean, so they are
clipped at the plot edges until the user resets the axes. Rescale automatically while the user has not zoomed or panned;
once they have, keep their view as today.

This replaces the viewport rule "selection changes … keep the current zoom/pan (`resetView: false`)" in 3.4 of
`.agents/tasks/20261203-time-domain-blocks/spec.md`.

## 2. Requirements

- R1: `PlotView` tracks whether the user has adjusted the view (zoom or pan) since the last reset.
- R2: In the time-domain window, a change of the block selection or of **Mean** adopts the new automatic bounds when the
  view has not been adjusted, and keeps the current view when it has.
- R3: After **Reset axes** or a double-click the plot is unadjusted again, so later selection changes rescale automatically.
- R4: All other existing view behavior is unchanged (data, exclusion, Preprocess and Block size changes still reset the view).

## 3. Design

> Everything in this section is **Fixed**. Neither Codex nor Claude changes it without human approval.

### 3.1 Public API

```csharp
namespace Mira.Controls;

internal sealed class PlotView
{
    // New. True after a user zoom (Ctrl+wheel) or pan (right-drag) changed the view bounds; false after ResetView()
    // (including double-click, Reset axes, and SetData with resetView: true or a logarithmic-mode change).
    // SetData(resetView: false) does not change it. Initially false.
    internal bool IsViewAdjusted { get; }
}
```

### 3.2 Behavioral contract

- `IsViewAdjusted` becomes true only when a zoom or pan actually changes `_xMin/_xMax/_yMin/_yMax`; a wheel event that
  is ignored (no Ctrl, or a rejected zoom) or a right press without movement leaves it unchanged.
- No other `PlotView` behavior changes. UI thread only, like every `PlotView` member.

### 3.3 Structure

- `Mira/Controls/PlotView.cs`: the flag and its updates.
- `Mira/TimeDomainAnalysisForm.cs`: when publishing after a block selection change or a **Mean** toggle, pass
  `resetView: !this._plot.IsViewAdjusted` to `SetData`. Publications that reset today still reset.
- `README.md`: one sentence in the time-domain section (end of spec).

## 4. Constraints

- Compatibility: no behavior change outside 3.3. Existing tests pass; adjust only tests that assert the old
  "keep zoom on selection change" rule (A15 of the blocks task) to the new rule.
- Dependencies: none.
- Do not modify: Core, `MainForm`, other forms, other `PlotView` behavior.
- Conventions: existing style, XML doc comment on the new member, English.

## 5. Non-goals

- Applying the same rule to other plots (spectrum, phase, I/Q, long-term).
- Expand-only or animated rescaling, or a separate "auto-scale" toggle.

## 6. Implementation freedom

- How the flag is maintained (e.g. set in the zoom/pan paths, cleared in `ResetView`).
- Test organization following existing patterns.

## 7. Acceptance criteria

| ID | Condition / input | Expected result | Requirement | Verification |
|----|-------------------|-----------------|-------------|--------------|
| A1 | New `PlotView`, `SetData` | `IsViewAdjusted` false | R1 | Automated |
| A2 | Ctrl+wheel zoom on the plot area (`MouseWheelInput.Send` with Control) | true | R1 | Automated |
| A3 | Then `ResetView()`; then right-drag pan with movement; then double-click | false; true; false | R1, R3 | Automated |
| A4 | Wheel without Ctrl on a non-SelectX plot; right press and release without movement | stays false | 3.2 | Automated |
| A5 | Zoom, then `SetData(..., resetView: false)` / `SetData(..., resetView: true)` | stays true / becomes false | 3.1 | Automated |
| A6 | Time-domain window on the sample, Block size 1, unadjusted view; add a block whose waveform exceeds the current bounds | view bounds equal the new home bounds (equal to bounds after a subsequent `ResetView()`), and contain that block's min/max voltage | R2 | Automated |
| A7 | From A6, remove the block | bounds equal the new (mean-only) home bounds | R2 | Automated |
| A8 | Zoom, then add/remove a block and toggle **Mean** | bounds unchanged each time | R2 | Automated |
| A9 | From A8, **Reset axes**, then add a block | bounds equal the new home bounds | R3 | Automated |
| A10 | Unadjusted view, uncheck then check **Mean** with blocks selected | bounds follow the home bounds each time | R2 | Automated |
| A11 | Run the app; Block size 1; Ctrl+click a few points without zooming, then zoom and Ctrl+click more, then Reset axes | first clicks rescale to show the full waveforms; while zoomed the view stays; after reset, rescaling resumes | R1–R3 | Manual: `dotnet run --project Mira -c Release -- .\samples\sample_data.bin` |

## 8. Validation

```sh
dotnet build Mira.slnx -c Release -warnaserror
dotnet test Mira.slnx -c Release
```

## 9. Open questions

- None.

## Documentation

README time-domain section: replace any statement that selection changes keep the zoom with: "Adding or removing blocks,
or toggling **Mean**, rescales the plot automatically unless you have zoomed or panned; **Reset axes** or a double-click
restores automatic scaling."
