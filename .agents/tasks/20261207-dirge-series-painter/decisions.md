# Decisions

- [Codex] Added a standalone `SeriesPainterTests.cs` using the existing UI thread helper, to keep the regression focused.
- [Codex] Disabled legends in the test, so the color assertions detect plotted data rather than legend swatches.
- [Codex] Preserved the field order of `SeriesPainter` (no change needed).
- [Claude] A2 calls `OnPaint` directly instead of `DrawToBitmap`: with `_graphics` disposed, the `DrawToBitmap` version hung instead of failing, because the exception is raised inside the window procedure. Spec A2 updated with the human's go-ahead.
