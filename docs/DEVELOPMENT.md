# Mira developer guide

This guide covers building, the design rules that span several components,
known limitations, and validation and measurement procedures. Behavior of an
individual type or member is documented in the source code's XML comments; read
those for details such as formulas, thresholds, caching and cancellation. For the
application overview and operating instructions, see the [user guide](../README.md).

## Build and run

Development requires Windows and the .NET 10 SDK with Windows desktop support.
Run these commands from the repository root:

```powershell
dotnet build Mira.slnx -c Release
dotnet run --project Mira -c Release -- .\samples\sample_data.bin
```

The executable is `Mira/bin/Release/net10.0-windows/Mira.exe`. It requires
the .NET 10 Windows Desktop Runtime. The measurement path is optional; without
it, use the application's file picker or drag and drop.

Mira uses C#, .NET 10, and Windows Forms. It reuses the supplied binary reader
and FFT implementations. Plotting uses the Windows Forms drawing APIs; there
are no additional GUI, plotting, or numerical packages.

## Project layout and dependencies

- [Mira.Core](../Mira.Core/): a UI-independent library, also intended for
  waveform processing that never performs an FFT.
  - [IO](../Mira.Core/IO/): the binary reader, loading into physical units, and CSV export.
  - [Data](../Mira.Core/Data/): the waveform model and the supplied FFT routines.
  - [Analysis](../Mira.Core/Analysis/): spectra, frequency selection, covariance,
    long-term means, mean waveforms, and the analysis memory estimate.
  - [Buffers](../Mira.Core/Buffers/): the pooled scratch-buffer helper.
- [Mira](../Mira/): the Windows Forms application.
  - [PlotSettings](../Mira/PlotSettings.cs): immutable startup JSON settings; controls
    receive `PlotStyle` values rather than reading settings.
  - [Controls](../Mira/Controls/): plotting, axis ticks, navigation, and input controls.
  - [Formatting](../Mira/Formatting/): number, unit, and tick formatting, and user-facing
    summaries and warnings.
  - [MainForm](../Mira/MainForm.cs), [LongTermAnalysisForm](../Mira/LongTermAnalysisForm.cs), and
    [TimeDomainAnalysisForm](../Mira/TimeDomainAnalysisForm.cs),
    with their display caches [SelectionPlotData](../Mira/SelectionPlotData.cs) and
    [LongTermPlotData](../Mira/LongTermPlotData.cs).
  - [Assets](../Mira/Assets/): application icons; [asset notes](../Mira/Assets/README.md)
    describe their design and generation.
- [Mira.Tests](../Mira.Tests/) and [Mira.UiTests](../Mira.UiTests/): Core and UI tests;
  [TestSupport](../TestSupport/) holds shared test configuration and paths.
- [samples](../samples/): the example measurement used by the walkthrough and tests.

Dependencies point one way. Within Core, `Data` uses only `Buffers`; `Analysis`
depends on `Data`; and `IO` depends on `Data`, with CSV export also reading
`Analysis` results. `Data` and `Analysis` never depend on `IO`. In the application,
forms depend on `Controls` and `Formatting`, while `Formatting` does not depend
on `Controls`. A lower layer never holds the wording, display, or policy of a
higher one: for example, `WaveformSet` exposes clipping counts and timestamp
order as facts, and the UI words them as warnings.

## Cross-component design rules

### Validation responsibilities

Each stage checks only what it owns:

1. `WaveformsReader` checks that the bytes follow the binary layout.
2. `WaveformLoader` checks that the header can form a `WaveformSet` and can be
   calibrated, before reading any record.
3. `WaveformSet` enforces its own invariants as a general waveform collection.
4. Each analysis checks its own preconditions. FFT requirements, including the
   memory estimate, are in `SpectrumAnalyzer.ValidateInput`; `Analyze` always
   applies them.

The application passes `SpectrumAnalyzer.ValidateInput` to the loader, so that
unsuitable files are rejected before their records are read. Data that is valid
as a waveform set but not as FFT input (for example, a single sample per
acquisition) therefore loads in Core but cannot be analyzed.

### Units and coordinates

Analysis, selection, plot data, cursor and event values, and CSV export use base
units: volts, hertz, seconds, and phases in degrees. SI prefixes are applied
only when formatting for display; they never rescale stored values. Frequency
entry is always in Hz. The common record time axis is
`t[k] = TimeOrigin + k * SampleInterval`. Recording `DateTime` values are
metadata; they are not phase origins.

### Acquisition identity

Acquisitions and blocks keep their original zero-based file index everywhere:
in exclusion, block selection, display decimation, hover linking between plots,
order colors, and CSV export. Excluded acquisitions and empty blocks leave gaps
rather than renumbering. Display reduction affects drawing only. Statistics,
hover neighbors, and exported data always use the complete data.

### Background operations and publication

Loading, FFT analysis, population changes, frequency selection, and long-term
preparation run on workers. Each kind of operation owns a cancellation source.
Starting a newer operation cancels the older one. A worker's result is
published on the UI thread only if that operation is still current; this check
uses operation and source identity, so out-of-order (A-B-A) completions cannot
overwrite newer state. A failed or canceled operation leaves the previously
published result untouched. Published results and display caches are immutable.
Data derived from them is cached by result identity, and command availability
is derived from the current state rather than stored separately.

### Clipping population

Clipping flags are recorded from raw ADC bytes at load time. FFTs are always
computed for every acquisition. The exclusion setting changes only aggregation
(`SpectrumResult.WithClippedExclusion`), block averages, long-term statistics,
and exports. Source counts remain independent of the current population.

## Known limitations

- Mira analyzes one file at a time; multi-file comparison is not implemented.
- Frequencies are selected from FFT bins. Direct off-bin projection is not
  implemented, and off-bin components are affected by leakage and the window.
- One preamble applies to every acquisition in a file. Per-acquisition time or
  calibration changes cannot be represented.
- Estimated analysis memory is limited to 1 GiB. This is an allocation
  estimate, not a process memory limit; larger measurements must be split.
- Acquisition indices do not imply consecutive external trigger events.
  Recording times are not guaranteed to be hardware trigger timestamps.
- Equal frequencies alone do not establish phase synchronization between
  separate files.
- The phase reliability threshold, log-amplitude floor, and covariance tolerances
  are display heuristics, not confidence intervals or significance tests.
- CSV export is checked by in-process UI tests, which do not exercise native
  OS file dialogs.

## Provenance

The binary layout and voltage conversion follow the adjacent Aquila repository
(`Aquila/Core/CliCore.Conversion.cs`). That repository is not a build or runtime
dependency. The supplied FFT is retained, including its 2,499-point
specialization and Ooura attribution comments.

## Validation

Both test projects use xUnit.net v3, `Microsoft.NET.Test.Sdk`, and
`xunit.runner.visualstudio`. Open `Mira.slnx` in Visual Studio with .NET 10
support, build the solution, then open **Test > Test Explorer**. Group by the
`Category` trait to separate `Core`, `UI`, and `Benchmark` cases. This follows
the [xUnit Test Explorer integration](https://xunit.net/docs/getting-started/v3/cmdline).
The same discovery and execution are available from the repository root:

```powershell
dotnet test Mira.slnx -c Release --list-tests
dotnet test Mira.slnx -c Release
dotnet test Mira.UiTests -c Release --filter FullyQualifiedName~FrequencyWheelSteps
```

Each test's display name describes what it checks.

Code style is defined in [.editorconfig](../.editorconfig). Format changes and
check that the solution has no remaining style or analyzer messages with:

```powershell
dotnet format Mira.slnx
dotnet format Mira.slnx --verify-no-changes --severity info
```

To find methods worth simplifying, measure cognitive complexity (Sonar S3776)
with the opt-in tooling in [tools/complexity](../tools/complexity/). It builds
into a separate artifacts folder and does not change the projects or the normal
build:

```powershell
dotnet build Mira.slnx -c Release --no-incremental --artifacts-path "$env:TEMP\mira-complexity" `
  -p:CustomAfterMicrosoftCommonTargets="$PWD\tools\complexity\complexity.targets" |
  Select-String S3776
```

Use the result to find methods worth simplifying; a value above the threshold is
a prompt for review, not a failure.

Ordinary Run All and `dotnet test` runs exclude the benchmarks (see below).

Each project copies `samples/sample_data.bin` to its output directory, and tests
resolve it relative to the test assembly. Discovery and execution therefore work
from Test Explorer, another working directory, or a custom `--artifacts-path`.
Generated fixtures, CSVs, and screenshots are isolated under
`TestArtifacts/<test-name>/<invocation-id>/` beside the test assembly. The path
is included in the test's captured output, and files remain available after
failures. Rendered PNGs there are intended for visual inspection.

Tests run sequentially within each assembly. Every UI case gets a fresh STA
thread, a Windows Forms synchronization context, and a real message loop, and
loads its own form and sample. UI tests therefore require Windows and an
interactive desktop, and they open real windows. Wheel and modifier-key tests
use the process keyboard state, and test windows take focus, so keyboard or
mouse input during a run can make them fail. Leave the keyboard and mouse alone
while UI tests run, and rerun a failure before investigating. To run only one
kind, filter by category:

```powershell
dotnet test Mira.slnx -c Release --filter "Category!=UI"
dotnet test Mira.slnx -c Release --filter "Category=UI"
```

Console diagnostics are captured with each test result; they are not pass/fail
reports.

## Benchmarks

Benchmarks are opt-in tests (`Fact(Explicit = true)`) that print timings and
allocations instead of asserting thresholds. Run one by name, with detailed
console output:

```powershell
dotnet test Mira.Tests -c Release --filter FullyQualifiedName~BenchmarkTests.ClippedExclusion --logger "console;verbosity=detailed" -- xUnit.Explicit=only
dotnet test Mira.UiTests -c Release --filter FullyQualifiedName~BenchmarkTests.SelectionRendering --logger "console;verbosity=detailed" -- xUnit.Explicit=only
dotnet test Mira.UiTests -c Release --filter FullyQualifiedName~BenchmarkTests.LongTermRendering --logger "console;verbosity=detailed" -- xUnit.Explicit=only
```

Use Release builds and an otherwise idle machine, and compare runs from the same
machine only. Past results and their measurement conditions are recorded in
[BENCHMARKS.md](BENCHMARKS.md) for judging the performance impact of a change.
