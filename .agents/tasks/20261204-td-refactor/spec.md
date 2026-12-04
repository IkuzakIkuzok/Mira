# Untangle complex methods in TimeDomainAnalysisForm, and a complexity review aid

- Status: Approved
- Task ID: 20261204-td-refactor
- Branch: agents/td-refactor

---

## 1. Objective

Many methods mix several concerns and are hard to read (high cognitive complexity). This is the first of a series of
per-file refactorings of product code (tests come later, if at all). It:

- gives reviewers a way to *find* overly complex methods, without turning a metric into a build gate (the goal is
  readable code, not a number), and
- untangles `TimeDomainAnalysisForm`, starting with block-list parsing and waveform preparation.

## 2. Requirements

- R1: Observable behavior of the time-domain window is unchanged (UI, messages, publication, cancellation, caching).
- R2: Block-list parsing and formatting are pure functions, separate from the form, and covered by direct tests.
- R3: `PrepareAsync` reads as orchestration only: the worker computation and the UI state changes it triggers are named
  helpers.
- R4: Developers can measure cognitive complexity (Sonar S3776) on demand, without changing the build, packages, or
  repository state. Reviews use it as a pointer for judgment, not as a pass/fail threshold.

## 3. Design

> Everything in this section is **Fixed**. Neither Codex nor Claude changes it without human approval.

### 3.1 Block lists

```csharp
namespace Mira;

// Pure parsing and formatting of block-number lists such as "1, 3 5-7" (1-based block numbers).
internal static partial class BlockList
{
    // Parses tokens separated by commas and/or whitespace; a token is a number or an inclusive range joined by
    // '-' or '–'. On success, blocks are distinct and ascending; empty text gives an empty array.
    internal static bool TryParse(string text, int totalBlocks, int maxCount,
        out int[] blocks, out string? error);

    // Formats ascending blocks, collapsing runs of three or more into "a-b": [1, 2, 3, 5] → "1-3, 5".
    internal static string Format(IEnumerable<int> blocks);
}
```

`TryParse` keeps today's semantics exactly, including the order in which tokens are checked (left to right, stopping at
the first failure) and the error texts:

| Failure (first one encountered) | `error` |
|---|---|
| Token does not match, a number does not fit in `int`, the first number is < 1, or last < first | `Invalid: <token>` |
| First or last number > `totalBlocks` | `Block <first if it exceeds, else last>:N0 exceeds <totalBlocks>:N0 blocks` |
| Adding a block makes the set exceed `maxCount` (checked while adding, so huge ranges stop early) | `At most <maxCount> blocks` |

On failure `blocks` is empty. Formatting with `N0` keeps the current culture, as today.

`TimeDomainAnalysisForm` keeps `MaxSelectedBlocks` and uses `BlockList` in `CommitBlocks`, `SetBlocks`, and `ToggleBlock`
(its "At most 20 blocks" text is unchanged). The regexes move into `BlockList`.

### 3.2 Waveform preparation

Inside `TimeDomainAnalysisForm` (private, names free under 6):

- A static worker that, given the data, preprocessing, exclusion, block size, selected blocks, the cached mean (or null)
  and a token, returns the prepared mean and blocks. It contains today's `Task.Run` body unchanged in behavior,
  including the cancellation checks every 4,096 points and before returning.
- Helpers for the "preparing" placeholder state and the out-of-memory state.
- `PrepareAsync` keeps operation ownership, the stale-result check, and publication.

`Publish` and the constructor are out of scope for this task.

### 3.3 Complexity measurement (review aid)

- New files under `tools/complexity/`:
  - `complexity.targets`: adds `SonarAnalyzer.CSharp` 10.35.0.4138 (`PrivateAssets="all"`), `complexity.globalconfig`
    as an `EditorConfigFiles` item and `SonarLint.xml` as `AdditionalFiles`, all via `$(MSBuildThisFileDirectory)`.
  - `complexity.globalconfig`: `is_global = true`, `dotnet_diagnostic.S3776.severity = warning`.
  - `SonarLint.xml`: S3776 `threshold` 15 and `propertyThreshold` 3 (Sonar defaults; values above are listed).
- It is used only when injected explicitly, into a separate artifacts folder:

  ```powershell
  dotnet build Mira.slnx -c Release --no-incremental --artifacts-path "$env:TEMP\mira-complexity" `
    -p:CustomAfterMicrosoftCommonTargets="$PWD\tools\complexity\complexity.targets" |
    Select-String S3776
  ```

  Normal builds, `-warnaserror` Validation, and the projects' package references are unaffected. Other Sonar rules
  also report warnings in this build; the filter keeps only S3776.
- `docs/DEVELOPMENT.md` (Validation section, after the format commands): the command above and one sentence:
  "Use the result to find methods worth simplifying; a value above the threshold is a prompt for review, not a
  failure."
- `CLAUDE.md` §3 Review checklist, new bullet after "Cleanliness":
  "Complexity: are changed methods easy to follow (one level of abstraction, shallow nesting)? The S3776 measurement in
  `docs/DEVELOPMENT.md` can point to candidates; judge readability, do not optimize the number."

## 4. Constraints

- No behavior change; existing tests pass without modification (except moving/adding tests for `BlockList`).
- No package references added to any project; no change to Validation commands.
- Do not modify other files' code (`MainForm`, `PlotView`, Core, …).
- Follow `.editorconfig`; run `dotnet format Mira.slnx` before Validation.

## 5. Non-goals

- Refactoring other files, `Publish`, or the constructor; test-code complexity.
- Any numeric complexity target or build enforcement.

## 6. Implementation freedom

- Names and signatures of private helpers in `TimeDomainAnalysisForm`.
- Internal structure of `BlockList` as long as 3.1 holds.
- Test organization (new `BlockListTests` in `Mira.UiTests`, trait `Category=UI` like the other classes there).

## 7. Acceptance criteria

| ID | Condition / input | Expected result | Requirement | Verification |
|----|-------------------|-----------------|-------------|--------------|
| A1 | Existing time-domain UI tests | Pass unchanged | R1 | Automated |
| A2 | `TryParse("", 10, 20)`; `" 1, 3 5-7 , "`; `"3–5"`; `"2 2 1-2"` | `[]`; `[1,3,5,6,7]`; `[3,4,5]`; `[1,2]`; error null | R2 | Automated |
| A3 | `"x"`, `"0"`, `"5-3"`, `"99999999999"`, `"1-"` (total 10) | `Invalid: <token>` | R2 | Automated |
| A4 | `"12"`, `"3-12"`, `"11-12"` (total 10) | `Block 12 exceeds 10 blocks`, `Block 12 …`, `Block 11 …` | R2 | Automated |
| A5 | `"1-21"` (total 100, max 20); `"1-2000000000"` (total `int.MaxValue`, max 20) | `At most 20 blocks`; returns promptly | R2 | Automated |
| A6 | Order: `"1-25, x"` and `"x, 1-25"` (total 100, max 20) | `At most 20 blocks`; `Invalid: x` | R2 | Automated |
| A7 | `Format([1,2,3,5])`, `Format([1,2,4,5])`, `Format([])` | `"1-3, 5"`, `"1, 2, 4, 5"`, `""` | R2 | Automated |
| A8 | Run the 3.3 command | Lists S3776 results; `git status` shows no change; a normal build afterwards still has 0 warnings | R4 | Manual (by Claude; result in the completion report) |
| A9 | App: type blocks (valid, invalid, too many), Ctrl+click points, Clear, change Preprocess while preparing | Same behavior and messages as before | R1 | Manual: `dotnet run --project Mira -c Release -- .\samples\sample_data.bin` |

For reference only (not an acceptance criterion), the completion report lists S3776 values before and after for this file.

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
