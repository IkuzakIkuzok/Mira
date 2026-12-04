# Untangle IqStatisticsView.SetData text formatting

- Status: Approved
- Task ID: 20261204-iqstatistics-refactor
- Branch: agents/iqstatistics-refactor

---

## 1. Objective

`IqStatisticsView.SetData` (cognitive complexity 25) formats four values with nested conditional expressions and builds
the note by appending fragments with repeated `(detail.Length > 0 ? "; " : "")` checks. Each rule is hard to see. Give
each value and the note its own small, named formatter.

## 2. Requirements

- R1: Every displayed value, the note, and `AccessibleDescription` are identical to today for every `IqCovariance`.
- R2: Each formatting rule (SD ratio, principal axis, correlation, note) is a separately readable step.

## 3. Design

> Everything in this section is **Fixed**. Neither Codex nor Claude changes it without human approval.

- No change to non-private members, drawing, or texts.
- Private static helpers (names free under 6):
  - SD ratio: `—` when null, `∞` when +∞, otherwise `Number(ratio, ratio < 1000 ? "0.00" : "G3") + "×"`.
  - Principal axis: `—` when null; values that round (1 decimal) to 90 are shown as −90; then `"0.0"` + `°`.
  - Correlation: `—` when null, otherwise `"0.00"`.
  - Note: the condition fragments ("Need 2 blocks" / "Covariance unavailable" / "No spread", then "Few blocks", then
    "N non-finite omitted") in today's order, joined with `"; "`, followed by a line break and
    "1σ axes; not a confidence region" when any fragment exists.
- `Number` is unchanged.

## 4. Constraints

- Only `Mira/Controls/IqStatisticsView.cs` changes in the product. Existing tests pass without modification.
- Follow `.editorconfig`; run `dotnet format Mira.slnx` before Validation.

## 5. Non-goals

- `OnPaint`, layout, wording, or formatting changes; other files.

## 6. Implementation freedom

- Helper names and signatures.

## 7. Acceptance criteria

| ID | Condition / input | Expected result | Requirement | Verification |
|----|-------------------|-----------------|-------------|--------------|
| A1 | Existing tests (`CovarianceUiTests`, `SelectionOrderingTests`) | Pass unchanged | R1 | Automated |
| A2 | Before/after comparison over the full combination of SD ratio {null, +∞, 0.004, 1.234, 999.996, 1000, 12345}, principal axis {null, −89.9, −0.04, 45.25, 89.94, 89.96, 90}, correlation {null, −0.004, −0.5, 0.999}, blocks {0, 1, 2, 9, 10, 500}, defined {false, true}, major SD {null, 0, 1}, excluded blocks {0, 3} | `AccessibleDescription` and the four values identical for every combination | R1 | Manual (by Claude with a temporary harness test that is never committed; result in the completion report) |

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
