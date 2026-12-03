# <Task title>

- Status: Draft  <!-- Draft → Approved (Claude updates this once the human gives the go-ahead) -->
- Task ID: YYYYMMDD-<slug>
- Branch: agents/<slug>

---

## 1. Objective

<!-- Why this change is needed and what counts as success. 2–5 lines. -->

## 2. Requirements

<!-- Behavior that must hold. Write each one so it can be verified. -->

- R1:
- R2:

## 3. Design

> Everything in this section is **Fixed**. Neither Codex nor Claude changes it without human approval.
> Rule of thumb: **every externally observable decision** is made here.

### 3.1 Public API

```csharp
// Write the type and member signatures as they should be (no XML docs needed; a one-line comment for intent)
```

### 3.2 Behavioral contract

- Exceptions: <which exception type is thrown under which condition>
- Null / empty: <accepted or not, and how it is handled>
- Thread safety: <guaranteed or not>
- Ownership / lifetime: <who disposes IDisposable resources; whether references are captured or held>
- Async: <CancellationToken handling, ConfigureAwait policy, etc.>

### 3.3 Structure

- Project / namespace:
- Relationship to existing code (who calls it, what it calls):

## 4. Constraints

- Compatibility: <breaking changes allowed or not; target frameworks>
- Dependencies: <packages that may be added / are forbidden>
- Do not modify: <files or types that must not be touched>
- Conventions: <follow .editorconfig / analyzer settings, etc.>
- Design rules: <rules from docs/DEVELOPMENT.md that apply here (layer dependencies, validation responsibilities,
  units, acquisition identity, background publication, etc.), stated concretely for this task>

## 5. Non-goals

<!-- Head off things Codex tends to do "while it's at it": refactoring, optimization, adjacent features. -->

-

## 6. Implementation freedom

> Anything not externally observable belongs here by default. Record each decision as one line in decisions.md.

- Splitting and naming of private / internal types and methods
- Choice of algorithms and data structures (within the contract in 3.2 and any performance requirements)
- <anything else to delegate>

## 7. Acceptance criteria

> Define test cases **before implementation**. Codex implements these as tests.
> Each case must fail if the behavior it covers breaks.
> For things that are hard to test automatically (GUI, etc.), set Verification to "Manual" and write the steps.

| ID | Condition / input | Expected result | Requirement | Verification |
|----|-------------------|-----------------|-------------|--------------|
| A1 |                   |                 | R1          | Automated    |
| A2 |                   |                 | R1          | Automated    |
| A3 | (error case)      |                 | 3.2         | Automated    |
| A4 |                   |                 |             | Manual: <steps> |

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

<!-- Points Claude could not decide during design. Must be empty before the spec becomes Approved. -->

-
