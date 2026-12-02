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
