# Block waveforms in the time-domain window

- Status: Approved
- Task ID: 20261203-time-domain-blocks
- Branch: agents/time-domain-blocks (based on agents/time-domain)

---

## 1. Objective

The time-domain window shows only the mean of all used acquisitions. Let the user overlay the waveforms of
selected **blocks**, using the main window's Block size, so the waveform behind any point of the Phase evolution /
Complex plane plots can be inspected. With Block size 1 a block is a single shot. Blocks are chosen by typing
block numbers or by Ctrl+clicking points in the main window; the number shown at once is limited so the plot stays
readable.

## 2. Requirements

- R1: Block `b` (1-based) covers acquisitions `(b−1)·B + 1 … min(b·B, N)` (1-based, as in the main window's point
  readout), where `B` is the main window's current Block size and `N` the acquisition count. Total blocks = `ceil(N / B)`.
- R2: A block's waveform is `MeanWaveform` restricted to that block's acquisitions: the equal-weight average of the
  block's **used** acquisitions (main window's clipped exclusion), each preprocessed with the time-domain window's
  Preprocess selection. It is drawn on the same time axis as the mean waveform.
- R3: The user selects blocks by typing a list (`1, 5, 10-12`) or by Ctrl+left-clicking a point in the main window's
  Phase evolution or Complex plane plot, which toggles that point's block. A plain click keeps its current meaning
  (inspection only) and never changes the block selection. At most 20 blocks are selected.
- R4: Selected blocks are colored by acquisition order with the same palette and order value as the main window's
  phase/I-Q points, so a block has the same color in every plot.
- R5: The mean waveform stays available and can be hidden.
- R6: Changing the main window's Block size or loading another file clears the selection. Exclusion and Preprocess
  changes keep it and recompute the waveforms.
- R7: While Block size > 1, the main window's point readout names the block (3.6).
- R8: README documents the feature.

## 3. Design

> Everything in this section is **Fixed**. Neither Codex nor Claude changes it without human approval.

### 3.1 Public API

```csharp
namespace Mira.Core.Analysis;

public sealed class MeanWaveform
{
    // New. Zero-based first acquisition and number of acquisitions in the averaged range
    // (0 and Data.Count for the existing whole-file Create).
    public int FirstAcquisition { get; }
    public int AcquisitionCount { get; }
    // UsedCount now means: included acquisitions within the range. Voltages is empty when UsedCount == 0.

    // Existing; unchanged behavior (whole file).
    public static MeanWaveform Create(WaveformSet data, Preprocessing preprocessing,
        bool excludePossiblyClipped, CancellationToken cancellationToken = default);

    // New. Same contract restricted to acquisitions [firstAcquisition, firstAcquisition + acquisitionCount).
    // ArgumentOutOfRangeException: firstAcquisition < 0, acquisitionCount < 1, or the range exceeds Data.Count.
    // Only included acquisitions inside the range are read and validated.
    public static MeanWaveform Create(WaveformSet data, Preprocessing preprocessing, bool excludePossiblyClipped,
        int firstAcquisition, int acquisitionCount, CancellationToken cancellationToken = default);
}
```

```csharp
namespace Mira.Controls;

internal sealed record PlotSeries(...)
{
    // New. False omits the series from the legend; drawing is unchanged. Default true.
    internal bool InLegend { get; init; } = true;
}

internal sealed class PlotView
{
    // New. Raised on a left button press inside the plot area when it selects a point of a marker series
    // (the same nearest-point rule as hover inspection), with that point's Tag and Control.ModifierKeys at the
    // press. Raised after the existing inspection, which is unchanged. Not raised for SelectX plots, empty space,
    // or external highlights. PlotView attaches no meaning to the modifiers.
    public event Action<object, Keys>? PointClicked;
}
```

```csharp
namespace Mira;

internal sealed class TimeDomainAnalysisForm
{
    // Replaces BindAsync(data, exclude). Mean-waveform recomputation is still keyed on (data identity, exclusion,
    // the window's Preprocess). blockSize >= 1 (ArgumentOutOfRangeException otherwise); when data identity or
    // blockSize differs from the current binding, the block selection is cleared.
    internal Task BindAsync(WaveformSet data, bool excludePossiblyClipped, int blockSize);

    // Toggles 1-based block `block` (from a main-window click). Ignored when nothing is bound or block is outside
    // 1..TotalBlocks. Adding beyond the limit is refused and reported in the error label (3.4); nothing changes.
    internal void ToggleBlock(int block);

    internal const int MaxSelectedBlocks = 20;
}
```

### 3.2 Behavioral contract

- `MeanWaveform` range overload: exceptions as in 3.1 plus everything in the existing contract (null data,
  undefined preprocessing, non-finite included sample in range, cancellation). Numerics identical to the existing
  `Create` restricted to the range (tolerance 1e-12 relative / 1e-15 absolute).
- Block waveforms are computed on the same worker operation as, or a separate operation following the same
  publication rules as, the mean waveform: newer requests cancel older ones; only the latest result is shown;
  failed/canceled work never publishes partial plots.
- Thread safety / ownership: unchanged (immutable results; form on the UI thread).
- The selection is not persisted.

### 3.3 Structure

- `Mira.Core/Analysis/MeanWaveform.cs`: range overload, new properties; the whole-file `Create` delegates to it.
- `Mira/Controls/PlotView.cs`: `PlotSeries.InLegend`, `PointClicked`.
- `Mira/TimeDomainAnalysisForm.cs`: block list UI, parsing, selection state, drawing.
- `Mira/MainForm.cs`:
  - Calls `BindAsync(result.Data, exclude, (int)this._block.Value)` where it calls `BindAsync` today, and also on
    `_block.ValueChanged` (only if the window is open).
  - Subscribes `_phase.PointClicked` and `_iq.PointClicked`: when the modifiers include `Keys.Control` (Shift/Alt
    absent), the window is open and `IsSelectionCurrent`, a `PhasePoint` tag toggles block `SelectionPlotData.BlockIndex(...) + 1` (i.e. `point.BlockIndex + 1`). Otherwise ignored.
  - Point readout change (3.6).

### 3.4 Window UI additions

Controls row, after the existing Preprocess selector and before **Reset axes**:

1. `CheckBox` **Mean** — field `_showMean`, checked at start, `AccessibleName = "Show mean waveform"`. Unchecked hides
   the mean series (not recomputed).
2. Caption `"Blocks"`, then `TextBox` — field `_blocks`, `AccessibleName = "Blocks to overlay"`, width ~180 px.
3. `Label` — field `_blocksError`, error color `Color.FromArgb(176, 48, 32)`, empty when there is no error.

Block list syntax (committed on Enter or when the box loses focus):
- Tokens separated by commas and/or whitespace. Each token is `n` or `a-b` (`-` or `–` U+2013), positive integers, `a ≤ b`.
- Empty text = no blocks.
- Errors (selection unchanged, typed text kept, `_blocksError` set):
  - unparsable token → `$"Invalid: {token}"`
  - number above total blocks → `$"Block {n:N0} exceeds {total:N0} blocks"`
  - more than 20 distinct blocks → `"At most 20 blocks"`
  - nothing bound yet → `"Open a measurement first"`
- On success `_blocksError` is cleared and the text is normalized to ascending unique numbers with consecutive
  runs of 3 or more compressed: e.g. `"12 3-5 1 4"` → `"1, 3-5, 12"`; `"1 2"` → `"1, 2"`.
- `ToggleBlock` updates the selection and rewrites the text in the same normalized form; refusal over the limit sets
  `"At most 20 blocks"`.

Plot series order (later drawn on top): mean (if shown), then selected blocks in ascending block number.
- Mean: unchanged (`"Mean of used acquisitions"`, `CoherentAmplitude` color, in legend).
- Each block: lines only, `Color = settings.Style.OrderPalette.GetColor(order)` with
  `order = (b − 1) / max(1, total − 1)` (identical to the main window's order value for that block), `InLegend = false`.
- When at least one block is selected, one extra legend-only series named `"Selected blocks (color: acquisition order)"`
  with `OrderColors = true` and no points, so the legend shows the order gradient.
- A selected block with no used acquisitions is not drawn.
- Viewport: selection changes recompute home bounds but keep the current zoom/pan (`resetView: false`); data,
  exclusion, Preprocess and Block size changes reset the view as today.

Summary gains a third line: `$"Block size {B:N0} ({total:N0} blocks)    Shown: {list}"` where `list` is the normalized
text or `"none"`; append `$"    No used acquisitions: {list}"` for selected blocks with `UsedCount == 0`.

### 3.5 Notes text

Append to the existing notes: `"Ctrl+click a Phase evolution or Complex plane point in the main window to toggle its block."`
(layout may wrap within the notes label; it must remain fully visible at minimum size).

### 3.6 Main window readout

`Describe(PhasePoint)` (point readout and phase tooltip) prefixes `$"Block {p.BlockIndex + 1:N0}: "` when the current
selection's `BlockSize > 1`, e.g. `"Block 5: Acquisitions 401–500 …"`. With Block size 1 the text is unchanged.

## 4. Constraints

- Compatibility: existing behavior unchanged except where stated (3.6 readout, time-domain controls). Existing tests
  must pass; adapt only tests that call `TimeDomainAnalysisForm.BindAsync` to the new signature.
- Dependencies: none added.
- Do not modify: `SpectrumAnalyzer`, `SpectrumResult`, `SelectionPlotData`, `LongTermAnalysisForm`, CSV export, settings JSON.
- `PlotView` changes are limited to 3.1 (`InLegend`, `PointClicked`); hover, inspection and drawing otherwise unchanged.
- Design rules (docs/DEVELOPMENT.md):
  - Acquisition identity: blocks use original file indices; excluded acquisitions leave the block boundaries unchanged.
  - Units: volts/seconds stored; prefixes only for display.
  - Background operations: worker computation, latest-only publication, A-B-A safe, no partial publication.
  - Layering: Core holds no wording; `PlotView` holds no MainForm/time-domain policy.

## 5. Non-goals

- Showing individual shots inside a block (Block size 1 already shows single shots).
- Hover-following from the main window, hover/inspection inside the time-domain plot.
- Exporting block waveforms, statistics, persisting the selection.
- Highlighting in the main window which blocks are selected.

## 6. Implementation freedom

- Parsing implementation, private helpers, how block waveforms are batched on the worker.
- Exact widths/margins, provided nothing overlaps at the minimum window size (760×460) and the notes stay visible
  (the minimum size may not change).
- Test file organization following existing patterns.

## 7. Acceptance criteria

| ID | Condition / input | Expected result | Requirement | Verification |
|----|-------------------|-----------------|-------------|--------------|
| A1 | Synthetic set, range overload with (first, count) inside the file | Voltages = average over included acquisitions in the range after preprocessing (independent computation); `FirstAcquisition`, `AcquisitionCount`, `UsedCount` correct | R2 | Automated |
| A2 | Range with all acquisitions excluded | `UsedCount` 0, `Voltages` empty | R2 | Automated |
| A3 | Non-finite sample outside the range / inside an included acquisition in range | no exception / `InvalidDataException` | 3.2 | Automated |
| A4 | first −1; count 0; first+count > N | `ArgumentOutOfRangeException` each | 3.1 | Automated |
| A5 | Whole-file `Create` | `FirstAcquisition` 0, `AcquisitionCount` N, results identical to before (existing tests) | 3.1 | Automated |
| A6 | Window bound with B = 50 on the sample (1,000 acquisitions → 20 blocks); type `"12 3-5 1 4"`, commit | text `"1, 3-5, 12"`; 5 block series + legend series; each block series' points equal `MeanWaveform.Create(data, pre, exclude, (b−1)·50, min(50, N−(b−1)·50))` | R1–R3 | Automated |
| A7 | Block series colors | equal `PlotStyle.Default.OrderPalette.GetColor((b−1)/(total−1))`, and equal to the main window phase point's color for that block (compare `PlotPoint.Order` from `SelectionPlotData`) | R4 | Automated |
| A8 | Errors: `"3-x"`, `"0"`, block above total, 21 blocks, before binding | `_blocksError` messages per 3.4; previous selection unchanged | R3 | Automated |
| A9 | Ctrl+left press on a phase point, then on an I/Q point of the same block (OnMouseDown with Control held via keyboard state, as `MouseWheelInput` does) | block added, then removed; text updated | R3 | Automated |
| A9b | Plain left press (no modifiers) and Shift+left press on a phase point with the window open | selection unchanged; the point readout still updates as today | R3 | Automated |
| A10 | 20 blocks selected, Ctrl+click another point | refused, `"At most 20 blocks"`, selection unchanged | R3 | Automated |
| A11 | Main Block size changes (window open) | selection cleared, text empty; summary shows the new block size and total | R6 | Automated |
| A12 | Toggle main exclusion with blocks selected | selection kept; block waveforms recomputed with the new exclusion; a block with no used acquisitions is listed in the summary and not drawn | R6 | Automated |
| A13 | Change the window's Preprocess with blocks selected | selection kept; block waveforms recomputed | R6 | Automated |
| A14 | Uncheck **Mean** | mean series absent; blocks remain; recheck restores it | R5 | Automated |
| A15 | Zoom, then change the block list | view bounds unchanged; Reset axes adopts the new home bounds | 3.4 | Automated |
| A16 | `PlotView.PointClicked`: left press on a marker point with Control held / without modifiers / empty area / right press / SelectX plot | raised once with the tag and `Keys.Control` / raised once with `Keys.None` / not raised / not raised / not raised | 3.1 | Automated |
| A17 | Legend with `InLegend = false` series | rendered legend identical to the same plot without that series | 3.1 | Automated |
| A18 | Main readout with Block size 100 / 1 | starts with `"Block 5: Acquisitions 401–500"` for the fifth block / unchanged format | R7 | Automated |
| A19 | Run the app with the sample; Block size 50; Ctrl+click several phase and I/Q points, plain-click one (no change); type a list; resize to minimum | colors match the main window points; nothing overlaps; notes visible; behavior per above | R1–R7 | Manual: `dotnet run --project Mira -c Release -- .\samples\sample_data.bin` |

## 8. Validation

```sh
dotnet build Mira.slnx -c Release -warnaserror
dotnet test Mira.slnx -c Release
```

## 9. Open questions

- None.

## Documentation

README "Time-domain analysis" section: add a short paragraph on block overlays — block numbering follows the main
window's Block size (Block size 1 = individual shots), list syntax with the 20-block limit, clicking phase / I-Q points to
toggle with Ctrl+click (plain click still only inspects), colors matching acquisition order, the Mean checkbox, and that changing Block size or the file clears the selection.
Mention the `Block n:` prefix in the point readout where the readout is described.
