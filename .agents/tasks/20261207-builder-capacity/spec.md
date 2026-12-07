# Size readout builders from their expected text length

- Status: Approved
- Task ID: 20261207-builder-capacity
- Branch: agents/builder-capacity

---

## 1. Objective

The readout texts introduced in 20261207-text-allocations are built with `new StringBuilder()` at the default capacity
(16 characters). Each text is 64–300 characters, so the builder grows several times while appending, and the
`SelectionRendering` benchmark showed about 0.8 KB more allocation per render than before. The length of each text is
predictable: fixed wording plus numbers formatted with fixed precision. Give each builder an initial capacity that
holds its text, so it allocates one buffer.

## 2. Requirements

- R1: Every builder introduced by 20261207-text-allocations starts with a capacity that holds the longest text it
  produces in normal use, so it does not grow while appending.
- R2: Displayed texts are unchanged.
- R3 (reference, not a pass/fail threshold): allocations per render in the `SelectionRendering` benchmark are reported
  next to the values before 20261207-text-allocations (89,584 B and 2,536 B for axis 0; 84,069 B and 2,640 B for
  axis 1) and after it (90,368 B, 3,320 B; 84,984 B, 3,424 B). The builder buffer itself (about 2 bytes per character
  of capacity) replaces the growth chunks, so the result is expected near the "before" values, not below them.

## 3. Design

> Everything in this section is **Fixed**. Neither Codex nor Claude changes it without human approval.

- Each builder gets its capacity from a named `private const int` next to the method that uses it, with a one-line
  comment stating the basis (fixed wording plus bounded number widths). Lengths measured over the sample file and
  synthetic data (characters; the constant must be at least the measured maximum plus a margin for wider numbers,
  rounded up to a multiple of 32):

  | Builder | Measured length | Capacity |
  |---------|-----------------|----------|
  | `MainForm.QueueSelection` | 64–92 | 128 |
  | `MainForm.RenderSelection` (both summaries) | 134–264 | 320 |
  | `MainForm.Describe` | 137–211 | 256 |
  | `LongTermAnalysisForm.InspectPoint` | 129–157 | 192 |
  | `LongTermAnalysisForm.RenderPlot` | up to about 300 | 384 |

- A text longer than the capacity is still built correctly (the builder grows); capacity is not a limit.
- No other change: no cached or shared builders, no change to what is appended.

## 4. Constraints

- Only `Mira/MainForm.cs` and `Mira/LongTermAnalysisForm.cs` change.
- Conventions: follow `.editorconfig`; run `dotnet format Mira.slnx` before Validation.

## 5. Non-goals

- Exact length calculation, `string.Create`, pooling, or changes to `SiQuantity` or other texts.

## 6. Implementation freedom

- Constant names and comment wording.

## 7. Acceptance criteria

| ID | Condition / input | Expected result | Requirement | Verification |
|----|-------------------|-----------------|-------------|--------------|
| A1 | Existing tests, including `SelectionSummaryTests` and `SiQuantityTests` | Pass unchanged | R2 | Automated |
| A2 | Review of the five builders | Each uses its named capacity constant from 3 | R1 | Review |
| A3 | `SelectionRendering` benchmark after the change | Reported against both earlier measurements | R3 | Manual (by Claude, with the UI go-ahead; result in the completion report) |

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
