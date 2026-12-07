# Generate SeriesPainter disposal with Dirge

- Status: Approved
- Task ID: 20261207-dirge-series-painter
- Branch: agents/dirge-series-painter

---

## 1. Objective

`PlotView.SeriesPainter` hand-writes a `Dispose()` that only disposes the three drawing resources it creates. `Mira.Core`
already uses the Dirge source generator (`[AutoDispose]` on `WaveformsReader`) for this kind of class. Use Dirge in
`Mira` as well, so the painter's disposal is generated from its fields instead of being maintained by hand. Drawing is
unchanged.

## 2. Requirements

- R1: `SeriesPainter` disposes exactly the resources it creates (`_pen`, `_markerBrush`, `_weakPen`) through Dirge's
  generated implementation; it has no hand-written `Dispose`.
- R2: Disposing a painter never disposes the borrowed `PlotView` or `Graphics`.
- R3: Plots draw as before (lines, markers, weak points, isolated points), for every series of a plot.

## 3. Design

> Everything in this section is **Fixed**. Neither Codex nor Claude changes it without human approval.

### 3.1 Public API

No change. `PlotView` stays `internal sealed`; it only gains the `partial` modifier, which Dirge requires on the types
containing a generated nested type.

```csharp
internal sealed partial class PlotView : Control
{
    [AutoDispose]
    private sealed partial class SeriesPainter : IDisposable
    {
        [DoNotDispose] private readonly PlotView _view;
        [DoNotDispose] private readonly Graphics _graphics;
        // other fields unchanged; the hand-written Dispose() is removed
    }
}
```

### 3.2 Behavioral contract

- Ownership / lifetime: the painter owns `_pen`, `_markerBrush` and `_weakPen` and disposes them (null ones are skipped
  by the generated code). `_view` and `_graphics` are borrowed from `PlotView.DrawSeries` and are excluded with
  `[DoNotDispose]`. No other field of `SeriesPainter` implements `IDisposable`.
- Disposal order becomes declaration order (`_pen`, `_markerBrush`, `_weakPen`) instead of the reverse; the three GDI
  objects are independent, so this is not observable. A repeated `Dispose` call becomes a no-op (generated flag);
  the painter is disposed once by its `using` declaration today.
- Exceptions, threading: unchanged (UI thread only).

### 3.3 Structure

- `Mira/Mira.csproj` references `Dirge` 4.0.1 exactly as `Mira.Core/Mira.Core.csproj` does (same version,
  `PrivateAssets` all and the same `IncludeAssets`). It is a compile-time source generator with no runtime assembly,
  so Native AOT publishing is unaffected.
- `Mira/Controls/PlotView.cs`: `using Dirge;`, `partial` on `PlotView`, `[AutoDispose]` and `partial` on
  `SeriesPainter`, `[DoNotDispose]` on `_view` and `_graphics`, hand-written `Dispose()` removed.

## 4. Constraints

- Compatibility: no API change; target framework and AOT settings unchanged.
- Dependencies: only `Dirge` 4.0.1 may be added, and only to `Mira`. No other package.
- Do not modify: the other `Dispose` implementations (`PlotView.Dispose(bool)`, the forms, `PooledBuffer<T>`,
  `WaveformsReader`), and any drawing logic in `SeriesPainter`.
- Conventions: follow `.editorconfig`; run `dotnet format Mira.slnx` before Validation.
- Tests: UI-project tests carry `[Trait("Category", "UI")]`.

## 5. Non-goals

- Applying Dirge to WinForms controls and forms (their `Dispose(bool)` overrides contain cancellation, reference
  clearing and ordering around `base.Dispose`), or to `PooledBuffer<T>` (it returns an array to the pool).
- Any other refactoring of `PlotView` or `SeriesPainter`.

## 6. Implementation freedom

- Field order within `SeriesPainter` stays as it is unless a change is needed (none is expected).
- Test file name and layout.

## 7. Acceptance criteria

| ID | Condition / input | Expected result | Requirement | Verification |
|----|-------------------|-----------------|-------------|--------------|
| A1 | Review of `SeriesPainter` and the generated `SeriesPainter` dispose source (`EmitCompilerGeneratedFiles` locally, not committed) | No hand-written `Dispose`; the generated code disposes `_pen`, `_markerBrush`, `_weakPen` only | R1, R2 | Review (Claude) |
| A2 | A `PlotView` with two series that both have lines and markers (one including a weak point), rendered twice in a row by calling `OnPaint` (via reflection) with a `Graphics` from a bitmap, so a drawing failure reaches the test as an exception | No exception; `IsDisposed` stays false; both bitmaps contain pixels of each series' color (so the second series was drawn with the same `Graphics` after the first painter was disposed); the `Graphics` is still usable afterwards | R2, R3 | Automated (UI) |
| A3 | Existing UI and Core tests (markers, weak points, area zoom, trajectories) | Pass unchanged | R3 | Automated |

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
