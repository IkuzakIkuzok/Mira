# Name the per-bucket steps in LongTermPlotData.SelectDisplayIndices

- Status: Approved
- Task ID: 20261204-longtermplotdata-refactor
- Branch: agents/longtermplotdata-refactor

---

## 1. Objective

`LongTermPlotData.SelectDisplayIndices` (cognitive complexity 21) is already short; its value comes from three nested
loops in one body. The per-bucket rule "keep first, minimum, maximum and last, in acquisition order, without duplicates"
is what a reader needs, and it is spread over the nested loops. Name the two inner steps so the bucket loop states that
rule directly. This is a small change; the method was otherwise judged readable.

## 2. Requirements

- R1: Selected indices (and therefore all plot geometry) are identical to today for every input, including ties.
- R2: The bucket loop reads as: bucket bounds → extrema → add first/min/max/last in order without duplicates.

## 3. Design

> Everything in this section is **Fixed**. Neither Codex nor Claude changes it without human approval.

- No change to non-private members.
- Private static helpers (names free under 6):
  - extrema of one bucket: today's scan from `first + 1` to `end - 1` with strict `<` / `>` (earliest index wins
    ties) and the cancellation check every 4,096 indices;
  - adding the four candidates sorted and de-duplicated, as today (the `stackalloc` buffer may be passed in or created
    in the helper).
- The small-input path (`Count <= MaximumPoints`) and the bucket bounds are unchanged.

## 4. Constraints

- Only `Mira/LongTermPlotData.cs` changes in the product. Existing tests pass without modification.
- Follow `.editorconfig`; run `dotnet format Mira.slnx` before Validation.

## 5. Non-goals

- `CreateGeometry`, overlays, other files; any change to the reduction rule.

## 6. Implementation freedom

- Helper names and signatures.

## 7. Acceptance criteria

| ID | Condition / input | Expected result | Requirement | Verification |
|----|-------------------|-----------------|-------------|--------------|
| A1 | Existing `LongTermUiTests` (bounded size, extrema retained, order, shared tags, no bridging) and other tests | Pass unchanged | R1 | Automated |
| A2 | Before/after comparison: `LongTermPlotData` built from synthetic sources of 1, 3,999, 4,000, 4,001, 10,007 and 100,000 acquisitions with varying, constant (all ties), stepped, and alternating voltages, with and without exclusion | Absolute and relative points (X, Y bit patterns and acquisition indices) and overlays identical | R1 | Manual (by Claude with a temporary harness test that is never committed; result in the completion report) |

The existing test checks properties of the reduction but not the exact indices, hence A2. For reference only, the
completion report lists S3776 values before and after.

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
