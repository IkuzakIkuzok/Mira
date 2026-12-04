# Untangle AxisTicks.CreateMinor and Linear

- Status: Approved
- Task ID: 20261204-axisticks-refactor
- Branch: agents/axisticks-refactor

---

## 1. Objective

`AxisTicks.CreateMinor` (cognitive complexity 37) checks preconditions, chooses log mantissas through a nested
conditional, measures the smallest major interval, and subdivides intervals including the partial ones at both edges, all
in one method with a two-branch `if`. `Linear` (15) chooses its round factor and fallback factor through chained
conditionals. Split both into named steps without changing any tick.

## 2. Requirements

- R1: Every result of `CreateGrid`, `CreateEqualLinear`, `Create`, `CreateMinor`, and `SignificantDigits` is
  bit-for-bit identical to today for every input.
- R2: `CreateMinor` reads as: preconditions → candidates (log or linear) → filter.
- R3: The round-factor choice in `Linear` is a named step.

## 3. Design

> Everything in this section is **Fixed**. Neither Codex nor Claude changes it without human approval.

- No signature change to any non-private member of `AxisTicks`, `AxisTick`, or `AxisGrid`.
- `CreateMinor` keeps its precondition check, then obtains candidates from one of two private helpers:
  - log candidates (when the axis is logarithmic and the view holds at least two 1/2/5 ticks), with the mantissa set
    `[1..9]`, `[1, 2, 5]`, or `[1]` chosen by a helper from pixels per decade, using today's comparisons;
  - linear candidates (linear axes and tightly zoomed log axes): smallest major interval in pixels, divisions via
    `LinearMinorDivisions`, then subdivision of each interval including the partial intervals before the first and
    after the last major tick, in today's order. When the step is invalid or no division fits, the result is empty, as
    today.
  - Then `FilterMinor`, unchanged.
- `Linear`: helpers for the round factor (`1/2/5/10` against `√2`, `√10`, `√50`) and the next smaller factor
  (`10→5→2→1→0.5`); expressions and order of floating-point operations unchanged.
- Helper names and exact signatures are free (6).

## 4. Constraints

- Only `Mira/Controls/AxisTicks.cs` changes (plus tests). Existing tests pass without modification.
- Follow `.editorconfig`; run `dotnet format Mira.slnx` before Validation.

## 5. Non-goals

- `Create`, `CreateEqualLinear`, `Multiples`, `Logarithmic`, `FilterMinor`, `SignificantDigits` beyond what the helpers
  require; any change to tick choice, density, or labels; other files.

## 6. Implementation freedom

- Names and signatures of private helpers.

## 7. Acceptance criteria

| ID | Condition / input | Expected result | Requirement | Verification |
|----|-------------------|-----------------|-------------|--------------|
| A1 | Existing tests (`AxisTicksTests`, `FormatTickTests`, `EqualScaleTests`, rendering tests) | Pass unchanged | R1 | Automated |
| A2 | Before/after comparison: `CreateGrid` (linear and log), `CreateEqualLinear`, and `SignificantDigits` over a fixed-seed set of ≥ 100,000 random bounds (including tiny, huge, negative, near-zero, and tightly zoomed log spans), target intervals 1–25, and pixel spans 0–2,000 | All positions and values bitwise identical | R1 | Manual (by Claude with a one-off reflection harness outside the repository; result in the completion report) |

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
