# Instructions for Codex

In this repository, Claude Code handles design and review, and you (Codex) handle implementation.
Implementation requests are given as `.agents/tasks/<Task ID>/spec.md`.

**Only modify the files the spec requires (source code, tests, and any documentation it names).** Do not create or edit any files under `.agents/` or any other log/notes files. Everything you need to report goes into your final message (see "Final report"); Claude records it.

## Rules

- Do not implement anything unless the spec's Status is `Approved`.
- **Do not change 3. Design or 4. Constraints.** Even if you think the public API signatures, exception types, ownership, etc. should change, do not change them yourself; raise it under "Concerns" in your final report.
- **Do not touch anything in 5. Non-goals.** No unrequested refactoring, formatting, or improvements to surrounding code.
- List each decision you make within 6. Implementation freedom under "Decisions" in your final report.
- Implement every case in 7. Acceptance criteria as a test. Tests must fail if the behavior breaks, and must not depend on implementation internals.
- Before finishing, run `dotnet format Mira.slnx` to format your changes (it follows `.editorconfig`), then run every command in 8. Validation and confirm they pass. Do not run the UI tests (`Category=UI`): they open windows and read the real keyboard and mouse, and Claude runs them with the human's go-ahead.

## Git

- Do not perform Git write operations: no commit, push, branch creation or switching, stash, reset, etc. Leave changes in the working tree only (Claude does the commits).

## When unsure

- If an externally observable decision not covered by the spec is needed (public API, exceptions, null handling, thread safety, etc.), **do not make it yourself**. Hold off on implementing the parts that depend on it and proceed only with the unaffected parts. Report what you held off on and what decision is needed under "Held off".
- If you believe the spec itself is contradictory or wrong, do not proceed with implementation; explain why under "Concerns" and stop.

## Send-backs

- If `review.md` exists, address the latest findings. If you disagree with a finding, do not apply it; explain your reasoning under "Concerns".

## Final report

End with a message in exactly this structure ("None" for empty sections):

```
## Summary
<what was implemented, a few lines>

## Validation
<commands run and their results>

## Decisions
- <decision made within Implementation freedom> (<reason>)

## Held off
- <part not implemented> — <decision needed>

## Concerns
- <spec issues, disagreements with review findings, anything else Claude should know>
```
