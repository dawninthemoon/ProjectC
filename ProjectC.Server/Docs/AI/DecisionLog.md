# Phase 1 decisions

| Problem | Alternatives | Choice and trade-off |
| --- | --- | --- |
| Enforce information boundaries | Hand the agent a match copy or pass an observer value | Pass one filtered viewer projection. The runtime authority remains private. JSON DTOs simplify reuse and add serialization cost. |
| Validate action variants | Reimplement legality or present probe outcomes to the agent | Rank observable proposals once and probe privately in that order. The first approved action commits through the gateway. Test hidden-equivalent observations and ensure probes leave RNG and state unchanged. |
| Limit combinatorial growth | Exhaustive enumeration or a fixed prefix | Bound costs, pair variants and blocker assignments. The fixed order simplifies reproducibility and can miss a legal action outside the sample. Track stalls separately. |
| Reproduce failures | Store only seeds or persist local command and state evidence | Keep seeds, initial decks, attempted authoritative commands and hashes in each private match record. Existing session verification confirms each accepted or rejected audit entry. |
| Measure elapsed time | Combine all work into one mean or collect per-decision and match totals | Report proposal generation and agent ranking separately from whole match plus verification. Use fixed deck IDs, seeds and starter for comparison. |

See `AI/YakouAi.cpp`, `AI/YakouHeadless.cpp` and `Tests/YakouAiTests.cpp` for implementation and executable evidence.
