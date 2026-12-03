# Decisions

- [Codex] Batched block preparation with cancellable workers; reused unchanged prepared means.
- [Codex] Used sorted sets and regex parsing for block lists.
- [Codex] Added dedicated block UI tests and reused keyboard-state simulation.
- [Codex] Used a wrapping controls panel with reserved error-label space.
- [Claude] Corrected A6 test input from Block size 100 to 50: the sample has 1,000 acquisitions, so block 12 only exists with B <= 91 (test-data error in section 7, no design change).
- [Codex] Used controlled sample reads for deterministic preparation and memory-failure tests.
- [Codex] Used separate block sizes for normalization, readout, and selection-limit tests to satisfy each case’s prerequisites.
