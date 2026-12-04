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

## Stabilization disposition

The owner confirmed optional 2002 salvage and per-link fizzle for a replacement target invalidated during LIFO resolution. Both profiles now reuse the existing optional resolution path and public raid `Fizzled` result. The original 12 salvage seeds and blocker seeds 103 and 121 all finished after the two fixes.

The expanded seed set exposed distinct progression blockers. The samples below use the same per-profile deck IDs as the benchmark matrix and agent seed = game seed + 20,000. Each reproduces with one CLI match and the listed starter. Replaying the accepted prefix verifies the stalled state. The server-owned rule choices remain open.

| New stall | Reproduce | Cause | Options |
| --- | --- | --- | --- |
| Alpha 01 same-turn exhausted successor trigger, 11 cases | Grave vs Raid, seed 10083, starter 2. Grave vs Guard, seed 10108, starter 1. Grave mirror, seed 10316, starter 1. | The live queue head is a legal choice, but resolving it immediately drains a successor whose card-name limit has already been spent. The atomic batch rolls back. Examples involve the 2005 cost trigger queued behind 2010/4006, or a 2002/2003 summon trigger queued behind 2005. | Suppress duplicates at the Alpha 01 enqueue boundary, or skip an exhausted trigger when draining. Confirm the intended timing for simultaneous effects before choosing. |
| Alpha 01 2010 special summon, 2 cases | Grave mirror, seed 10333 or 10340, starter 1. | 2010 has a target and a free slot, but the special summon generates a same-turn trigger that fails the card-name limit during the automatic drain. The selection rolls back. | Keep the special summon while suppressing an exhausted trigger, or reject the candidate before the choice. Confirm whether the summon and trigger are independently optional. |
| Mandatory mill with an empty deck, 2 cases | Alpha 01 Grave mirror seed 10315 and Alpha 02 Grave vs Onmyoryo seed 10824, both starter 1. | The earlier 2005 optional countdown choice is valid. The next 4001 or 4005 forced mill rejects because the deck is empty, so even declining the countdown rolls back. | Decide whether a short mill moves the available cards, fizzles, or is a loss. The existing draw-shortage rule alone does not establish a rule for milling. |

Exhausted-limit seeds `10083, 10088, 10108, 10126, 10177, 10178, 10184, 10302, 10316, 10333, 10340, 10342, 10378`. Mill seeds `10315, 10824`. None failed replay verification.

## Final stabilization disposition

All 15 seeds above now reach a winner and verify against their own new replays. Both profiles check the existing allowance when a trigger is registered and again when it reaches the head. The old Alpha 02 queue deduplication reserved an allowance before activation. Sharing the check instead lets a later optional trigger remain eligible if the first is declined. If an earlier trigger spends the allowance, the scheduler drops the unactivated successor before projecting a selection. Explicit spell activation and its accepted or negated response link retain the existing validation and consumption path.

Mill effects move the available deck prefix and journal its actual size, including zero. This applies to the standalone mill used by 4001 and 4005 and the mill action in 4007's sequence. 4007 continues to its validated countdown action. An exhausted deck still causes a loss if the turn draw cannot be paid in full. The current Yakou cost schema supports discard, necromancy, devour and resources. No authored deck-to-grave milling cost is present, and the effect change does not extend cost parsing.

No additional progression stalls were observed across the identical 1,100-game rerun and the 1,000-game expansion. See [BenchmarkResults](BenchmarkResults.md) for the deck and seed matrix.
