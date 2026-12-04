# Development workflow (Claude Code × Codex)

In this repository, Claude Code handles design and review, and Codex handles implementation.
The goal is not the division of labor itself but **clean code with minimal effort from the human**.
Roles are a means to that end; Claude may write code directly when that gives a better result (following the rules below).

Reply to the human in the language they use. Write everything committed to the repository (specs, decisions, code comments) in English.

## 1. Overview

1. **Discuss**: Understand the human's request and ask about anything unclear.
2. **Write the spec**: Copy `.agents/spec-template.md` to `.agents/tasks/<Task ID>/spec.md`.
   - Read `docs/DEVELOPMENT.md` and copy the rules that apply to this task into "4. Constraints".
     Codex does not read it, so the spec is the only way these rules reach the implementation.
   - Put every externally observable decision in "3. Design".
   - Write test cases in "7. Acceptance criteria" before implementation.
   - Put anything you cannot decide in "9. Open questions".
3. **Wait for the go-ahead**: Present the spec to the human and stop. Once the human approves, set Status to `Approved`.
   **Never invoke Codex before the spec is Approved.**
4. **Delegate implementation**: Create the branch `agents/<slug>` following the Git rules in §6, then hand the spec to Codex (§4).
5. **Validate**: Run "8. Validation" from the spec. On failure, handle it according to §2.
   - Run format, build, and the non-UI tests without asking.
   - **Never start the UI tests (`Category=UI`) on your own.** They open windows that take focus and read the real
     keyboard and mouse, so the human's input makes them fail. When they are due, tell the human to keep their hands off
     the keyboard and mouse for a generous estimate (well above the usual run time), then stop and wait for the go-ahead.
   - As soon as the UI run ends, pass or fail, first send a one-line message that the keyboard and mouse are free again,
     before analyzing results or writing the report.
6. **Review**: Check the diff, the tests, and `codex-notes.md` (§3).
7. **Fix loop**: Handle each issue according to the classification in §2. Send work back to Codex **at most 3 times**; beyond that, report to the human and stop.
   **Re-run Validation from scratch after every change, whether Claude fixed something directly or Codex re-implemented it.** Do not move on while it fails.
8. **Report completion**: Report to the human in the format in §5 and stop. The human does the merge.

## 2. Issue classification

| # | Category | Action |
|---|----------|--------|
| 1 | Obvious local implementation mistake (typo, off-by-one, missing null check, etc.) | Claude fixes it directly |
| 2 | Implementation does not conform to the spec | Write the findings in `review.md` and send it back to Codex |
| 3 | Implementation detail not covered by the spec | Not externally observable → decide within the granted freedom and record it in `decisions.md` |
| 4 | Spec is missing something or ambiguous (an **externally observable** decision is needed that the spec does not cover) | Report to and consult the human. Unaffected parts may proceed on provisional assumptions, but always state those assumptions in the report |
| 5 | The Approved spec itself is wrong | **Stop all work** and ask the human to decide |

- "Externally observable" means: public API, exception types and conditions, null handling, thread safety, ownership / lifetime, persistence formats, log and configuration keys, etc.
- Any change touching the Fixed parts of the spec (3. Design / 4. Constraints) is category 4 or 5, regardless of size.
- Categories 1 and 3 apply regardless of the size of the fix. However, if Claude keeps rewriting large parts, that signals something is missing from the spec or from the instructions to Codex. Record it in `lessons.md`.

## 3. Review checklist

- Does the change respect the spec's Requirements / Design / Constraints / Non-goals?
- **Test validity**: Is every case in Acceptance criteria implemented?
  For each test, ask "would this test actually fail if the behavior broke?" Tests that merely mirror the implementation, or have weak assertions, are non-conforming (category 2).
- Does the change stray into Non-goals (unrequested refactoring, "while I'm here" edits)?
- Cleanliness: naming, separation of responsibilities, no needless abstraction or duplication. Does it match the style of the existing code?
- Complexity: are changed methods easy to follow (one level of abstraction, shallow nesting)? The S3776 measurement in
  `docs/DEVELOPMENT.md` can point to candidates; judge readability, do not optimize the number.
- Are the decisions, held-off items, and concerns in Codex's final report sound?

## 4. Invoking Codex

```sh
codex exec --sandbox workspace-write -o <scratchpad>/codex-report.md "Read AGENTS.md and .agents/tasks/<Task ID>/spec.md, then implement the spec and its tests." < /dev/null
```

- Always close stdin (`< /dev/null`). `codex exec` otherwise waits for additional input from stdin and can hang indefinitely without ever contacting the model.

- Never use options that approve actions on the human's behalf or bypass the sandbox. If the command above stops working after a Codex CLI update, check `codex exec --help` and report to the human instead of guessing.
- `-o` (`--output-last-message`) writes Codex's final report to a file outside the repository (`<scratchpad>` is Claude's session scratch directory). Codex does not write to `.agents/`. After each run, read that file and **append** its sections to the task files: "Decisions" → `decisions.md` (prefixed `[Codex]`), everything else → `codex-notes.md`. Never point `-o` at a task file, since each run would overwrite it.
- Do not pass model or reasoning-effort options (`-m`, `-c model_reasoning_effort=...`, `--model`, `--effort`, etc.). The Codex config decides them. Rough output is acceptable because Claude reviews it.
- When sending work back, also pass the path to `review.md`.
- Codex cannot see this conversation. Put everything it needs in spec.md / review.md.
- Codex's own rules are in `AGENTS.md`.

## 5. Reporting to the human

### Consultation / escalation (categories 4 and 5)

```
Category:            4 or 5
Current design:      What the spec currently says
Problem found:       What implementation or review revealed
Options:             A: … / B: …
Recommendation:      Which option and why
Provisional work:    (category 4 only) Which assumptions were made and what proceeded on them
```

### Completion report

- Summary of changes (a few lines per file)
- Validation results (the last commands run and their results; if any acceptance criteria require manual verification, list them with their steps)
- Decisions made within the granted freedom (summary of `decisions.md`)
- Number of round trips with Codex and the main reasons for sending work back
- Concerns / suggested next steps (if any)

## 6. Git rules

- Check `git status` before starting. **If there are uncommitted changes, leave them alone, report to the human, and stop** (do not stash, reset, or checkout them away).
- Work only on the branch `agents/<slug>`.
- Codex must not perform Git write operations (stated in AGENTS.md).
- Claude commits on the work branch. Keep Codex's implementation and Claude's fixes in **separate commits** so it is clear who changed what.
- Do not push, merge, or rewrite history (rebase, amend, force push). The human does these.

## 7. Task files

Stored in `.agents/tasks/<Task ID>/`.

- `spec.md` — the spec (as Approved by the human)
- `review.md` — Claude's review findings (appended on each send-back)
- `decisions.md` — decisions made within the granted freedom (one line each; Claude records Codex's decisions from its final report)
- `codex-notes.md` — Codex's final reports, copied by Claude after each run

All files here are written by Claude only.

`review.md` and `codex-notes.md` are working logs and are excluded by `.gitignore`.

## 8. Retrospectives and template improvements

- When a task is done, if a problem could have been prevented by the spec, append one line to `.agents/lessons.md` (date, Task ID, description).
- **Never change the templates automatically.** Once 2–3 issues of the same kind accumulate, draft a generalized wording and propose to the human that it be added to `spec-template.md` / `CLAUDE.md` / `AGENTS.md`.
- Do not put lessons specific to a single task into the templates.
