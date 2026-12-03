# Plot colors and hover neighborhood from a startup JSON file

- Status: Approved
- Task ID: 20261203-plot-settings
- Branch: agents/plot-settings

---

## 1. Objective

Plot colors and the number of hover-emphasized neighbors are hardcoded. Let users customize them by placing
an optional JSON file beside `Mira.exe`, read once at startup. Without the file, or for any entry that is
missing or invalid, Mira behaves exactly as it does today. No runtime editing, no warnings.

## 2. Requirements

- R1: At startup Mira reads `Mira.settings.json` from the executable's directory (`AppContext.BaseDirectory`)
  if it exists, and applies it to every plot for the rest of the process lifetime.
- R2: The file can set each plot color listed in 3.4 and the hover neighbor count. In a file that deserializes
  successfully, each entry is independent: a valid entry applies even when other entries are missing or have
  invalid values.
- R3: Problems never prevent startup and never show a message. Two levels (3.4):
  - Whole file → all defaults: missing or unreadable file, malformed JSON, or a JSON **type** mismatch
    (e.g. a number where a color string is expected).
  - Single entry → that entry's default: a missing entry, `null`, or a correctly typed but invalid **value**
    (bad color string, out-of-range count, too few gradient stops). Unknown keys are ignored.
- R4: With no file (or an empty object `{}`), rendering and hover behavior are identical to the current code
  (all defaults equal the current hardcoded values; the default order palette is generated exactly as today).
- R5: The acquisition-order gradient can be given as a list of two or more colors, interpolated as in 3.5.
- R6: The hover neighbor count `N` (0–100) controls how many original blocks on each side of the inspected
  block are emphasized in both the phase and I/Q plots; the trajectory checkbox tooltip states the
  configured number.
- R7: README and docs/DEVELOPMENT.md are updated as described in "Documentation" at the end of this spec.

## 3. Design

> Everything in this section is **Fixed**. Neither Codex nor Claude changes it without human approval.
> Rule of thumb: **every externally observable decision** is made here.

### 3.1 Public API

All new types are `internal` (the UI test assembly already has `InternalsVisibleTo`).

```csharp
namespace Mira.Controls;

// Was a static class; becomes an immutable instance type. Behavior of GetColor/CreateLegendBrush is unchanged.
internal sealed class OrderPalette
{
    // The current hardcoded HSV-stop gradient, generated exactly as today.
    internal static OrderPalette Default { get; }
    // Builds a gradient through evenly spaced color stops (3.5). Throws ArgumentNullException for null,
    // ArgumentException for fewer than 2 stops. Alpha of the stops is ignored (result colors are opaque).
    internal static OrderPalette FromColors(IReadOnlyList<Color> stops);
    public Color GetColor(double order);                               // same contract as today
    public LinearGradientBrush CreateLegendBrush(RectangleF bounds);   // same contract as today
}

// Colors that PlotView draws independently of its series.
internal sealed record PlotStyle(
    Color SelectionCursor, Color MeanVector, Color CovarianceEllipse, Color HoverRing,
    Color WeakPoint, Color MajorGrid, Color MinorGrid, Color AxisBorder, OrderPalette OrderPalette)
{
    internal static PlotStyle Default { get; }   // current hardcoded values, OrderPalette.Default
}

internal sealed class PlotView : Control
{
    // New. Non-null; setting null throws ArgumentNullException. Caller invalidates after changing it
    // (same convention as other visual properties).
    internal PlotStyle Style { get; set; } = PlotStyle.Default;
}
```

```csharp
namespace Mira;

internal sealed record PlotSettings(
    Color SingleShotRms, Color CoherentAmplitude, Color LongTermMean, Color ClippedMarker,
    PlotStyle Style, int HoverNeighbors)
{
    internal const string FileName = "Mira.settings.json";
    internal const int DefaultHoverNeighbors = 5;
    internal const int MaxHoverNeighbors = 100;
    internal static PlotSettings Default { get; }

    // Reads and parses the file. Never throws for a missing, unreadable (IOException,
    // UnauthorizedAccessException) or invalid file; returns Default or a partially applied result.
    // ArgumentNullException for a null path.
    internal static PlotSettings Load(string path);

    // Parses JSON text with the rules in 3.4. Never throws for invalid content.
    // ArgumentNullException for null.
    internal static PlotSettings Parse(string json);
}

public sealed class MainForm : Form
{
    public MainForm(string? initialPath = null);                       // unchanged; uses PlotSettings.Default
    internal MainForm(string? initialPath, PlotSettings settings);     // new; ArgumentNullException for null settings
}

internal sealed class LongTermAnalysisForm : Form
{
    internal LongTermAnalysisForm();                                    // unchanged; uses PlotSettings.Default
    internal LongTermAnalysisForm(PlotSettings settings);               // new; ArgumentNullException for null
}

internal sealed class LongTermPlotData
{
    internal LongTermPlotData(LongTermAnalysis analysis, CancellationToken cancellationToken = default); // unchanged; default clipped color
    internal LongTermPlotData(LongTermAnalysis analysis, Color clippedMarkerColor,
        CancellationToken cancellationToken = default);                 // new; overlays use this color
}
```

`Program.Main` calls `PlotSettings.Load(Path.Combine(AppContext.BaseDirectory, PlotSettings.FileName))`
and passes the result to `new MainForm(path, settings)`. `MainForm` passes the same `settings` instance to the
`LongTermAnalysisForm` it creates.

### 3.2 Behavioral contract

- Exceptions: only the argument-null cases listed in 3.1, plus `ArgumentException` from
  `OrderPalette.FromColors` for fewer than 2 stops. `Load`/`Parse` never throw for file or content problems.
- Null / empty: an empty file, whitespace, or `{}` yields `PlotSettings.Default`.
- Thread safety: `PlotSettings`, `PlotStyle` and `OrderPalette` are immutable and safe to share across
  threads. `Load` runs synchronously on the startup thread before any form is created.
- Ownership / lifetime: settings are read once; the file is not watched or re-read. No file handle is kept open.
  The brush returned by `CreateLegendBrush` is owned by the caller (unchanged).
- Persistence: Mira never writes the file.

### 3.3 Structure

- `Mira/Controls/OrderPalette.cs` (modified), `Mira/Controls/PlotStyle.cs` (new),
  `Mira/Controls/PlotView.cs` (uses `Style` instead of hardcoded colors and the static palette).
- `Mira/PlotSettings.cs` (new, JSON parsing, namespace `Mira`).
- `Mira/Program.cs`, `Mira/MainForm.cs`, `Mira/LongTermAnalysisForm.cs`, `Mira/LongTermPlotData.cs`: take colors
  and the neighbor count from `PlotSettings` instead of constants. Every `PlotView` in both forms gets
  `Style = settings.Style`.
- `MainForm.NeighborhoodBlocks` constant is replaced by `settings.HoverNeighbors` (both in `PlotNeighborhood`
  and the trajectory tooltip).

### 3.4 File format

UTF-8 (BOM optional). Deserialized with the `System.Text.Json` **source generator**: internal DTO types
(implementation freedom for their names) registered on an internal `JsonSerializerContext`, with
`ReadCommentHandling = Skip`, `AllowTrailingCommas = true`, case-sensitive property names
(`PropertyNameCaseInsensitive = false`), default (strict) number handling, and unknown members ignored. DTO
property types are fixed as follows, because they decide what is a type error:

```csharp
// root:   PlotSettingsFile { ColorsFile? Colors; int? HoverNeighbors }       JSON names: "colors", "hoverNeighbors"
// colors: ColorsFile { string? SingleShotRms; ...; string?[]? OrderGradient } JSON names: camelCase as below
```

After deserialization, `PlotSettings` validates each value and maps it to the result (default where invalid).
Example with every key and its default value:

```jsonc
{
  "colors": {
    "singleShotRms":     "#1F7EAA",  // spectrum RMS curve and its checkbox text; also the phase/I-Q series key color
    "coherentAmplitude": "#DC7E2F",  // spectrum coherent curve and its checkbox text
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

Rules. A **whole-file** failure is any `JsonException` from deserialization (or an unreadable file); the result
is then `PlotSettings.Default`. Otherwise each entry is validated independently and nothing is reported.

| Element | Valid | Type error → whole file default | Value error / `null` / absent → entry default |
|---|---|---|---|
| Root | JSON object | Malformed JSON, empty/whitespace text, array/number/string root | Root `null` literal → all defaults |
| `colors` | JSON object | Any non-object, non-null value | `null` or absent → all color defaults; `hoverNeighbors` still applies |
| Single color | String matching `^#[0-9A-Fa-f]{6}$` exactly (no whitespace, no alpha, no names) | Number, boolean, array, object | Any other string, or `null` → that color's default |
| `orderGradient` | Array of ≥ 2 elements, every element a valid single color | Non-array (e.g. a string), or an element that is a number/boolean/array/object | Fewer than 2 elements, or any element `null` or an invalid string → `OrderPalette.Default` as a whole |
| `hoverNeighbors` | Integer 0 ≤ N ≤ 100 | Anything the strict `int?` converter rejects: `2.5`, `5.0`, `"5"`, `true`, values outside `Int32` | `null`, or an integer outside 0–100 → 5 |
| Unknown keys (anywhere) | — | — | Ignored |
| Duplicate keys | — | — | The last occurrence wins (System.Text.Json default) |

Whether a particular literal such as `5.0` or `3e0` counts as a type error is decided by the System.Text.Json
strict `Int32` converter; tests assert only the cases listed in 7.

Absent `orderGradient` (or invalid) must yield the exact current palette, not an approximation from the stop
list above. The stop list in the example only approximates the default.

### 3.5 Order gradient interpolation (`OrderPalette.FromColors`)

- Stop `i` of `n` sits at normalized order `i / (n − 1)`. The palette is a 256-entry table, as today, and
  `GetColor` picks the nearest entry, as today. Entry 0 equals the first stop and entry 255 the last (exact RGB).
- Each stop is converted to HSV (hue 0–360°, saturation and value 0–1). Between two adjacent stops, saturation
  and value are interpolated linearly, and hue along the **shorter arc** (a difference of exactly 180° goes in
  the increasing-hue direction).
- If exactly one of the two stops is achromatic (saturation 0, including black/white/gray), its hue is taken
  as the other stop's hue for that segment. If both are, hue is irrelevant.
- The legend brush uses the same table (as today).

### 3.6 Hover neighborhood

- `N = settings.HoverNeighbors`. The emphasized set is the inspected block and up to `N` original blocks on each
  side, by original block index, with the existing elapsed-time filtering. `N = 0` emphasizes the inspected
  block alone (other points still fade).
- Trajectory tooltip text: `... emphasize it and up to {N} preceding and following points ...` with the
  configured `N` (same sentence as today otherwise).

## 4. Constraints

- Compatibility: no breaking change to `public` API. `MainForm(string?)` keeps working. Target framework unchanged.
- Dependencies: no new NuGet packages. Use in-box `System.Text.Json` with the **source-generated**
  `JsonSerializerContext` only: the app is published with `PublishAot`, so reflection-based serialization
  (`JsonSerializer` overloads without `JsonTypeInfo`/context) is forbidden and no new trim/AOT warnings may appear.
- Do not modify: `Mira.Core` (anything), CSV export, UI chrome colors (form/label backgrounds, text colors,
  `SecondaryTextColor` tick/legend text, `PlotView` background and fore colors, `IqStatisticsView` colors),
  the covariance halo (`Color.White`), the focused-marker halo (`BackColor`).
- Conventions: follow `.editorconfig`; match existing style (`this.` qualification, XML `<summary>` comments on
  new types and non-trivial members, one-line remarks for contracts). Build with `-warnaserror`.
- Design rules (from docs/DEVELOPMENT.md):
  - Layer dependencies: `Mira.Controls` must not depend on the `Mira` namespace (forms, `PlotSettings`).
    `PlotView` and `OrderPalette` see only `PlotStyle`/`OrderPalette`. `Formatting` must not depend on `Controls`.
  - A lower layer never holds the policy of a higher one: file location and JSON parsing live only in
    `PlotSettings` (app layer); controls receive plain values.
  - Acquisition identity: hover neighbors are counted by original block index, including blocks omitted by
    display decimation; excluded/empty blocks leave gaps (keep the existing `PlotNeighborhood` logic, only the
    constant changes).
  - Display caches and published results are immutable; settings objects are immutable too.
  - `PlotView` is used on the UI thread only.
- Tests: follow the existing `Mira.UiTests` conventions (how cases are registered, `Category` traits,
  `UiThread`, `TestArtifacts` paths for any written files). Existing tests must keep passing unchanged, except
  call sites that must change because `OrderPalette` is no longer static.

## 5. Non-goals

- Runtime editing, a settings UI, file watching/reload, or writing a settings file.
- Reading from `%APPDATA%` or any location other than `AppContext.BaseDirectory`; command-line options.
- Warnings, logging or message boxes for invalid settings.
- Customizing UI chrome colors, fonts, line widths, marker sizes, dash styles, or other numbers (log floor,
  decimation limits, etc.).
- Changing the default appearance or the default palette algorithm.
- Refactoring `PlotView` beyond replacing color sources; renaming existing members.

## 6. Implementation freedom

> Anything not externally observable belongs here by default. Record each decision as one line in decisions.md.

- Splitting and naming of private / internal helpers (e.g. HSV conversion, color-string parsing).
- How `OrderPalette.Default` keeps the current generation code (keep it bit-identical).
- How `PlotView` caches pens/brushes, as long as per-frame allocation behavior is not worse than today
  (existing allocation assertions must still pass).
- Test helper structure and the exact non-default colors used in tests.

## 7. Acceptance criteria

> Define test cases **before implementation**. Codex implements these as tests.
> Each case must fail if the behavior it covers breaks.

| ID | Condition / input | Expected result | Requirement | Verification |
|----|-------------------|-----------------|-------------|--------------|
| A1 | `PlotSettings.Default` | Every color equals the hex in 3.4, `HoverNeighbors == 5`, `Style.OrderPalette` is `OrderPalette.Default` | R4 | Automated |
| A2 | `OrderPalette.Default.GetColor(x)` for x = 0, 1/255, …, 1 | Equals the colors produced by the current algorithm (assert against a few known values: `GetColor(0) == #DB1616`, `GetColor(1) == #8B14C7`, plus a mid value computed by the original formula in the test) | R4 | Automated |
| A3 | `Load` with a nonexistent path; with a file locked by `FileShare.None`; `Parse("")`, `Parse("   ")`, `Parse("{}")`, `Parse("null")`, `Parse("[1]")`, `Parse("{ not json")` | Each equals `PlotSettings.Default` (compare all fields) and does not throw | R3 | Automated |
| A4 | `Load` of a file (written under `TestArtifacts`, UTF-8 with BOM) containing every key with non-default values, comments and a trailing comma | Every field equals the file's values; palette entry 0 / 255 equal the first / last stop | R1, R2 | Automated |
| A5 | `Parse` with only `colors.coherentAmplitude` set | That color changes; all other fields equal defaults | R2 | Automated |
| A6 | Invalid color **values** for one key each: `"#12345"`, `"#1234567"`, `"red"`, `"#GGGGGG"`, `"#1F7EAA80"`, `" #1F7EAA"`, `""`, `null`, while another key in the same file is valid | The invalid key is its default; the valid key is applied | R2, R3 | Automated |
| A6b | Color **type** errors: `123`, `true`, `[]`, `{}` for one key, while another key and `hoverNeighbors` are valid | Whole result equals `PlotSettings.Default` | R3 | Automated |
| A7 | Case: `"SingleShotRms"` (wrong case) and an unknown key `"foo"` next to a valid key | Wrong-case and unknown keys ignored (default); valid key applied | R3 | Automated |
| A8 | `hoverNeighbors` = `0`, `100` | Applied | R6 | Automated |
| A9 | `hoverNeighbors` = `-1`, `101`, `null`, while a color is valid | `HoverNeighbors == 5`; the color is applied | R3 | Automated |
| A9b | `hoverNeighbors` = `2.5`, `"5"`, `true`, `3000000000`, while a color is valid | Whole result equals `PlotSettings.Default` | R3 | Automated |
| A10 | `orderGradient` = `[]`, `["#FF0000"]`, `["#FF0000", "bad"]`, `["#FF0000", null]`, while another color is valid | `OrderPalette.Default`; the other color is applied | R3, R5 | Automated |
| A10b | `orderGradient` = `"#FF0000"`, `["#FF0000", 5]` | Whole result equals `PlotSettings.Default` | R3 | Automated |
| A11 | `"colors": null` with `"hoverNeighbors": 7`; and `"colors": 5` with `"hoverNeighbors": 7` | First: all colors default, `HoverNeighbors == 7`. Second: whole result equals `PlotSettings.Default` | R2, R3 | Automated |
| A12 | Duplicate key `singleShotRms` given twice | Last value wins | 3.4 | Automated |
| A13 | `FromColors([#FF0000, #FF00FF])`, `GetColor(0.5)` | Hue on the shorter arc (≈330°): R = 255, G = 0, 0 < B < 255 (not a green hue) | R5 | Automated |
| A14 | `FromColors([#808080, #FF0000])`, `GetColor(0.5)` | Hue 0 is used: G == B and R > G | R5 | Automated |
| A15 | `FromColors` with the 6 stops in 3.4 vs `OrderPalette.Default` | Every one of the 256 entries is within ±4 per channel | R5 | Automated |
| A16 | `FromColors(null)`, `FromColors([#FF0000])`; `PlotView.Style = null`; `new MainForm(null, null!)`; `new LongTermAnalysisForm(null!)`; `PlotSettings.Parse(null!)`; `PlotSettings.Load(null!)` | `ArgumentNullException` / `ArgumentException` as in 3.2 | 3.2 | Automated |
| A17 | For each `PlotStyle` color (cursor, mean vector, covariance ellipse, hover ring, weak point, major grid, minor grid, axis border) and for the order palette: render a `PlotView` to a bitmap containing that element with `PlotStyle.Default`, then with a style differing only in that one member | The two bitmaps differ (fails if the member is ignored) | R2 | Automated |
| A18 | `MainForm(null, settings)` with non-default colors | Spectrum RMS/coherent series colors and their checkbox `ForeColor` equal the settings; `_spectrum`, `_phase`, `_iq` have `Style` equal to `settings.Style` | R1, R2 | Automated |
| A19 | `LongTermAnalysisForm(settings)` with data loaded including clipped acquisitions; and the form opened from `MainForm(null, settings)` | Mean series color = `LongTermMean`; every clipped overlay color = `ClippedMarker`; plot `Style` = `settings.Style`; the form opened by MainForm receives the same settings | R1, R2 | Automated |
| A20 | Sample loaded, block size producing ≥ 12 blocks, hover a middle point with `HoverNeighbors = 2` and with `0` | Neighborhood in both plots is exactly the inspected block ± 2 (resp. only the inspected block), by original block index | R6 | Automated |
| A21 | `MainForm(null, settings)` with `HoverNeighbors = 7` | Trajectory tooltip contains `up to 7 preceding and following points` | R6 | Automated |
| A22 | Existing test suite (incl. `TrajectoryHoverTests` with ± 5, rendering allocation assertions) | Passes unchanged with defaults | R4 | Automated |
| A23 | Build Release, copy a `Mira.settings.json` with a vivid `coherentAmplitude`, `orderGradient` of 2 colors, and `hoverNeighbors: 1` beside `Mira.exe`; launch with the sample; hover I/Q points; then delete the file and relaunch | Custom colors and 1-neighbor emphasis appear; without the file the app looks as before | R1, R4 | Manual: steps as described |

## 8. Validation

```sh
dotnet build Mira.slnx -c Release -warnaserror
dotnet test Mira.slnx -c Release
```

## 9. Open questions

- (none)

## Documentation

README: add a "Customizing plot colors" section (file name and location, the example in 3.4, the validation
rules in plain words: an invalid value falls back to that entry's default, a wrong JSON type or malformed
file makes Mira ignore the whole file, unknown keys are ignored, nothing is reported, read only at startup), and change
"up to five preceding and following points" to say five is the default and configurable.
docs/DEVELOPMENT.md: in the `Mira` project layout bullet, mention `PlotSettings` (startup JSON) and that
controls receive `PlotStyle` values rather than reading settings.
