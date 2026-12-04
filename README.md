# Mira

**Multishot Inspection of Resonance and Amplitude**

Mira is an offline waveform analysis application for Windows. Compare
single-shot RMS and coherent amplitude spectra, select a frequency, and inspect
how its phase and complex amplitude change across acquisitions.

## Getting started

Mira requires the .NET 10 Windows Desktop Runtime. Launch `Mira.exe`, then choose
**Open file…**, press **Ctrl+O**, or drop a measurement file (`.bin`) onto the
window. You can use `samples/sample_data.bin` to explore the application.

For building from source, see the [developer guide](docs/DEVELOPMENT.md).

## Inspecting a measurement

1. Open a measurement. Mira initially selects the strongest non-DC RMS component.
2. Click or left-drag in the amplitude spectrum to select a frequency. The
   selection snaps to an available frequency bin. You can also enter a frequency
   in Hz or use Left/Right while the spectrum has focus. Over **Selected f** or
   the spectrum plotting area, each mouse wheel notch changes the selected
   frequency by the same step as an increment or decrement button press.
3. Inspect the phase evolution and complex I/Q plots. Hover over or click a point
   to see its acquisition range, amplitude, phase, I/Q components, elapsed time,
   and recording times.
4. Use **Phase x** to choose **Acquisition index** or **Elapsed time**. Elapsed
   time starts at the first acquisition's recording time; a block uses the mean
   elapsed time of its acquisitions.
5. Choose **Window** (Rectangular, Hann, or Hamming) and **Preprocess** as needed.
   The defaults are Hann and mean removal. Change **Block size** to average
   consecutive complex coefficients; the final partial block is included. Its
   buttons and mouse wheel use progressively larger steps: 1, 2, ..., 9, 10,
   20, ..., 90, 100.
   You can also type an exact block size. **Unwrap phase** displays
   phase continuously where reliable, and **I/Q trajectory** connects the points.
   Press **Ctrl+T** to toggle **I/Q trajectory**.
6. Use the curve checkboxes to show or hide either spectrum. **Log amplitude**
   and **Log frequency** independently switch the scales. Log frequency hides
   0 Hz and its cursor; the selection readout and CSV export still include DC.
7. Hold **Ctrl** and use the mouse wheel to zoom in any plot.
   **Shift+drag** to zoom to an area. The wheel alone
   selects frequencies on the spectrum and leaves the lower plots unchanged.
   Right-drag to pan, and double-click or choose
   **Reset axes** to restore the view. The I/Q axes retain equal scales and
   matching major and minor grid intervals. Faint minor grid lines help read
   values between the labeled major grid lines.
   The complex plane's **Range** button opens **Fixed range**, which fixes both
   I/Q axes to ±R for comparing frequencies on the same scale; while unchecked,
   the input shows the automatic range, and editing its value or unit turns it on.
   **Reset axes** then returns to ±R, and a note inside the plot reports points
   outside the range.

During loading or analysis, **Cancel** or **Escape** requests cancellation.
A failed or canceled operation preserves the previous result.

### Possibly clipped acquisitions

**Exclude possibly clipped** is off by default. A raw ADC value of 0 or 255
flags its entire acquisition as possibly clipped; this is not proof of
saturation. Turn the option on to omit flagged acquisitions from all analysis
results, without reloading or deleting any measurement data. The original
warning remains available so you can compare both settings.

The metadata shows **Total / Flagged / Used**, with a breakdown such as
**Flagged 87 (Lower only: 2 / Upper only: 80 / Both: 5)**. Lower refers to raw
ADC value 0, Upper to 255, and Both means the acquisition contains both values.
These categories count acquisitions, not endpoint samples, and remain unchanged
when exclusion is toggled. Graph colors treat all flagged categories alike.
Used equals Total when exclusion
is off, and Total minus Flagged when it is on. The `1/√N` reference uses Used;
it assumes independent random phases and is neither a noise floor nor a
precision guarantee. When Used is zero, analysis quantities are undefined
(`—`) and no block points or covariance ellipse are drawn.

Block boundaries, acquisition numbers, and recording-time positions stay fixed.
For example, with Block size 100, excluding five of acquisitions 1–100 leaves
that block at 1–100 with 95 used shots; the next block still starts at 101.
Empty blocks have no point and break trajectories and phase unwrapping. The
point readout reports Used when a block has excluded shots and prefixes `Block n:`
when Block size is greater than 1. The overall mean
weights included shots equally, while covariance still weights each nonempty
block mean equally. Different used counts can therefore give block points
different variances.

Exclusion selects the analysis population; it is not noise suppression.
If larger signals are more likely to be flagged, exclusion can bias RMS and
amplitude distributions downward. A lower RMS after exclusion does not show
that instrument noise improved. Compare ON and OFF to assess how much your
conclusion depends on these acquisitions.

## Reading the plots

- **Single-shot RMS** shows the root mean square of the component amplitudes
  across acquisitions. It is not the time-domain RMS voltage of a waveform.
- **Coherent amplitude** shows the amplitude of the complex average: the
  component retained when acquisitions are averaged.
- **Residual** is the coherent amplitude divided by the single-shot RMS amplitude.
- **Phase evolution** shows the selected component's phase for each acquisition
  or block. **Complex plane** shows its real (I) and imaginary (Q) components;
  the arrow represents the overall complex mean.
- Hover over a **Phase evolution** or I/Q point to emphasize the same point and
  up to five preceding and following points in both plots by default (configurable
  in the startup settings below). Other points and I/Q
  trajectories fade while the local points and path are drawn more prominently.
  With block averaging, the neighbors are counted as blocks on either side. The link
  works on either phase horizontal axis; points without elapsed times remain
  omitted from the elapsed-time view. Move away from the points to restore the
  full view. I/Q details appear in the details readout without a tooltip.
- Point colors run from red through orange, yellow, green, and blue to violet
  in acquisition order. Gray crosses indicate low-amplitude or undefined-phase
  points; undefined phases appear at 0°. Unwrapping restarts after these points.

The selection summary includes the period, `T = 1/f`. At 0 Hz it shows
`DC; T = N/A`, since DC has no fundamental period. Voltages, frequencies, and
times use SI prefixes such as mV, µV, kHz, and µs. Frequency entry is always in Hz.

### I/Q distribution shape

The small readout beside the I/Q plot describes the current block distribution.
It uses all finite, nonempty block coefficients in the current analysis
population, including points omitted from drawing and the final partial block.
Each block has equal weight. Weak or undefined
phase does not exclude its I/Q coefficient from these statistics.

| Readout | Meaning |
|---|---|
| SD ratio | Major-axis / minor-axis standard deviation; 1 is circular. This ratio is rotation-invariant. |
| Principal axis | Major-axis direction from I, modulo 180 degrees. Nearly circular distributions show `—`. |
| Corr. ρ(I,Q) | Linear coordinate correlation. It changes with the phase origin or a rotation of the I/Q axes. |
| Blocks | Number of finite block points used. Counts from 2 to 9 add `Few blocks`. |

Enable **Covariance ellipse** in the Complex plane header to overlay a subtle
1σ boundary; it is off by default and independent of **I/Q trajectory**. The
ellipse is centered at the equally weighted block mean. Each semi-axis is one
standard deviation along a principal direction. It is not a confidence region
for the mean, and does not imply 68% coverage in two dimensions. The existing
arrow still represents the overall acquisition-weighted mean, so it can differ
from the ellipse center when blocks have different included acquisition counts.

Undefined quantities show `—`; unresolved minor spread shows an infinite SD
ratio. A constant cloud has no ellipse, and fewer than two blocks cannot define
covariance. Invalid coordinates are omitted and their count is reported.

These are descriptive shape measures, separate from coherent amplitude and
residual. They do not identify a noise source or establish synchronization,
significance, or an anomaly. Results depend on the window, FFT bin and spectral
leakage. Block-size changes re-express the same measurements, rather than adding
independent evidence; blocks can remain correlated through drift or timing.
An elongated cloud near 110 Hz, for example, does not establish a separate
110 Hz noise source.

## Long-term voltage changes

After opening a measurement, choose **Long-term analysis…** to open a separate
window showing **Mean waveform voltage vs elapsed time**. The main plots remain
available. Choosing the button again brings the existing window forward; closing
it does not close the measurement. The window follows successfully loaded files
and the main window's **Exclude possibly clipped** setting.
When flagged acquisitions are included, their orange markers distinguish
**Lower only** (downward triangle), **Upper only** (upward triangle), and
**Both** (diamond). Normal points remain blue circles, and the connecting line
retains its usual blue color. The legend and hover details identify each
category. Exclusion removes flagged points and leaves the existing gaps in the line.

Each point is the arithmetic mean of one acquisition's original calibrated
voltage samples, before FFT preprocessing or windowing. **Remove mean** removes
this baseline from each short waveform before its FFT, but the long-term view
still shows the original mean. Window, selected frequency and Block size do not
affect it.

- **Absolute** (default) shows the original means, with an automatic voltage
  range that reveals small changes around a nonzero baseline.
- **Relative to overall mean** subtracts the equally weighted mean of all finite
  waveform means in the current population. Excluded shots do not contribute;
  included shots without comparable recording times still contribute to this
  reference, although they cannot be plotted. The reference and
  **Total / Flagged / Used** counts appear above the graph.

Elapsed time uses actual recording times relative to the file's first
acquisition, even if that acquisition is excluded. Irregular intervals and
acquisition order are preserved. Missing times, invalid means and excluded
acquisitions break the line; unavailable or decreasing times are reported.
There is no interpolation or assumption of uniform sampling. For large files,
the overview retains up to 4,000 points, including voltage extrema within
acquisition-order groups. **Plottable / Displayed** reports this reduction;
zooming retains that overview, and hover inspects displayed acquisitions.

Hover a point for its original acquisition number, recording time, elapsed time,
mean voltage and clipping flag in the details area. Use **Ctrl+wheel** to zoom,
**Shift+drag** to zoom to an area,
right-drag to pan, and double-click or **Reset axes** to restore the view.

Interpret these values as **mean detected voltage**, not a direct measurement of
CW optical intensity. Detector offset, gain, coupling, received light and
electrical contamination from the laser can all contribute. Averaging over a
finite waveform, such as 100 ms, tends to average out faster components such as
60 Hz or 380 Hz, but residuals depend on the measurement duration, phase and
signal shape. Recording times are software timestamps, not necessarily precise
hardware trigger times, and records need not represent consecutive triggers.
This view helps explore slow drift and transient anomalies; it does not establish
periodicity or identify a noise source from irregular acquisition intervals.

## Time-domain analysis

Choose **Time-domain analysis…** to plot the equal-weight mean of the used
acquisitions on the record time axis. Each acquisition receives the window's
own **Preprocess** correction before averaging; no window function is applied.
The window follows the main window's loaded file and clipped exclusion setting.
Its Preprocess selection starts from the main window's selection when opened,
then remains independent. Components not phase-locked to the acquisition start
average toward zero.
Use **Ctrl+wheel** to zoom or **Shift+drag** to zoom to an area.

Overlay blocks by entering a list such as `1, 5, 10-12` in **Blocks** (up to
20 distinct blocks), then pressing Enter or leaving the box. Block numbering
follows the main window's **Block size**; size 1 shows individual shots.
**Ctrl+click** a Phase evolution or Complex plane point to toggle its block;
a plain click still only inspects. Overlay colors match acquisition order in
the main plots. Uncheck **Mean** to hide the whole-file mean. Changing Block
size or loading another file clears the selection; exclusion and Preprocess
changes keep the selection and recompute its waveforms.
**Clear** removes all block overlays.
Adding or removing blocks, or toggling **Mean**, rescales the plot automatically
unless you have zoomed or panned; **Reset axes** or a double-click restores automatic scaling.

## Exporting CSV

Choose **Export CSV ▾**, then select the data to save:

- **Selected frequency details…** (**Ctrl+S**) saves the selected frequency's acquisition
  ranges, recording times, I/Q components, amplitudes, phases, reliability, and
  elapsed times for every block. Phase values follow the current unwrap setting.
  Undefined phases and unavailable elapsed times are left empty.
- **Frequency spectra (RMS + coherent)…** (**Ctrl+Shift+S**) saves `frequency_hz`,
  `single_shot_rms_v`, and `coherent_amplitude_v` for every frequency bin,
  including DC. Both spectra are saved regardless of curve visibility, log
  scales, or zoom. Block size does not affect this export.

The shortcuts open the corresponding save dialog directly, without opening the
export menu. Export is available once analysis and frequency selection are ready.
Both exports follow the current exclusion setting. Selected-frequency rows keep
their original acquisition ranges and omit empty blocks. When all acquisitions
are excluded, spectral amplitude fields are empty and the details CSV contains
only its header. CSV column layouts are unchanged.

Choose a destination in the save dialog. The suggested filename identifies
the selected frequency or ends in `_spectra.csv`. Each file contains only the
chosen data type. Values use base units (V, Hz, and s) and decimal points,
regardless of display prefixes or regional settings.

## Measurement notes

Files are opened read-only, and CSV export cannot overwrite the source
measurement. Invalid or incomplete files are rejected. Measurements requiring
more than 1 GiB of analysis memory must be split before opening. Mira analyzes
one file at a time.

Recording times may differ from hardware trigger timestamps. Blocks with missing
or incompatible recording times are omitted from the elapsed-time view and
reported in the plot title; acquisition-index plotting remains available.
Nonmonotonic recording times can produce negative elapsed times.

Components between frequency bins are affected by spectral leakage and window
choice. Acquisition indices do not imply consecutive external trigger events,
and equal frequencies alone do not establish phase synchronization between files.

## Customizing plot colors

Place an optional UTF-8 `Mira.settings.json` beside `Mira.exe`. Mira reads it once
at startup; restart the application after editing it. A UTF-8 BOM, comments, and
trailing commas are allowed. No settings file is written by Mira.

This example lists every setting and its default color or count:

```jsonc
{
  "colors": {
    "singleShotRms":     "#1F7EAA",  // spectrum RMS curve and its checkbox text; also the phase/I-Q series key color
    "coherentAmplitude": "#DC7E2F",  // spectrum coherent curve and its checkbox text; also the time-domain mean waveform
    "longTermMean":      "#1F7EAA",  // long-term mean voltage line and normal markers
    "clippedMarker":     "#D25B1C",  // long-term Lower/Upper/Both clipped markers
    "selectionCursor":   "#CB662A",  // spectrum frequency cursor
    "meanVector":        "#162E41",  // I/Q overall mean arrow
    "covarianceEllipse": "#596876",  // 1σ ellipse stroke (its white backing halo is not configurable)
    "hoverRing":         "#233140",  // ring around the inspected point
    "weakPoint":         "#808080",  // crosses for low-amplitude / undefined-phase points
    "majorGrid":         "#E1E8EF",
    "minorGrid":         "#F2F5F8",
    "axisBorder":        "#ADBAC5",  // plot frame and the I/Q origin circle
    "orderGradient": ["#DB1616", "#E67E17", "#CCBD14", "#11A81D", "#1646D9", "#8B14C7"]
  },
  "hoverNeighbors": 5
}
```

Omit any setting to keep its default. Colors must be exactly `#RRGGBB` (hex digits
are case-insensitive), without spaces, alpha, or color names. `hoverNeighbors`
is an integer from 0 to 100: zero emphasizes only the inspected block. Gradient
stops must contain at least two valid colors; they are evenly spaced and
interpolated in HSV along the shorter hue arc. The example gradient approximates
the built-in palette; omit `orderGradient` to retain the exact original palette.

An invalid value or `null` falls back to that entry's default. If any gradient
stop is invalid, the entire gradient uses the built-in palette. A wrong JSON
type (such as a numeric color or a quoted neighbor count), malformed JSON, or an
unreadable file makes Mira ignore the whole file. Unknown keys are ignored;
setting names are case-sensitive, and duplicate keys use the last value.
Missing files use all defaults. Nothing is reported for invalid settings.
