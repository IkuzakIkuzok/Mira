# CancellationToken as the last parameter of WaveformLoader.Load

- Status: Draft  <!-- Draft → Approved (Claude updates this once the human gives the go-ahead) -->
- Task ID: 20261203-loader-ct-last
- Branch: agents/loader-ct-last (based on agents/fix-ide-messages)

---

## 1. Objective

`WaveformLoader.Load` is the only public API whose `CancellationToken` is not the last parameter (CA1068). The project
prefers a consistent, predictable parameter order across the codebase over the convenience of a single API, so move the
token to the end, make the rule explicit, and keep it enforced.

## 2. Requirements

- R1: `WaveformLoader.Load`'s `CancellationToken` is its last parameter; behavior is unchanged.
- R2: All callers compile and behave as before.
- R3: The convention "a `CancellationToken` parameter is always last" is documented and enforced so that a violation
  fails Validation.

## 3. Design

> Everything in this section is **Fixed**. Neither Codex nor Claude changes it without human approval.

### 3.1 Public API

```csharp
namespace Mira.Core.IO;

public static class WaveformLoader
{
    // Before: Load(string path, IProgress<int>? progress = null, CancellationToken cancellationToken = default,
    //              WaveformShapeCheck? checkShape = null)
    public static WaveformSet Load(string path, IProgress<int>? progress = null, WaveformShapeCheck? checkShape = null,
        CancellationToken cancellationToken = default);
}
```

No overload keeps the old order (source-breaking change accepted; all callers are in this repository).

### 3.2 Behavioral contract

Unchanged: exceptions, the time `checkShape` runs (after header validation, before any record is read), progress and
cancellation behavior. XML documentation keeps its content; the `<param>` order follows the new signature.

### 3.3 Structure

- `Mira.Core/IO/WaveformLoader.cs`: signature and `<param>` order.
- `Mira/MainForm.cs`: the positional call becomes
  `WaveformLoader.Load(path, progress, SpectrumAnalyzer.ValidateInput, operation.Token)`.
- Tests: calls already use named arguments for `cancellationToken` / `checkShape`; change only what does not compile.
- `.editorconfig`: `dotnet_diagnostic.CA1068.severity = warning`, so the existing `-warnaserror` build and
  `dotnet format --verify-no-changes --severity info` fail on violations.
- `docs/DEVELOPMENT.md`: a short "API conventions" subsection under "Cross-component design rules":
  "Public and internal methods that accept a `CancellationToken` take it as the last parameter, after optional
  parameters such as progress sinks and callbacks (CA1068, enforced as a warning)."

## 4. Constraints

- No other API or behavior changes. Existing tests pass.
- No new packages.
- Follow `.editorconfig`; run `dotnet format Mira.slnx` before Validation.

## 5. Non-goals

- Reordering any other parameters, adding overloads, or changing other analyzer severities.

## 6. Implementation freedom

- None beyond formatting.

## 7. Acceptance criteria

| ID | Condition / input | Expected result | Requirement | Verification |
|----|-------------------|-----------------|-------------|--------------|
| A1 | Build the solution | Succeeds with `-warnaserror`; CA1068 no longer reported | R1, R3 | Automated (Validation) |
| A2 | Existing loader tests (named `cancellationToken:` / `checkShape:` calls, cancellation, shape rejection) | Pass unchanged | R2 | Automated |
| A3 | Temporarily add a method with a non-final `CancellationToken` parameter | Build fails with CA1068 as an error (then remove it) | R3 | Manual (one-off check by the implementer, reported in the completion report) |
| A4 | App: open the sample file | Loads and analyzes as before | R2 | Manual: `dotnet run --project Mira -c Release -- .\samples\sample_data.bin` |

## 8. Validation

```sh
dotnet format Mira.slnx --verify-no-changes --severity info
dotnet build Mira.slnx -c Release -warnaserror
dotnet test Mira.slnx -c Release
```

## 9. Open questions

- None.
