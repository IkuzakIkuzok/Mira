# One-click clearing of time-domain block overlays

- Status: Approved
- Task ID: 20261203-td-clear-blocks
- Branch: agents/td-clear-blocks (based on agents/td-autoscale)

---

## 1. Objective

In the time-domain window, **Reset axes** sits directly to the right of the Blocks box, so it reads as "reset the block
list". Add a **Clear** button next to the box that removes all block overlays in one click, and visually separate
**Reset axes** from the block controls.

## 2. Requirements

- R1: A **Clear** button immediately to the right of the Blocks box removes every selected block and empties the box.
- R2: **Reset axes** is placed after **Clear** with a clearly larger gap, so it is not read as part of the block controls.
- R3: Clearing follows the existing publication and viewport rules (auto-rescale unless the view is adjusted).

## 3. Design

> Everything in this section is **Fixed**. Neither Codex nor Claude changes it without human approval.

### 3.1 UI

- Controls row order: `Preprocess` caption, `_preprocess`, `_showMean`, `Blocks` caption, `_blocks`, **Clear**,
  **Reset axes**, then the error label on the next line as today.
- **Clear**: `Button` field `_clearBlocks`, `Text = "Clear"`, `AutoSize = true`, `AccessibleName = "Clear blocks"`,
  tooltip `"Remove all block overlays"`. Left margin like the other controls (directly after the box).
- **Reset axes**: left margin at least 24 px (larger than the spacing between the box and **Clear**). Behavior unchanged.

### 3.2 Behavior

- Clicking **Clear**: sets the selection to empty, `_blocks.Text = ""`, `_blocksError.Text = ""`. If the selection was
  non-empty, the plot is republished exactly as when a typed empty list is committed (blocks removed, legend-only series
  removed, summary `Shown: none`; auto-rescale per the td-autoscale rule). If the selection was already empty, no
  recomputation starts (only the text and error are cleared).
- Uncommitted or invalid text in the box is discarded by **Clear**; it is not parsed.
- **Clear** is always enabled; it does nothing harmful before a measurement is bound (clears text/error only, no error message).
- The mean waveform and its **Mean** checkbox are unaffected.

### 3.3 Structure

- `Mira/TimeDomainAnalysisForm.cs` only (plus tests and README).

## 4. Constraints

- No changes outside the time-domain window, its tests, and README. Existing tests pass unchanged.
- Minimum window size (760×460) unchanged; nothing overlaps and the notes stay fully visible.
- Existing style; English.

## 5. Non-goals

- Keyboard shortcuts (e.g. Escape in the box), undo, or clearing from the main window.
- Renaming **Reset axes** or changing its behavior.

## 6. Implementation freedom

- How the clear path reuses existing selection code; tooltip component placement.
- Test organization.

## 7. Acceptance criteria

| ID | Condition / input | Expected result | Requirement | Verification |
|----|-------------------|-----------------|-------------|--------------|
| A1 | Blocks `1, 3` selected; click **Clear** | no block series and no legend-only series; `_blocks.Text` empty; summary contains `Shown: none`; mean series still present | R1 | Automated |
| A2 | Invalid text `"3-x"` committed (error shown), previous selection `2`; click **Clear** | error empty, text empty, selection empty | R1, 3.2 | Automated |
| A3 | Nothing selected and box empty; click **Clear** | no new preparation starts (plot series instance unchanged) | 3.2 | Automated |
| A4 | Unadjusted view with a large-amplitude block selected; **Clear** | bounds equal the mean-only home bounds; with an adjusted (zoomed) view the bounds stay unchanged | R3 | Automated |
| A5 | Before any bind, click **Clear** | no exception; text and error empty | 3.2 | Automated |
| A6 | Layout at default and minimum size | **Clear** is right of `_blocks` and left of **Reset axes**; gap between **Clear** and **Reset axes** ≥ 24 px and larger than between `_blocks` and **Clear**; no overlaps | R2 | Automated |
| A7 | Run the app, select blocks by Ctrl+click and typing, click **Clear** | overlays disappear in one click; Reset axes reads as separate | R1, R2 | Manual: `dotnet run --project Mira -c Release -- .\samples\sample_data.bin` |

## 8. Validation

```sh
dotnet build Mira.slnx -c Release -warnaserror
dotnet test Mira.slnx -c Release
```

## 9. Open questions

- None.

## Documentation

README time-domain section: mention **Clear** ("**Clear** removes all block overlays").
