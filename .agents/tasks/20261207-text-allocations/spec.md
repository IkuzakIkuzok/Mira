# Build readout texts without intermediate strings

- Status: Approved
- Task ID: 20261207-text-allocations
- Branch: agents/text-allocations

---

## 1. Objective

Readout texts that are rebuilt often (the selection summary on every throttled selection update, point details on
every hover) are assembled from many intermediate strings: each SI-formatted value, each conditional fragment, and
helper results such as `FrequencyText` are separate strings that are copied again into the final text. Some labels are
also assigned twice per update, which lays them out twice. Compose each text directly into its final buffer and assign
each label once, while keeping every displayed character unchanged. The performance gain is expected to be small; the
change must also make the long one-line expressions easier to read.

## 2. Requirements

- R1: Every displayed text (labels, tooltips, `DescribePoint` results) is character-for-character identical to today
  for every input.
- R2: SI-formatted values are written into interpolated strings and `StringBuilder`s without first creating a string.
- R3: In the frequently rebuilt texts listed in 3.3, conditional fragments are appended in place instead of being
  created as separate strings.
- R4: `MainForm.RenderSelection` and `MainForm.QueueSelection` assign `_summary.Text` exactly once per call.

## 3. Design

> Everything in this section is **Fixed**. Neither Codex nor Claude changes it without human approval.

### 3.1 Internal API

```csharp
namespace Mira.Formatting;

// A value in base units, formatted like SiUnits.Format(value, unit, significantDigits) when interpolated.
internal readonly struct SiQuantity : ISpanFormattable
{
    // ToString(), ToString(format, provider): exactly SiUnits.Format(value, unit, significantDigits);
    // format and provider are ignored (the SI text is always culture-independent).
    // TryFormat: true and the full text when it fits in destination; otherwise false with charsWritten = 0.
}

internal static class SiUnits
{
    // New factory; the existing Format overloads stay unchanged.
    internal static SiQuantity Quantity(double value, string unit, int significantDigits = 6);
}
```

- `TryFormat` delegates to the existing `SiUnits.Format(Span<char>, …)`. When that method falls back to an allocated
  string (the destination is too small), `TryFormat` returns false so the caller can retry with a larger buffer.
- No boxing: callers use the struct directly in interpolation holes (`{SiUnits.Quantity(x, "V")}`), which binds to the
  generic `AppendFormatted<T>`.

### 3.2 Behavioral contract

- Texts: identical to today (R1), including number formats (`N0`, `P2`, `F2`, `F3` with the current culture, as now),
  the Unicode minus sign and SI prefixes from `SiUnits`, `—` placeholders, line breaks and spacing.
- Label assignments: each listed label receives its final text in one assignment. In `QueueSelection` the suffix
  ("Updating included acquisitions…" when a population operation is pending, otherwise "Updating phase and complex
  coefficients…") is chosen before the single assignment; the timer start logic is unchanged.
- Threading: unchanged (UI thread only). No shared or cached `StringBuilder`; each text uses a local builder or a
  single interpolated string.

### 3.3 Structure

- B (all string-returning `SiUnits.Format(double, …)` call sites in `Mira`) uses `SiUnits.Quantity` instead:
  `MainForm` (constructor tooltip, `RenderMetadata`, `RenderSelection`, `FrequencyText`, `Describe`),
  `LongTermAnalysisForm` (`RenderPlot`, `InspectPoint`), `TimeDomainAnalysisForm.Publish`. Where a conditional
  chooses between a quantity and a placeholder (`Relative = … : "—"`, `Overall mean`, `Elapsed = … : "unavailable"`),
  the method appends the chosen branch to a `StringBuilder` (C).
- C (frequently rebuilt texts) are built with one local `StringBuilder` and `Append($"…")` (the interpolated-handler
  overload, which writes in place), with `if` statements for conditional fragments:
  - `FrequencyText` becomes `AppendFrequency(StringBuilder text, double frequency)` (private static), used by
    `QueueSelection` and `RenderSelection`.
  - `RenderSelection`: the undefined and defined summary texts, including the residual, mean phase and empty-block
    fragments.
  - `Describe(PhasePoint)`: block prefix, used count, phase, elapsed time and recording times (the `TimeText` format
    `yyyy-MM-dd HH:mm:ss.fff` with the current culture, or `None`) are appended in place. `TimeText` stays for
    `RenderMetadata`.
  - `LongTermAnalysisForm.InspectPoint` (hover) and `ClippingText` (as an append helper or inline).
- Rarely rebuilt texts (constructor tooltip, `RenderMetadata`, `LongTermAnalysisForm.RenderPlot`,
  `TimeDomainAnalysisForm.Publish`) only switch to `SiUnits.Quantity` (B) and otherwise keep their structure, except
  where a quantity/placeholder conditional requires C (`RenderPlot`'s `Overall mean`).

## 4. Constraints

- Compatibility: no public API change; `SiUnits.Format` overloads and their behavior are unchanged.
- Dependencies: none added.
- Do not modify: `ClippingSummary`, `SourceWarnings`, `IqStatisticsView` (already span-based), axis tick formatting,
  plot data, any text content.
- Design rules (`docs/DEVELOPMENT.md`, Units and coordinates): values stay in base units; SI prefixes are applied only
  when formatting for display.
- Conventions: follow `.editorconfig`; run `dotnet format Mira.slnx` before Validation. Each rewritten method must read
  top to bottom in display order (one `Append` per visible fragment or line), with no nested conditional expressions.
- Tests: UI-project tests carry `[Trait("Category", "UI")]`.

## 5. Non-goals

- Caching texts or builders across calls, custom interpolated string handlers, `string.Create` tricks.
- Changing wording, spacing or number formats; changing other formatting helpers (`ClippingSummary.Format`,
  `SourceWarnings.Describe`).
- Other allocations in the render paths (plot series, LINQ, statistics view).

## 6. Implementation freedom

- `SiQuantity` field layout and how `TryFormat` detects the fallback.
- Builder initial capacities; local helper methods inside the listed forms.
- Test file layout.

## 7. Acceptance criteria

| ID | Condition / input | Expected result | Requirement | Verification |
|----|-------------------|-----------------|-------------|--------------|
| A1 | `SiQuantity.ToString()` and `$"{SiUnits.Quantity(v, u, d)}"` for values 0, −0, ±1e-31, 1e-30, 999.9999e-3, 999.9995, −1234.5, 1e33, NaN, ±∞, with digits 1, 3, 6, 9, 17 and units "V", "Hz", "s" | Equal to `SiUnits.Format(v, u, d)` | R1, R2 | Automated (UI project, beside `SiUnitsTests`) |
| A2 | `TryFormat` into destinations of every length from 0 to the text length + 1, for a short value (1 with unit "V") and a long one (−1.2345678901234567e40 with unit "V", digits 17) | False with `charsWritten` 0 when shorter than the text; true with exactly the text otherwise | 3.1 | Automated |
| A3 | `RenderSelection` with empty blocks (exclusion leaving `TotalBlocks > Points.Count`); `QueueSelection` while a population operation is pending | `_summary.TextChanged` is raised exactly once per call; the text contains `Empty blocks:` / `Updating included acquisitions…` respectively | R4 | Automated (UI) |
| A4 | Existing UI and Core tests | Pass unchanged | R1 | Automated |
| A5 | Before/after comparison of every rewritten text over the sample file and synthetic data covering each branch: DC bin, undefined selection, residual undefined, low-amplitude mean phase, empty blocks, block size 1 and > 1, used < acquisitions, undefined phase, missing elapsed time, missing recording times, non-finite relative mean, no overall mean, decreasing times, pending population operation | Every text identical | R1 | Manual (by Claude with a temporary harness that is never committed; result in the completion report) |
| A6 | `SelectionRendering` benchmark before and after | Allocated bytes per render reported for reference (no threshold) | — | Manual (by Claude, with the UI go-ahead; result in the completion report) |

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
