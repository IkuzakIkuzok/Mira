# Untangle MeanWaveform.Create and share baseline correction with SpectrumAnalyzer

- Status: Approved
- Task ID: 20261204-meanwaveform-refactor
- Branch: agents/meanwaveform-refactor

---

## 1. Objective

`MeanWaveform.Create` (cognitive complexity 40) validates, counts the population, fits each acquisition's baseline,
accumulates, and divides in one method. Its baseline code is a copy of `SpectrumAnalyzer.PrepareWindowedSamples` (16),
kept in sync only by a comment ("Keep the baseline arithmetic identical…"). Extract the baseline fit into one shared
type so the two cannot drift, and split `Create` into named steps.

## 2. Requirements

- R1: Results are bit-for-bit identical to today for both mean waveforms and spectra, including exception types,
  messages, and the order in which failures and cancellation are detected.
- R2: Baseline validation, fitting, and correction exist in exactly one place, used by both callers.
- R3: `MeanWaveform.Create` (range overload) reads as a sequence of named steps.

## 3. Design

> Everything in this section is **Fixed**. Neither Codex nor Claude changes it without human approval.

### 3.1 Shared baseline

```csharp
namespace Mira.Core.Analysis;

// Per-acquisition baseline for the selected preprocessing, fitted after validating that every sample is finite.
internal readonly struct Baseline
{
    // Validates samples (InvalidDataException "Acquisition {acquisition + 1} contains a non-finite sample."),
    // then fits the mean and, for LinearDetrend, the least-squares slope about the record center.
    // Checks cancellation every 4,096 samples in each pass, as today.
    internal static Baseline Fit(ReadOnlySpan<double> samples, Preprocessing preprocessing, int acquisition,
        CancellationToken cancellationToken);

    // Corrected value of sample k: the raw sample for None, otherwise sample - mean - slope * (k - center).
    internal double Correct(double sample, int k);
}
```

The arithmetic (running mean, slope accumulation, denominator, center, correction expression and evaluation order) is
moved verbatim; only its location changes.

### 3.2 Callers

- `SpectrumAnalyzer.PrepareWindowedSamples`: `Baseline.Fit`, then the existing windowing loop using `Correct`.
- `MeanWaveform.Create` (range overload): argument checks as today, then private static steps (names free): count used
  acquisitions; for each used acquisition fit its baseline and add corrected samples; divide by the used count. The
  `(k & 4095) == 0` cancellation checks and the final check before returning stay where they are in each loop.
- No public API change. The comment about keeping the arithmetic identical is removed (no longer needed).

## 4. Constraints

- No behavior or public API change; existing tests pass without modification.
- Only `MeanWaveform.cs`, `SpectrumAnalyzer.cs`, and the new `Baseline.cs` change (plus tests).
- Follow `.editorconfig`; run `dotnet format Mira.slnx` before Validation.

## 5. Non-goals

- Other `SpectrumAnalyzer` methods, other files; performance changes (e.g. fusing passes).

## 6. Implementation freedom

- Names of private helpers; `Baseline`'s private fields.
- Tests: new direct `Baseline` tests in `Mira.Tests`.

## 7. Acceptance criteria

| ID | Condition / input | Expected result | Requirement | Verification |
|----|-------------------|-----------------|-------------|--------------|
| A1 | Existing Core and UI tests | Pass unchanged | R1 | Automated |
| A2 | `Baseline.Fit` on `[1, 2, 4]` with None / RemoveMean / LinearDetrend; `Correct` for each k | None returns the raw samples; RemoveMean subtracts 7/3; LinearDetrend leaves residuals summing to ~0 with zero least-squares slope | R2 | Automated |
| A3 | `Baseline.Fit` on a record containing NaN at index 1, acquisition 4 | `InvalidDataException` "Acquisition 5 contains a non-finite sample." | R1, R2 | Automated |
| A4 | Before/after comparison on `samples/sample_data.bin`: `MeanWaveform.Create` for each preprocessing and exclusion, a block range, and `SpectrumAnalyzer.Analyze` with default settings for each preprocessing | All `double` values bitwise identical | R1 | Manual (by Claude with a one-off harness outside the repository; result in the completion report) |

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
