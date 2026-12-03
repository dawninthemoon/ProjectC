# Phase 1 reproducible stalls

The runner retains these matches with no winner and verifies the accepted prefix. There is no synthetic pass or forced turn advance.

## Alpha 01 mandatory salvage with zero candidates

- **Reproduce** with `--profile alpha01 --deck1 YakouAlphaGrave --deck2 YakouAlphaGuard --first-player 1 --game-seed 107 --agent-seed 1007`.
- At turn 1 the 2002 Necromancy summon succeeds. Its payment removes the last eligible monster from the graveyard. The accepted state projects `OnNecromancySummoned / Salvage` with `MinCount=1` and zero candidates. The actor has no effect command and the runner records `NoCandidate`.
- The authoring JSON has no `Optional` flag for that action, while the localized description uses optional wording. Options include declining on every activation, fizzling only when there is no eligible target, or disallowing the summoning payment. Recommend confirming the authored optionality first, then applying the corresponding small server rule with a regression. Those choices differ even when a target exists.

## Alpha 01 two blocker-replacement links stall the closing pass

- **Reproduce** with the same deck pair and starter using game/agent seeds `103/1003` or `121/1021`.
- 3018 and 4017 both legally target the same raid and replacement blocker before chain resolution. The later link resolves first. The earlier now-redundant link is rejected with `Invalid replacement blocker at resolution`. The closing pass rolls back, stays on the same seat, and is its only candidate. The runner records `NoApprovedCandidate` and the private probe reason.
- The existing Alpha 01 resolver explicitly rolls back illegal intermediate links. Alpha 02 typed raid responses already have a fizzle result. Recommend confirming whether the older link should fizzle with spent costs retained, or whether admission should reject this target combination before payment. This is a game-rule choice for a separate fix.
