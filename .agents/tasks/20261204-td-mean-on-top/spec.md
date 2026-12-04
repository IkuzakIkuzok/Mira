# Draw the time-domain mean on top of block waveforms

- Status: Approved
- Task ID: 20261204-td-mean-on-top
- Branch: agents/td-mean-on-top

---

## 1. Objective

In the time-domain window the mean waveform is drawn first, so block waveforms (usually of larger amplitude) cover it
and it is hard to see. Draw the mean after the block waveforms so it stays visible on top.

## 2. Requirements

- R1: When **Mean** is checked, the mean waveform is drawn after (on top of) every block waveform.
- R2: Nothing else about the time-domain plot changes (data, colors, autoscale, summary text, block behavior).

## 3. Design

> Everything in this section is **Fixed**. Neither Codex nor Claude changes it without human approval.

### 3.1 Series order

`TimeDomainAnalysisForm.Publish` builds the series in this order:

1. Block waveforms in ascending block number (`InLegend = false`), as today.
2. The legend-only "Selected blocks (color: acquisition order)" entry when blocks are selected, as today.
3. "Mean of used acquisitions" when **Mean** is checked (moved from first to last).

`PlotView` draws series and legend entries in list order, so the legend becomes
"Selected blocks (color: acquisition order)", then "Mean of used acquisitions" when both are present
(accepted: the legend follows draw order; revisit after real use if it feels wrong). With no blocks selected, the plot and legend are unchanged.

### 3.2 Structure

- `Mira/TimeDomainAnalysisForm.cs` (`Publish` only) and its tests. No `PlotView` change.

## 4. Constraints

- No changes outside `Publish` and the time-domain tests; existing tests pass, adjusting only assertions that depend on
  the mean being the first series.
- Follow `.editorconfig`; run `dotnet format Mira.slnx` before Validation.

## 5. Non-goals

- Changing colors, line widths, or transparency of any series.
- Changing draw order in other plots, or making the order configurable.

## 6. Implementation freedom

- Test organization.

## 7. Acceptance criteria

| ID | Condition / input | Expected result | Requirement | Verification |
|----|-------------------|-----------------|-------------|--------------|
| A1 | Blocks `1, 3` selected, **Mean** checked | The last series is "Mean of used acquisitions"; every block series comes before it | R1 | Automated |
| A2 | Same, then uncheck and re-check **Mean** | Mean absent, then last again with the same points instance | R1, R2 | Automated |
| A3 | No blocks selected | Series list is exactly the mean | R2 | Automated (existing) |
| A4 | Run the app, Block size 1, select a few blocks | Mean line is visible over the block waveforms | R1 | Manual: `dotnet run --project Mira -c Release -- .\samples\sample_data.bin` |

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
