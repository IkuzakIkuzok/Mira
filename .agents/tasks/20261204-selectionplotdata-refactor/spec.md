# Split the two sampling paths in SelectionPlotData.PhasePoints

- Status: Approved
- Task ID: 20261204-selectionplotdata-refactor
- Branch: agents/selectionplotdata-refactor

---

## 1. Objective

`SelectionPlotData.PhasePoints` (cognitive complexity 24) does three things: cache lookup and storage, uniform sampling
when every block is eligible, and a streaming sampler that skips blocks without elapsed time while choosing evenly
spaced eligible blocks. The streaming sampler is the subtle part and is buried in an `else if`. Give each sampling path
its own method so `PhasePoints` reads as: cached? → sample → cache.

## 2. Requirements

- R1: Returned points, caching (same array on repeated calls), and cancellation behavior are unchanged.
- R2: The two sampling paths are separate, named, and documented.

## 3. Design

> Everything in this section is **Fixed**. Neither Codex nor Claude changes it without human approval.

- No change to non-private members.
- Two private static methods (names free under 6), each filling the preallocated output array:
  - all blocks eligible: `PhasePlotPoint(source, DisplayIndex(i, count), elapsed)` for each output index;
  - some blocks lack elapsed time: today's single pass over the source, with the cancellation check every 4,096 blocks,
    skipping blocks without elapsed time and taking the eligible block whose eligible index equals the next display
    index; stop once the output is full.
- `PhasePoints` keeps the initial cancellation check, the cache lookup, the output size
  (`Math.Min(MaximumPoints, eligibleCount)`), the `points.Length > 0` guard for the second path, and cache storage.

## 4. Constraints

- Only `Mira/SelectionPlotData.cs` changes in the product. Existing tests pass without modification.
- Follow `.editorconfig`; run `dotnet format Mira.slnx` before Validation.

## 5. Non-goals

- The constructor, ellipse geometry, other members, other files.

## 6. Implementation freedom

- Helper names and signatures.

## 7. Acceptance criteria

| ID | Condition / input | Expected result | Requirement | Verification |
|----|-------------------|-----------------|-------------|--------------|
| A1 | Existing `SelectionPlotDataTests` (counts 0, 1, 2, 3,999, 4,000, 4,001, 10,001 × all / some / no elapsed times; exact expected points computed independently; caching; cancellation) and the other UI tests | Pass unchanged | R1 | Automated |

The existing test already recomputes every expected point independently for both paths, so no separate before/after
harness is needed. For reference only, the completion report lists S3776 values before and after.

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
