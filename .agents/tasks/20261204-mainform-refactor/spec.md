# Make logic in MainForm easy to find

- Status: Approved
- Task ID: 20261204-mainform-refactor
- Branch: agents/mainform-refactor

---

## 1. Objective

`MainForm` is long, and some real logic is hidden inside the constructor's event-handler lambdas and inside long
methods. The goal is readability, not a complexity number: keep straightforward control assembly as it is, and move
only multi-step logic into named methods.

Reviewed candidates (S3776 above 15) and the decision for each:

| Method | Value | Decision |
|---|---|---|
| Constructor | 31 | Keep control assembly and one-line event wiring. Extract the form `KeyDown` handler and the `_block.ValueChanged` handler. Group the body with plain section comments (no `#region`). |
| `ProcessAsync` (load/reanalyze) | 19 | Extract the initial frequency-bin choice and the "apply the new data to the controls" block; keep the operation/try/catch flow in place. |
| `BuildIqRangeMenu` | 16 | Extract the dropdown `Closing` handler and the button `Click` handler; their conditions are the subtle part. |
| `UpdatePopulationAsync` | 15 | No change: it reads top to bottom as start → run → publish → handle failure; the two `catch` blocks differ only in message and merging them would not make it clearer. |

## 2. Requirements

- R1: Behavior is unchanged (keyboard shortcuts, arrow-key frequency stepping, drag and drop, dropdown open/close,
  loading, reanalysis, block-size linkage to the time-domain window).
- R2: Each extracted handler has a name that says what it does, and the constructor shows the wiring at a glance.

## 3. Design

> Everything in this section is **Fixed**. Neither Codex nor Claude changes it without human approval.

- No change to non-private members, UI layout, texts, or tooltips.
- Constructor: section comments such as `// Appearance`, `// Choices and accessible names`, `// Tooltips`,
  `// Export menu`, `// Event wiring`. Statement order is unchanged except that extracted lambdas become method-group
  subscriptions in the same position (subscription order per event is unchanged).
- Form `KeyDown`: a private `async void` handler method with the same three checks in the same order
  (Ctrl+O when not busy, Escape, Left/Right on the focused spectrum). The Left/Right step becomes a private method that
  moves the selected bin by ±1, clamped to the valid range.
- `_block.ValueChanged`: a private method (queue selection, then rebind the time-domain window).
- `ProcessAsync`: a private static method choosing the bin after analysis (nearest bin to the previous frequency on
  reanalysis; on a new file, bin 1 when nothing is used, otherwise the largest-RMS non-DC bin), and a private method that
  applies the loaded data to the title, file label, tooltips, and the frequency/block control limits (with
  `_suppressEvents` set exactly as today).
- `BuildIqRangeMenu`: private methods for the `Closing` and `Click` handlers, with the same conditions and comments.

## 4. Constraints

- Only `Mira/MainForm.cs` changes in the product (plus tests). Existing tests pass without modification.
- Follow `.editorconfig`; run `dotnet format Mira.slnx` before Validation.

## 5. Non-goals

- `UpdatePopulationAsync` and any other method not listed in 1; splitting control assembly into methods; `#region`.
- Behavior or UI changes.

## 6. Implementation freedom

- Names of the new private methods; exact wording of section comments.

## 7. Acceptance criteria

| ID | Condition / input | Expected result | Requirement | Verification |
|----|-------------------|-----------------|-------------|--------------|
| A1 | Existing tests (shortcuts, CSV export, fixed I/Q range dropdown, time-domain linkage, loading) | Pass unchanged | R1 | Automated |
| A2 | New characterization test, written and passing **before** the refactor: with the sample analyzed and the spectrum focused, form `KeyDown` Right/Left moves the selected bin by ±1; at bin 0 Left stays 0; at the last bin Right stays last; with the spectrum not focused the bin does not change | Same results after the refactor | R1 | Automated |
| A3 | New characterization test (before the refactor): `Escape` via form `KeyDown` while a reanalysis is running cancels it (status shows the canceled message, previous result retained) | Same after | R1 | Automated |
| A4 | App: Ctrl+O, Escape during loading, arrow keys on the spectrum, drag and drop a file, I/Q range dropdown (open with the button, close by clicking the button again, keep open while choosing a unit), change Block size with the time-domain window open | Same behavior as before | R1 | Manual: `dotnet run --project Mira -c Release -- .\samples\sample_data.bin` |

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
