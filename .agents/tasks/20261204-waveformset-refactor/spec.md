# Separate the derived summaries in the WaveformSet constructor

- Status: Approved
- Task ID: 20261204-waveformset-refactor
- Branch: agents/waveformset-refactor

---

## 1. Objective

The `WaveformSet` constructor (cognitive complexity 17) validates its input and then derives three summaries inline:
clipping-flag counts (inside the validation loop), the first/last recording times, and whether comparable elapsed times
ever decrease. Each summary is a small, self-contained rule, but together they make the constructor long. Move the
clipping-flag counting and the decrease check into named static helpers so the constructor reads as: validate → assign
→ summarize.

## 2. Requirements

- R1: All public properties and every exception (type, message, and which input triggers it) are unchanged.
- R2: The clipping-flag counting and the decreasing-time check are each a separately readable, named step.
- R3: The constructor's validation rules and their observable results are pinned by tests written before the change.

## 3. Design

> Everything in this section is **Fixed**. Neither Codex nor Claude changes it without human approval.

- No change to public or internal members, exception types or messages.
- The length check stays in the constructor, in a loop over all waveforms that throws on the first mismatch, before
  any summary is computed (today the counting happens in the same loop, but counting cannot throw, so the order of
  observable effects is unchanged).
- Private static helpers (names free under 6):
  - clipping counts over all waveforms: `FlaggedCount` counts every non-`None` value; the three category counts use
    exact matches (`Lower`, `Upper`, `Lower | Upper`), so any other non-`None` value is counted only in `FlaggedCount`;
  - decreasing time: true when some available elapsed time is smaller than the previous available one; missing values
    are skipped; equal times are not a decrease.
- `FirstRecordedAt`, `LastRecordedAt`, and `ElapsedSeconds` stay as they are.

## 4. Constraints

- Only `Mira.Core/Data/WaveformSet.cs` changes in the product. Existing tests pass without modification.
- New tests go in `Mira.Tests` (`Category=Core`), follow the existing xUnit v3 style, and pass
  `TestContext.Current.CancellationToken` where a method accepts a token.
- Follow `.editorconfig`; run `dotnet format Mira.slnx` before Validation.

## 5. Non-goals

- `IncludedCount`, mean-voltage caching, `IsValidTimeAxis`, `RelativeSeconds`, other files.
- Any change to how times or flags are interpreted.

## 6. Implementation freedom

- Helper names, signatures and return shape (for example a tuple of counts).
- Test names and file layout (a new `WaveformSetTests.cs` is expected).

## 7. Acceptance criteria

A2–A8 are written and committed first, and must pass on the code **before** the refactor.

| ID | Condition / input | Expected result | Requirement | Verification |
|----|-------------------|-----------------|-------------|--------------|
| A1 | Existing tests (`ClippedExclusionTests`, `LongTermAnalysisTests`, others) | Pass unchanged | R1 | Automated |
| A2 | No waveforms | `InvalidDataException` with the message "No complete waveform acquisitions are available." | R1, R3 | Automated |
| A3 | Waveforms of lengths 2 and 3 | `InvalidDataException` with the message "Waveform lengths differ between acquisitions." | R1, R3 | Automated |
| A4 | Zero-length waveform; interval 0; NaN origin | `InvalidDataException` (time-axis message) for each | R1, R3 | Automated |
| A5 | Flags None, Lower, Upper, Lower\|Upper, Lower, and an undefined value `(ClippingFlags)4` | Flagged 5; lower-only 2; upper-only 1; both 1 | R1, R3 | Automated |
| A6 | Elapsed times 0, 2, missing, 1 (decrease across a missing value) | `HasNonmonotonicTimes` true | R1, R3 | Automated |
| A7 | Elapsed times 0, 1, 1, missing, 3 (equal times, missing value) and all times missing | `HasNonmonotonicTimes` false for both | R1, R3 | Automated |
| A8 | Recording times 5 s, missing, 2 s, 9 s | `FirstRecordedAt` = 2 s and `LastRecordedAt` = 9 s (minimum and maximum, not first and last in order) | R1, R3 | Automated |

For reference only, the completion report lists S3776 values before and after.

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
