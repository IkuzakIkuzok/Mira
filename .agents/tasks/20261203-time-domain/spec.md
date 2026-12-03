# Time-domain analysis window (mean waveform)

- Status: Approved
- Task ID: 20261203-time-domain
- Branch: agents/time-domain

---

## 1. Objective

Mira only shows the data in the frequency domain (plus per-acquisition means in the long-term window). Add a
**Time-domain analysis** companion window that plots voltage against time for the **mean waveform**: the
equal-weight average of the current population's acquisitions after a baseline correction chosen **in this
window** (no window function), on the common time axis `t[k] = TimeOrigin + k·Δt`. It follows the main window's
loaded file and clipped exclusion, like the long-term window does; its Preprocess setting is independent of the
main window's.

## 2. Requirements

- R1: A **Time-domain analysis…** button in the main window's file bar opens one modeless companion window
  (a second click activates the existing window), enabled under the same conditions as **Long-term analysis…**.
- R2: The window plots one line: `x = TimeOrigin + k·SampleInterval` (seconds) and `y = MeanWaveform.Voltages[k]` (volts)
  for every sample `k`.
- R3: The mean waveform is the equal-weight average, over included acquisitions (clipped exclusion setting),
  of each acquisition preprocessed independently exactly as `SpectrumAnalyzer` does before windowing
  (Remove mean / Linear detrend / None). No window function is applied.
- R4: The window recomputes when the main window publishes a result with a different file or clipped exclusion,
  and when its own Preprocess selection changes. Main-window Window/Preprocess changes alone cause no work.
  Only the latest operation can publish (no stale overwrite).
- R5: A summary line states the source counts, how many acquisitions were averaged and the exclusion setting;
  an empty population shows an explanatory empty state instead of a plot.
- R7: The window has its own **Preprocess** selector (Remove mean / Linear detrend / None). Its initial value is
  the main window's Preprocess at the moment the window is created; afterwards the two are independent.
- R6: README documents the window.

## 3. Design

> Everything in this section is **Fixed**. Neither Codex nor Claude changes it without human approval.

### 3.1 Public API

```csharp
namespace Mira.Core.Analysis;

// Immutable equal-weight average of preprocessed included acquisitions on the source's common time axis.
public sealed class MeanWaveform
{
    public WaveformSet Data { get; }                 // source, shared
    public Preprocessing Preprocessing { get; }
    public bool ExcludePossiblyClipped { get; }
    public int UsedCount { get; }                    // == Data.IncludedCount(ExcludePossiblyClipped)
    // Length Data.SampleCount when UsedCount > 0; empty when UsedCount == 0. Read-only wrapper.
    public IReadOnlyList<double> Voltages { get; }

    // Reads only included acquisitions; never modifies samples.
    public static MeanWaveform Create(WaveformSet data, Preprocessing preprocessing,
        bool excludePossiblyClipped, CancellationToken cancellationToken = default);
}
```

```csharp
namespace Mira;

internal sealed class TimeDomainAnalysisForm : Form
{
    internal TimeDomainAnalysisForm();                         // PlotSettings.Default, Preprocessing.RemoveMean
    // ArgumentNullException for null settings; ArgumentException for an undefined preprocessing value.
    internal TimeDomainAnalysisForm(PlotSettings settings, Preprocessing initialPreprocessing);
    // Same contract as LongTermAnalysisForm.BindAsync, keyed on (data identity, exclusion).
    internal Task BindAsync(WaveformSet data, bool excludePossiblyClipped);
}

public sealed class MainForm
{
    // Existing private PreprocessingText becomes internal static so the new window shows the same wording.
    internal static string PreprocessingText(Preprocessing preprocessing);
}
```

### 3.2 Behavioral contract

- `MeanWaveform.Create` exceptions:
  - `ArgumentNullException`: `data` is null.
  - `ArgumentException`: `preprocessing` is not a defined enum value (same as `SpectrumAnalyzer.Analyze`).
  - `InvalidDataException`: an **included** acquisition contains a non-finite sample (message names the
    1-based acquisition number, as `SpectrumAnalyzer` does). Excluded acquisitions are not read.
  - `OperationCanceledException`: cancellation requested (checked periodically; never returns a partial result).
- Numerics: per-acquisition baseline (mean, and least-squares slope about the center index for Linear detrend)
  computed exactly as `SpectrumAnalyzer.PrepareWindowedSamples` does; then the per-sample average over included
  acquisitions in acquisition order. Results must match an independent straightforward computation within a
  relative tolerance of 1e-12 (absolute 1e-15 V near zero).
- Thread safety: `MeanWaveform` is immutable and safe to share. `Create` may run on any thread. The form is UI-thread only.
- Ownership: `MeanWaveform` shares the source `WaveformSet` (not copied); `Voltages` is a new array it owns.
- Form binding: identical policy to `LongTermAnalysisForm.BindAsync`: no work if the same (data reference,
  exclusion) is bound or being prepared; otherwise cancel the previous operation, clear the plot,
  compute on a worker, publish only if still current. Changing the window's Preprocess selector while data is
  bound starts a new operation the same way (keyed on data, exclusion and the selected preprocessing); before
  any bind it only stores the selection. `OutOfMemoryException` shows a message in the summary
  instead of crashing (same wording pattern as long-term). Disposing the form cancels work.
- Main window: owns at most one instance (`_timeDomainWindow`), created/activated by the button, rebinds it in
  `PublishResult` with `result.Data`, `result.Settings.ExcludePossiblyClipped`, and disposes it in `Dispose`,
  exactly like `_longTermWindow`. It is created with `new TimeDomainAnalysisForm(this._settings,
  result.Settings.Preprocessing)`. The window is owned (`Show(this)`).

### 3.3 Structure

- `Mira.Core/Analysis/MeanWaveform.cs` (new).
- `Mira.Core/Analysis/SpectrumAnalyzer.cs`: the baseline fit may be extracted into an internal helper shared with
  `MeanWaveform` **only if** `SpectrumAnalyzer`'s results stay bit-identical (existing tests must pass unchanged).
  Otherwise leave it untouched and reimplement the fit in `MeanWaveform`.
- `Mira/TimeDomainAnalysisForm.cs` (new), modeled on `LongTermAnalysisForm` (layout, fonts, colors, reset button).
- `Mira/MainForm.cs`: button `_timeDomain` (`Text = "Time-domain analysis…"`, after `_longTerm` in the file bar),
  window lifetime and rebinding, `PreprocessingText` visibility.

### 3.4 Window UI

- Title: `"Mira — Time-domain analysis"`, after binding `"Mira — Time-domain analysis — {file name}"`.
  `ClientSize 1080×640`, `MinimumSize 760×460`, `StartPosition CenterParent`, same font/colors as the long-term window.
- Rows: file path label; controls row with a `"Preprocess"` caption, a DropDownList `ComboBox` (field `_preprocess`,
  `AccessibleName = "Preprocess"`, items are the `Preprocessing` enum values displayed with
  `MainForm.PreprocessingText`, as in the main window) and a **Reset axes** button; summary label (2 lines); the plot; notes label.
- Plot (`PlotView`, `Style = settings.Style`): `Title = "Mean waveform"`, `XLabel = "Time"`, `XUnit = "s"`,
  `YLabel = "Mean voltage"`, `YUnit = "V"`, `AccessibleName = "Mean waveform"`. One series named
  `"Mean of used acquisitions"`, color `settings.CoherentAmplitude`, lines only (no markers),
  linear axes, automatic bounds (`SetData` defaults).
- Summary, line 1: `$"Total {Count:N0} / {ClippingSummary.Format(data)} / Used {UsedCount:N0}    Exclusion {ON|OFF}"`;
  line 2: `$"Samples {SampleCount:N0}    Δt = {SiUnits.Format(SampleInterval, "s")}    Time axis [{SiUnits.Format(TimeOrigin, "s")}, {SiUnits.Format(LastSampleTime, "s")}]"`.
  While preparing: `"Preparing mean waveform…"`.
- Empty states (`EmptyText`): before binding `"Open a measurement in the main window."`; while preparing
  `"Preparing mean waveform…"`; `UsedCount == 0`: `"No acquisitions used. Change exclusion in the main window."`.
- Notes (secondary color): `"Equal-weight average of the used acquisitions after each one's preprocessing; no window is applied.\nComponents not phase-locked to the acquisition start average toward zero.   Ctrl+wheel: zoom   Right-drag: pan   Double-click: reset."`

## 4. Constraints

- Compatibility: no change to existing behavior, results, or tests. `SpectrumAnalyzer` output bit-identical.
- Dependencies: no new packages.
- Do not modify: `LongTermAnalysisForm`, `LongTermAnalysis`, `PlotView`, `PlotSettings`, CSV export.
- Conventions: `.editorconfig`, existing style, XML doc comments on new public/internal members, English.
- Design rules (docs/DEVELOPMENT.md):
  - Layering: `MeanWaveform` lives in Core `Analysis` (depends on `Data` only); no wording or UI policy in Core.
    The form owns wording.
  - Units: volts and seconds stored; SI prefixes only when formatting.
  - Validation responsibilities: `MeanWaveform.Create` checks its own preconditions (3.2) only.
  - Clipping population: exclusion changes only which acquisitions are averaged; source counts stay independent.
  - Background operations: compute on a worker with its own `CancellationTokenSource`; newer binds cancel older;
    publish only if the operation and (data, preprocessing, exclusion) are still current (A-B-A safe);
    failed or canceled operations never publish partial data. Published data is immutable.
- docs/DEVELOPMENT.md: add `TimeDomainAnalysisForm` to the Mira project layout list next to `LongTermAnalysisForm`,
  and `MeanWaveform` to the Analysis line ("…long-term means, mean waveforms, and…").

## 5. Non-goals

- Showing individual acquisitions, overlays, block averages, or the selected frequency component.
- Hover/point inspection, CSV export of the mean waveform, logarithmic axes, statistics (RMS, peak-to-peak).
- Applying the window function, filtering, or resampling.
- Refactoring `LongTermAnalysisForm` into a shared base or changing the main window layout beyond the new button.

## 6. Implementation freedom

- Private helpers, internal naming, whether to share the baseline fit (subject to 3.3).
- Accumulation strategy (e.g. running sum then divide), parallelism, cancellation check frequency.
- Exact margins and row heights, provided the layout resembles the long-term window and nothing overlaps at minimum size.
- Test file names, following existing patterns (`Mira.Tests/*Tests.cs`, `Mira.UiTests` helper + `MainFormTests` fact).

## 7. Acceptance criteria

| ID | Condition / input | Expected result | Requirement | Verification |
|----|-------------------|-----------------|-------------|--------------|
| A1 | Synthetic set of 3 acquisitions × 5 samples with known values, `None`, no exclusion | `Voltages[k]` = arithmetic mean of the 3 samples at k (computed independently in the test); `UsedCount` 3 | R3 | Automated |
| A2 | Same data, `RemoveMean` | each acquisition minus its own mean, then averaged; matches hand-computed values | R3 | Automated |
| A3 | Acquisitions `a_n + b_n·k + s[k]` with a fixed non-linear `s`, `LinearDetrend` | equals `s` minus its own least-squares line (independent fit in the test) | R3 | Automated |
| A4 | One flagged acquisition (ClippingFlags.Lower); exclude false vs true | true averages only the unflagged ones and `UsedCount` drops by one; false includes it | R3 | Automated |
| A5 | All acquisitions flagged, exclude true | `UsedCount` 0, `Voltages` empty | 3.1 | Automated |
| A6 | Non-finite sample in an included acquisition / only in an excluded one | `InvalidDataException` naming the 1-based acquisition / no exception | 3.2 | Automated |
| A7 | null data; `(Preprocessing)99`; pre-canceled token | `ArgumentNullException`; `ArgumentException`; `OperationCanceledException` | 3.2 | Automated |
| A8 | Sample file, `Create` with `RemoveMean` | `Voltages` matches per-sample average of `(sample − acquisition mean)` computed in the test; the input sample arrays are unchanged | R3 | Automated |
| A9 | Sample loaded in main form; click the button twice | One `TimeDomainAnalysisForm` (`_timeDomainWindow`), reused; title ends with the sample file name | R1 | Automated |
| A10 | After A9, window prepared | Plot has one series with `SampleCount` points; `X[k]` = `TimeOrigin + k·Δt`, `Y[k]` = `MeanWaveform.Create(data, RemoveMean, false).Voltages[k]` (tolerance 1e-12 rel.) | R2 | Automated |
| A11 | Window's `_preprocess` set to `None`, then `LinearDetrend` | After each, the plot Y equals `Create` with that setting | R4, R7 | Automated |
| A11b | Main Preprocess was `RemoveMean` when the window was created; then change main Preprocess to `None` and main Window function | Window's `_preprocess` stays `RemoveMean`, plot unchanged and no new preparation starts (plot data instance unchanged) | R4, R7 | Automated |
| A11c | Close the window, set main Preprocess to `LinearDetrend`, open again | New window's `_preprocess` is `LinearDetrend` | R7 | Automated |
| A12 | Toggle main clipped exclusion | Summary `Used` and `Exclusion ON/OFF` follow; plot equals `Create` with the new exclusion | R4, R5 | Automated |
| A13 | Set the window's Preprocess A → B → A quickly without awaiting; also bind exclusion off → on → off quickly | Final plot corresponds to the last request in each case | R4 | Automated |
| A14 | Close the window, click the button again; dispose main form with the window open | New window created; disposal disposes the window without exceptions | R1 | Automated |
| A15 | Run the app with the sample, open the window at default and minimum size | Waveform visible, summary/notes readable, nothing overlaps; zoom/pan/reset work; the window's Preprocess selector updates the waveform; main Preprocess does not | R1–R5 | Manual: `dotnet run --project Mira -c Release -- .\samples\sample_data.bin` |

## 8. Validation

```sh
dotnet build Mira.slnx -c Release -warnaserror
dotnet test Mira.slnx -c Release
```

## 9. Open questions

- None.

## Documentation

README: add a short "Time-domain analysis" section after the long-term analysis section: what the window shows
(mean of used acquisitions after its own Preprocess selection, no window, on the record time axis), that it follows
the main window's file and exclusion, that its Preprocess starts from the main window's but is independent, and that components not phase-locked to the acquisition start average
toward zero. Mention the button in the step list where **Long-term analysis…** is introduced, if there is one.
In the README's startup-settings JSON example, change the `coherentAmplitude` comment to
`// spectrum coherent curve and its checkbox text; also the time-domain mean waveform`.
No new settings key is added (the mean waveform is the time-domain counterpart of the coherent average).
