# Instructions for Codex

In this repository, Claude Code handles design and review, and you (Codex) handle implementation.
Implementation requests are given as `.agents/tasks/<Task ID>/spec.md`.

## Rules

- Do not implement anything unless the spec's Status is `Approved`.
- **Do not change 3. Design or 4. Constraints.** Even if you think the public API signatures, exception types, ownership, etc. should change, do not change them yourself; write it in `codex-notes.md`.
- **Do not touch anything in 5. Non-goals.** No unrequested refactoring, formatting, or improvements to surrounding code.
- Record each decision you make within 6. Implementation freedom as one line in `decisions.md` (e.g. `- [Codex] Used Dictionary for the internal cache (element count is small)`).
- Implement every case in 7. Acceptance criteria as a test. Tests must fail if the behavior breaks, and must not depend on implementation internals.
- Before finishing, run every command in 8. Validation and confirm they pass.

## Git

- Do not perform Git write operations: no commit, push, branch creation or switching, stash, reset, etc. Leave changes in the working tree only (Claude does the commits).

## When unsure

- If an externally observable decision not covered by the spec is needed (public API, exceptions, null handling, thread safety, etc.), **do not make it yourself**. Hold off on implementing the parts that depend on it and proceed only with the unaffected parts. Write down in `codex-notes.md` what you held off on and what decision is needed.
- If you believe the spec itself is contradictory or wrong, do not proceed with implementation; write the reason in `codex-notes.md` and stop.

## Send-backs

- If `review.md` exists, address the latest findings. If you disagree with a finding, do not apply it; write your reasoning in `codex-notes.md`.

## When finished

Write the following in `codex-notes.md`:

- Summary of the implementation
- Validation results
- Points where you were unsure, held off, or made assumptions ("none" if none)
