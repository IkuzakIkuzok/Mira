# Decisions for 20261203-plot-settings

Intended destination: `.agents/tasks/20261203-plot-settings/decisions.md`.
The sandbox denies writes to `.agents`; this root copy preserves the required record.

- [Codex] Kept the original default HSV generation formula and rounding, with the color table and legend blend owned by each immutable palette.
- [Codex] Used double-precision RGB-to-HSV conversion and a shared HSV-to-RGB helper for custom gradients.
- [Codex] Used source-generated PlotSettingsFile and ColorsFile DTO metadata with camelCase naming and strict numeric conversion.
- [Codex] Validated color strings using exact length and ASCII hex digits before conversion.
- [Codex] Preserved the existing per-frame pen and brush allocation pattern, replacing only their color sources.
- [Codex] Added independent xUnit settings, palette, and STA rendering/form scenarios using existing test artifact and UI-thread helpers.
- [Claude] Restored the UTF-8 BOM that the implementation dropped from PlotView.cs (unrequested encoding change).
- [Claude] Renamed OrderPalette instance fields to _colors/_legendBlend to match the repository field naming.
