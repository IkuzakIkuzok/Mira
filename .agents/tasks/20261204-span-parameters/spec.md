# Take spans in private methods that only read or fill a buffer

- Status: Approved
- Task ID: 20261204-span-parameters
- Branch: agents/span-parameters

---

## 1. Objective

Several private methods take `T[]` although they only read a buffer or fill one in place. An array parameter suggests
the method may keep, resize or share the array; `ReadOnlySpan<T>` / `Span<T>` states the actual contract (borrowed for
the call, read-only or written in place) and accepts slices. Change those parameters, and leave arrays where the method
really needs an array.

## 2. Requirements

- R1: Results are bitwise identical; no public or internal API changes.
- R2: A parameter is a span exactly when the method only reads it (`ReadOnlySpan<T>`) or writes elements in place
  (`Span<T>`) during the call, and does not store it, capture it in a lambda, or pass it on as an array.

## 3. Design

> Everything in this section is **Fixed**. Neither Codex nor Claude changes it without human approval.

Change (all private):

| Method | Parameter | New type |
|--------|-----------|----------|
| `MeanWaveform.AddCorrected` | `sums` | `Span<double>` |
| `MeanWaveform.DivideInPlace` | `values` | `Span<double>` |
| `SpectrumAnalyzer.CreateCorrections` | `frequency` | `ReadOnlySpan<double>` |
| `SpectrumAnalyzer.TransformAcquisition` | `window`, `correction`, `work` | `ReadOnlySpan<double>`, `ReadOnlySpan<Complex>`, `Span<Complex>` |
| `SpectrumAnalyzer.PrepareWindowedSamples` | `window`, `work` | `ReadOnlySpan<double>`, `Span<Complex>` |
| `SelectionPlotData.SampleAllBlocks` | `points` | `Span<PlotPoint>` |
| `SelectionPlotData.SampleTimedBlocks` | `points` | `Span<PlotPoint>` |

Keep arrays (reason recorded so the decision is visible in review):

- Ownership transfer — the array is stored: `MeanWaveform` constructor, `SpectrumResult` constructor,
  `SpectrumAnalyzer.Aggregate` (`frequency` is stored by `SpectrumResult`), `TimeDomainAnalysisForm.SetBlocks`.
- Captured by a lambda (spans cannot be): `SpectrumAnalyzer.TransformAcquisitions` (`window`, `correction` are used
  inside `Parallel.For`), `TimeDomainAnalysisForm.PrepareWaveforms` (`blocks` is a snapshot handed to the worker and
  used with LINQ).
- Results: `BlockList.TryParse` (`out int[]`).
- Hand-tuned FFT: `FastFourierTransform.PassRadix7` (`twiddleTable`) is left as is; it is a hot path written with
  `MemoryMarshal` references, and the gain is only stylistic.

Out of scope: `IReadOnlyList<T>` parameters (they accept non-array collections) and the method bodies beyond what the
type change requires (for example, `values.Length` stays valid on a span).

## 4. Constraints

- Only the files of the methods above change: `Mira.Core/Analysis/MeanWaveform.cs`,
  `Mira.Core/Analysis/SpectrumAnalyzer.cs`, `Mira/SelectionPlotData.cs`. Existing tests pass without modification.
- No arithmetic change (no reciprocal multiplication, no explicit vectorization); cancellation checks stay as they are.
- Follow `.editorconfig`; run `dotnet format Mira.slnx` before Validation.

## 5. Non-goals

- Performance work, public API changes, other files.

## 6. Implementation freedom

- Whether call sites pass the array directly (implicit conversion) or use `AsSpan()`.

## 7. Acceptance criteria

| ID | Condition / input | Expected result | Requirement | Verification |
|----|-------------------|-----------------|-------------|--------------|
| A1 | Existing tests (`MeanWaveformTests`, `BaselineTests`, spectrum tests, `SelectionPlotDataTests`, others) | Pass unchanged | R1 | Automated |
| A2 | Before/after comparison of mean waveforms and spectra over the sample file and synthetic sets (all preprocessing modes, with and without exclusion) | Bitwise identical | R1 | Manual (by Claude with a temporary harness that is never committed; result in the completion report) |
| A3 | Review of the signatures | Each changed parameter matches R2; each kept array has one of the reasons in 3 | R2 | Review |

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
