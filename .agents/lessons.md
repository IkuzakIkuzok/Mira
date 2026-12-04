# Lessons

Record, one line each, problems that could have been prevented by the spec.
Once 2–3 issues of the same kind accumulate, propose a template update to the human (never apply it automatically).

<!-- Format: - YYYY-MM-DD [Task ID] description -->
- 2026-12-03 [20261203-iq-fixed-range] Spec placed new header controls without checking available width at the minimum window size; Codex had to stop. Check pixel budgets for UI placement in the spec.
- 2026-12-03 [20261203-time-domain-blocks] Acceptance criterion A6 used block 12 with Block size 100 although the sample has only 10 such blocks; check example inputs against the fixture's actual size.
- 2026-12-04 [20261204-waveformset-refactor] An acceptance input named "across a missing value" put the decrease between adjacent values; check that each case's input actually exercises its stated condition (a quick mutation shows it).
- 2026-12-04 [20261204-box-zoom] Repurposing Shift+left press broke an existing UI test that pinned Shift+click inspection; when a spec changes an input gesture, search existing tests for that gesture and list the expected updates.
