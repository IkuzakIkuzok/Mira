# Mira benchmark records

Past measurements, kept for judging the performance impact of later changes.
See the [developer guide](DEVELOPMENT.md#benchmarks) for how to run the
benchmarks. When recording new results, add an entry rather than overwriting
older ones, and include:

- the date and the commit hash measured (`git rev-parse --short HEAD`), marked
  as modified if the working tree had uncommitted changes (`git describe
  --always --dirty`); for a before/after comparison, both commits
- the conditions needed to reproduce the result: data size, iterations and
  warm-up, and what the timings include or exclude

## 2026-12-02 — commit `02f6cc9` (first-commit baseline)

Measured at `git describe --always --dirty` = `02f6cc9`, a clean working tree.

**Environment.** The machine was an Intel Core i7-8700 (6 cores, 12 threads)
running Windows 11 Pro 10.0.26300. The code was built in Release with .NET SDK
11.0.100 for the projects' `net10.0` targets. Each benchmark ran three times as
separate `dotnet test` invocations with the commands in the developer guide.
Iterations and warm-up are as coded in each benchmark:

| Benchmark | Warm-up calls | Measured calls | Allocation counter |
|---|---:|---:|---|
| Clipping exclusion | 3 | 8 (FFT), 20 (aggregation), 100 (selection) | all managed threads |
| Selection rendering | 5 | 30 (selection + UI), 8 (paint) | calling thread |
| Long-term means | 3 | 15 | calling thread |

In the tables, each time is the median of the three runs' medians, with the
range across runs in brackets. Allocation is per call and was stable across
runs unless a range is shown. Run-to-run spread reached about 15% for the FFT
and up to 2× for sub-millisecond UI operations, so compare against a range,
not a single value.

### Clipping exclusion

The supplied sample was used: 1,000 acquisitions × 2,499 samples, none flagged.

| Operation | Median time [range] | Allocation per call |
|---|---:|---:|
| Full FFT and aggregation | 76.07 ms [67.17–76.67] | 20.61–20.65 MB |
| Exclusion ON, cached FFT aggregation | 31.36 ms [30.94–38.83] | 40,328 B |
| Exclusion OFF, cached FFT aggregation | 32.31 ms [32.25–41.51] | 40,328 B |
| Frequency selection OFF, block size 1 | 0.238 ms [0.234–0.328] | 136,176 B |
| Frequency selection ON, block size 1 | 0.230 ms [0.226–0.425] | 136,176 B |
| Frequency selection ON, block size 100 | 0.068 ms [0.068–0.114] | 1,536 B |

### Selection rendering

The data was synthetic selections with missing times and weak points. Rows use
the acquisition-index phase axis; painting is the case without the I/Q
trajectory.

| Blocks | New selection + UI | Same selection + UI | Paint both plots |
|---|---:|---:|---:|
| 1,000 | 0.336 ms [0.324–0.463], 89,144 B | 0.108 ms [0.106–0.113], 2,128 B | 8.17 ms [8.16–9.25], 20,672 B |
| 10,000 | 0.763 ms [0.728–0.775], ~329.5 kB | 0.137 ms [0.136–0.148], ~2.3 kB | 20.51 ms [18.98–22.21], ~20 kB |
| 100,000 | 2.833 ms [2.822–3.600], 329,168 B | 0.062 ms [0.059–0.137], 2,128 B | 18.72 ms [18.67–19.26], 19,824 B |

The other cases were recorded in the first run only:

- **Trajectory shown:** painting took 13.3 ms (1,000 blocks), 36.9 ms (10,000),
  and 60.8 ms (100,000).
- **Elapsed-time axis:** results were within the same ranges as the
  acquisition-index axis, except painting with the trajectory, which matched
  the trajectory figures above.

### Long-term means

The sources were the supplied sample, and a synthetic source of 100,000
acquisitions × 2 samples with 5,000 flagged acquisitions, irregular times, and
a voltage spike. The overview displays 1,000 and 3,156 points respectively.

| Operation | Sample: 1,000 × 2,499 | Synthetic: 100,000 × 2 |
|---|---:|---:|
| Initial raw means | 18.12 ms [18.11–18.77], 8,048 B | 1.27 ms [1.23–1.62], ~800 kB |
| Cached mean access | <0.001 ms, 0 B | <0.001 ms, 0 B |
| Population + display preparation, exclusion OFF | 0.220 ms [0.216–0.223], 164,402 B | 5.16 ms [4.96–10.51], ~3.64 MB |
| Population + display preparation, exclusion ON | 0.228 ms [0.225–0.259], 164,400 B | 5.64 ms [3.56–5.92], ~3.46 MB |
| Apply prepared data to UI | 0.102 ms [0.058–0.196], 1,848 B | 0.116 ms [0.067–0.141], 2,256–2,496 B |
| Switch Absolute / Relative | 0.801 ms [0.515–1.375], 2,510 B | 0.846 ms [0.533–1.436], 2,918–3,158 B |
| Paint chart | 11.03 ms [10.93–12.38], 12,240 B | 17.96 ms [17.92–18.95], ~11.4 kB |

Compared with the undated records below, the synthetic population times differ
by up to 2× in both directions between runs, so they are not evidence of a
change. Painting the long-term chart and the selection plots is the most stable
measurement.

The entries below predate version control and have no commit hash. Treat them
as approximate references for the code of their date.

The measurements below are local observations on the development machine, taken
in Release builds after warm-up. They are not timing thresholds or end-to-end
latency claims. Unless noted otherwise, they exclude file loading, task
scheduling, and painting.

## Selection rendering

This benchmark uses synthetic selections of 1,000, 10,000, and 100,000 blocks,
with missing times and weak points. It measures three things:

- preparing the display for a new selection, plus applying it to the UI
- applying the same selection again
- painting the two plots, measured separately from preparation

Preparation is invoked synchronously; the application normally runs it on the
selection worker. Timings exclude block calculation and the selection timer.

The following medians were measured for the acquisition-index phase axis before
and after adding covariance (2026-11-25):

| Blocks | New-selection preparation + UI before | After | Additional allocation |
|---|---:|---:|---:|
| 1,000 | 0.209 ms | 0.295 ms | 6,840 B |
| 10,000 | 0.402 ms | 0.617 ms | 6,830 B |
| 100,000 | 0.665 ms | 2.322 ms | 6,832 B |

Applying an already cached selection took about 0.06–0.15 ms.

## Clipping exclusion

The benchmark runs on the supplied sample: 1,000 acquisitions of 2,499 samples,
none of them flagged. Allocations use `GC.GetTotalAllocatedBytes` across all
managed threads, including FFT workers. Timings also exclude the selection timer.

| Operation | Median time | Managed allocation per call |
|---|---:|---:|
| Full FFT and aggregation | 66.968 ms | 20,608,369 B |
| Exclusion ON, cached FFT aggregation | 30.887 ms | 40,328 B |
| Exclusion OFF, cached FFT aggregation | 32.499 ms | 40,328 B |
| Frequency selection OFF, block size 1 | 0.135 ms | 136,168 B |
| Frequency selection ON, block size 1 | 0.139 ms | 136,168 B |
| Frequency selection ON, block size 100 | 0.079 ms | 1,528 B |

Because the sample has no flagged acquisitions, ON and OFF use the same
population. Flagged-data behavior is covered by the tests. On a 12-acquisition
UI fixture, about 80–110 ms passed from a checkbox change to a completed
selection. That figure includes the timer, painting, and polling.

## Long-term means

The benchmark uses the supplied sample and a synthetic source of 100,000
acquisitions × 2 samples. The synthetic source has 5,000 flagged acquisitions,
irregular times, and a voltage spike.

- Work is invoked synchronously, so allocation measured with
  `GC.GetAllocatedBytesForCurrentThread` excludes scheduling.
- Initial-mean timings exclude creating source metadata.
- Painting is measured separately.

The following medians were taken over 15 iterations, before flagged-marker
overlays were added:

| Operation | Sample: 1,000 × 2,499 samples | Synthetic: 100,000 × 2 samples |
|---|---:|---:|
| Initial raw means | 18.081 ms / 8,048 B | 1.132 ms / 800,072 B |
| Cached mean access | <0.001 ms / 0 B | <0.001 ms / 0 B |
| Population + display preparation, exclusion OFF | 0.145 ms / 164,288 B | 8.868 ms / 3,620,820 B |
| Population + display preparation, exclusion ON | 0.176 ms / 164,288 B | 3.024 ms / 3,460,798 B |
| Apply prepared data to UI | 0.056 ms / 1,528 B | 0.063 ms / 1,744 B |
| Switch Absolute / Relative | 0.380 ms / 1,982 B | 0.958 ms / 2,054 B |
| Paint chart | 10.952 ms / 12,240 B | 17.688 ms / 10,445 B |

## Analysis-method refactoring (2026-12-02)

A temporary probe, which is not part of the repository, checked the refactored
Core assemblies against the previous ones.

- Binary snapshots of coefficients, spectra, selections, and covariance readouts
  for 210 deterministic inputs matched exactly.
- Each set of inputs covered every window and preprocessing mode, clipping
  populations, partial blocks, missing times, and extreme covariance clouds.

The timings below were measured with tiered compilation disabled, alternating
the two versions, as medians of 40 calls after 10 warm-up calls:

| Operation | Before | After | Managed allocation per call |
|---|---:|---:|---:|
| Covariance, 100,000 blocks | 2.364 ms | 1.990 ms | 672 B in both |
| Selection, 1,000 blocks | 0.141 ms | 0.146 ms | 136,168 B in both |
| FFT, 1,000 acquisitions × 128 samples | 3.139 ms | 3.153 ms | About 1.11 MB in both |

FFT allocation includes all worker threads and varies with scheduling. The other
measurements use the calling thread.
