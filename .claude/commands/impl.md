---
description: Turn a request into a spec, then after approval have Codex implement it and review the result
argument-hint: <what you want>
---

Proceed with the following request according to the development workflow in CLAUDE.md.

Request: $ARGUMENTS

Steps:

1. Read the relevant code first to understand the intent and scope of the request. Ask about anything unclear.
2. Create `.agents/tasks/<Task ID>/spec.md` from `.agents/spec-template.md`.
3. Present the key points of the spec (especially 3. Design, 5. Non-goals, 7. Acceptance criteria, and 9. Open questions) and **stop to wait for the human's go-ahead**.
4. Once approved, set Status to Approved and carry out steps 4–8 of CLAUDE.md §1.
5. If you hit category 4 or 5 along the way, report in the format in CLAUDE.md §5.
