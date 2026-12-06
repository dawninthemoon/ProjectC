# RandomAgent baseline

Measured implementation `c74ddc07791b758d4b7f9ae72dbfc6a63dc6c171`, Apple M4 arm64, 16 GB, macOS 15.8.1 (24H32), Apple Clang 17.0.0, CMake Release. Each batch was sequential, with 100 turns and 1,000 submitted commands as limits. The game and agent seeds both increment by one per match. Each profile used the same two decks across both starter batches.

| Profile and decks | Starter | Game seeds | Agent seeds | Completed | P1/P2 wins | No candidate / no approved |
| --- | ---: | --- | --- | ---: | ---: | ---: |
| Alpha 01, YakouAlphaGrave vs YakouAlphaGuard | 1 | 100–124 | 1000–1024 | 18/25 | 9/9 | 5/2 |
| Alpha 01, same pair | 2 | 125–149 | 1025–1049 | 18/25 | 9/9 | 7/0 |
| Alpha 02, Alpha02Onmyoryo vs Alpha02BloodOni | 1 | 200–224 | 2000–2024 | 25/25 | 6/19 | 0/0 |
| Alpha 02, same pair | 2 | 225–249 | 2025–2049 | 25/25 | 7/18 | 0/0 |

| Metric | Alpha 01 | Alpha 02 |
| --- | ---: | ---: |
| Normal finish | 36/50 (72%) | 50/50 (100%) |
| Deck exhaustion / other winner decided | 34 / 2 | 17 / 33 |
| Candidate or authority stall | 14/50 (28%) | 0/50 |
| Limits / internal errors | 0 / 0 | 0 / 0 |
| Accepted commands | 6,349 | 10,673 |
| Rejected authority probes / rejected dispatches | 500 / 0 | 285 / 0 |
| Mean ending turn | 17.26 | 31.18 |
| Mean / p95 decision time | 4.261 / 20.084 µs | 2.146 / 8.250 µs |
| Total match time | 4.995 s | 12.837 s |
| Total match and replay time | 9.138 s | 23.268 s |
| Matches/s including verification | 5.472 | 2.149 |
| Replay verification | 50/50 | 50/50 |

Decision timings include proposal generation and ranking. Match timing also includes projection, probes, dispatch and audit collection. These timings exclude process startup, catalog load and output writes. The replay checks include every stalled prefix. The 785 rejected proposals were private probe outcomes. They did not become match commands. See the two distinct causes in [BugReports.md](BugReports.md).

The measured games used summon costs, spell activation and negation, target selection, blocker assignment and raid responses. Alpha 01 observed Manifest, Postpone, Redraw and Piercing. Effect-protection response was not observed in this sample. Deck performance depends on the proposal sampling order and random policy. This sample does not measure strategic strength or verify every card.

## Run and replay

```sh
cmake -S ProjectC.Server -B build/ai -DCMAKE_BUILD_TYPE=Release
cmake --build build/ai --config Release --target ProjectCYakouHeadless
build/ai/ProjectCYakouHeadless --profile alpha01 --deck1 YakouAlphaGrave \
  --deck2 YakouAlphaGuard --game-seed 100 --agent-seed 1000 --first-player 1 \
  --games 25 --max-turns 100 --max-commands 1000 --output /tmp/yakou-a01-first1
build/ai/ProjectCYakouHeadless --replay /tmp/yakou-a01-first1/match-4.json
```

Add `--data DIRECTORY` if the catalog is outside the configured source path. The output must be a new directory. Exit status 0 means all games finished and verified (or the selected recording verified), 2 means the run recorded at least one incomplete game or mismatch, and 1 means a CLI or filesystem error. Keep individual match JSON in a private directory. Only aggregates are checked in.

The smoke run used three matches per profile. The saved-log CLI verified a normal finish, an Alpha 01 blocker stall, an Alpha 01 salvage stall, and an independent one-command limit record. macOS CTest passed 22/22, including the new AI tests plus Yakou, GameCore and WebSocket regressions.

## Phase 1 stabilization comparison

Implementation `07bbfaec16f2239baa480b83785a91e5b6e78439`. Same Apple M4 and CMake Release build as the initial baseline. The four original 25-match batches reused the same decks, seed ranges, starters and limits. The additional runs used four concurrent workers. Compare timings within the same execution mode.

| Run | Wins / games | Deck exhaustion | Other winner | No approved candidate | Probe rejects | Dispatch rejects | Hash replay |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Alpha 01 original | 36/50 | 34 | 2 | 2, plus 12 empty choices | 500 | 0 | 50/50 |
| Alpha 01 same seeds, fixed | 50/50 | 48 | 2 | 0 | 558 | 0 | 50/50 |
| Alpha 02 original | 50/50 | 17 | 33 | 0 | 285 | 0 | 50/50 |
| Alpha 02 same seeds, fixed | 50/50 | 17 | 33 | 0 | 285 | 0 | 50/50 |
| Alpha 01 added seeds | 486/500 | 466 | 20 | 14 | 4,917 | 0 | 500/500 |
| Alpha 02 added seeds | 499/500 | 278 | 221 | 1 | 2,984 | 0 | 500/500 |

No command limit, turn limit, internal error or replay mismatch occurred in the 1,100 stabilization matches. All 14 formerly stalled seeds finished on the revised rules. The saved current logs for seeds 103, 107 and 121 also verified independently with `--replay`. The catalog is part of the hash. To verify an original recording, use its original catalog and implementation.

### New-seed deck matrix

Each row uses 100 matches. The first 50 use starter 1 and the second 50 starter 2. Each agent seed equals its game seed plus 20,000. Game seed ranges are inclusive. The same 100-turn and 1,000-command per-match caps apply.

| Profile | Seat 1 vs seat 2 | Game seeds | Normal finishes |
| --- | --- | --- | ---: |
| Alpha 01 | Grave vs Raid | 10000–10099 | 98 |
| Alpha 01 | Grave vs Guard | 10100–10199 | 95 |
| Alpha 01 | Raid vs Guard | 10200–10299 | 100 |
| Alpha 01 | Grave vs Grave | 10300–10399 | 93 |
| Alpha 01 | Raid vs Raid | 10400–10499 | 100 |
| Alpha 02 | Onmyoryo vs BloodOni | 10500–10599 | 100 |
| Alpha 02 | Onmyoryo vs Onmyoryo | 10600–10699 | 100 |
| Alpha 02 | BloodOni vs BloodOni | 10700–10799 | 100 |
| Alpha 02 | Grave vs Onmyoryo | 10800–10899 | 99 |
| Alpha 02 | Guard vs BloodOni | 10900–10999 | 100 |

### Timing

Microseconds per sample, mean / nearest-rank p95. Each probe attempt is measured independently. Copy measures the direct gateway copy. Probe dispatch and authoritative apply include any additional transactions inside the command. Session dispatch also includes state hashes, response projection and audit storage. It overlaps with the command copy and apply columns.

| Stage | Alpha 01 same seeds | Alpha 02 same seeds | Alpha 01 added | Alpha 02 added |
| --- | ---: | ---: | ---: | ---: |
| Candidate generation | 4.411 / 20.917 | 2.166 / 8.208 | 5.455 / 24.583 | 3.882 / 15.833 |
| Agent ranking | 0.068 / 0.250 | 0.049 / 0.166 | 0.092 / 0.333 | 0.158 / 0.541 |
| Probe match copy | 1.541 / 2.875 | 1.770 / 3.292 | 1.799 / 3.542 | 3.112 / 7.792 |
| Probe command apply | 15.481 / 52.250 | 18.986 / 63.000 | 17.940 / 56.542 | 27.737 / 91.500 |
| Authoritative match copy | 1.618 / 2.667 | 1.945 / 3.208 | 1.889 / 3.334 | 3.922 / 10.125 |
| Authoritative command apply | 15.252 / 46.166 | 20.658 / 64.000 | 18.357 / 54.333 | 31.271 / 100.541 |
| Full session dispatch | 685.006 / 813.625 | 1007.975 / 1144.958 | 783.248 / 983.333 | 1454.054 / 2462.583 |

The 100-game rerun used 35.81 seconds of match and replay time. The parallel expansion summed 455.80 seconds of per-match time including replay across workers. This sum is not elapsed benchmark wall time. Match records contain the exit classification, dispatch and probe rejections, final hash, verification result and timing samples. Raw server-private records stay off Git.

## Phase 1 final stabilization

Rules implementation in `238147a`. Apple M4, 16 GB, macOS 15.8.1, CMake Release. The rerun matched the previous 1,100 games by profile, decks, starter, game seed, agent seed, and limits. The new sweep used four workers, ten ordered deck pairs, both starters, 100 turns and 1,000 commands per match. Replay verification reconstructs each run under the revised implementation. Historical records remain tied to their original implementation.

| Run | Normal finishes | Deck exhaustion | Other winner | Stalls | Probe rejects | Dispatch rejects | Replay verified |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Previous 1,100 | 1,085/1,100 | 809 | 276 | 15 | 8,744 | 0 | 1,100/1,100 |
| Same 1,100 on revised rules | 1,100/1,100 | 827 | 273 | 0 | 7,909 | 0 | 1,100/1,100 |
| New Alpha 01 | 500/500 | 478 | 22 | 0 | 4,740 | 0 | 500/500 |
| New Alpha 02 | 500/500 | 332 | 168 | 0 | 3,521 | 0 | 500/500 |

Each of the 15 formerly stalled seeds also ran individually before the sweep. All 15 reached a normal deck-exhaustion result and verified. Ten runs retained the entire previously accepted command prefix. In the other five, the revised legal continuations changed the agent's earlier choices. The targeted tests exercise both rule changes directly in both profiles.

| Profile | Seat 1 vs seat 2 | Game seeds | Normal finishes |
| --- | --- | --- | ---: |
| Alpha 01 | Guard vs Guard | 20000–20099 | 100 |
| Alpha 01 | Raid vs Grave | 20100–20199 | 100 |
| Alpha 01 | Guard vs Grave | 20200–20299 | 100 |
| Alpha 01 | Guard vs Raid | 20300–20399 | 100 |
| Alpha 01 | Grave vs Guard | 20400–20499 | 100 |
| Alpha 02 | BloodOni vs Onmyoryo | 20500–20599 | 100 |
| Alpha 02 | Onmyoryo vs Raid | 20600–20699 | 100 |
| Alpha 02 | BloodOni vs Grave | 20700–20799 | 100 |
| Alpha 02 | BloodOni vs Guard | 20800–20899 | 100 |
| Alpha 02 | Guard vs Onmyoryo | 20900–20999 | 100 |

Each row uses starter 1 for the first 50 games and starter 2 for the next 50. Agent seed equals game seed plus 30,000. Individual records include the original bench timing fields and remain private because they contain deck order, unrevealed cards and command histories. These runs sample the RandomAgent's bounded candidate policy and the listed deck pairs.

## Phase 2 held-out comparison

Evaluator implementation `6766af0`. Development used seeds 31000–31114 for 40 mixed games. Greedy won 37/40 both before and after the reviewed estimator corrections. The review corrected Devour HP projection, already paid material in salvage estimates, paired public damage, and all-assigned-blocker shields. It also bypassed scoring when only one candidate exists and diagnostics are off. The primary weights stayed fixed. Four additional Greedy mirrors at seed 31900 finished and verified in the final development run.

The held-out run used Apple M4, 16 GB, macOS 15.8.1, CMake Release and four workers. For each matrix row, run 21 consecutive seeds from the listed seed and then 21 from seed + 30 with the other starter. Each seed and starter uses the same deck ordering and agent seeds across Greedy/Random, Random/Greedy and Random/Random. Agent seed equals game seed + 20,000, with a 100-turn and 1,000-command limit. This gives 336 matched seed/starter/deck groups, 672 mixed matches and 336 Random control matches. No held-out seeds were used to tune the evaluator.

| Profile | Seat 1 vs seat 2 | Starter-1 seed | Greedy wins in 84 mixed games |
| --- | --- | ---: | ---: |
| Alpha 01 | Grave vs Grave | 70000 | 83 |
| Alpha 01 | Grave vs Raid | 70100 | 84 |
| Alpha 01 | Raid vs Guard | 70200 | 84 |
| Alpha 01 | Guard vs Guard | 70300 | 84 |
| Alpha 02 | Onmyoryo vs Onmyoryo | 70400 | 78 |
| Alpha 02 | BloodOni vs BloodOni | 70500 | 69 |
| Alpha 02 | Onmyoryo vs BloodOni | 70600 | 63 |
| Alpha 02 | BloodOni vs Grave | 70700 | 72 |

Greedy won **617/672 (91.82%)**, with 335/336 in Alpha 01 and 282/336 in Alpha 02. It won 308/336 as starter and 309/336 going second. By seat it won 300/336 on seat 1 and 317/336 on seat 2. A 10,000-resample percentile bootstrap (seed 7427) resampled each pair of policy assignments together within each deck/profile/starter stratum, giving a 95% interval of **90.03–93.60%** for this matrix.

| Profile | Deck of substituted seat | Random control wins | Greedy wins | Games per policy |
| --- | --- | ---: | ---: | ---: |
| Alpha 01 | Grave | 58 | 125 | 126 |
| Alpha 01 | Guard | 63 | 126 | 126 |
| Alpha 01 | Raid | 47 | 84 | 84 |
| Alpha 02 | BloodOni | 112 | 146 | 168 |
| Alpha 02 | Onmyoryo | 48 | 100 | 126 |
| Alpha 02 | Grave | 8 | 36 | 42 |

The two seats of each Random control contribute separately to the table so each substituted deck/seat is compared against its matched control. In the Alpha 02 Onmyoryo vs BloodOni cross match, Greedy Onmyoryo won 22/42, versus the matched Random Onmyoryo's 6/42. Greedy BloodOni won 41/42 compared with its Random counterpart's 36/42. The weaker Onmyoryo direction leaves room for better damage/response timing in this matchup.

| Run | Normal finishes | Deck exhaustion | Other winner | Average ending turn | Probe rejects | Dispatch rejects | Verified replays |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Mixed | 672/672 | 451 | 221 | 25.36 | 3,397 | 0 | 672/672 |
| Random control | 336/336 | 246 | 90 | 25.05 | 2,482 | 0 | 336/336 |

In mixed games the average ending life and living field count were **17.50 and 3.52** for Greedy and **9.25 and 2.75** for Random. The Random controls averaged **12.08 and 3.38** over both seats. Deck exhaustion decided most mixed games, so the win rate combines resource/clock management and combat outcomes.

| Mixed-game decision stage | Greedy mean / P95 µs | Random mean / P95 µs |
| --- | ---: | ---: |
| Rank all candidates for the decision | 14.669 / 61.750 | 0.092 / 0.292 |
| Probe until an action is approved | 22.682 / 72.916 | 26.299 / 78.458 |
| Candidate generation + rank + probes | 42.092 / 131.416 | 30.769 / 87.292 |

Samples cover 55,205 Greedy and 59,862 Random ranked decisions in mixed games. Forced automatic queue steps are excluded. Full decision excludes snapshot projection and actual dispatch. The mixed seats visit different positions, so this is observed policy cost rather than a same-proposal microbenchmark. Probes include all attempts for a decision, including rejections. Candidate ranking was slower for Greedy, while the measured probe stage was shorter.

Example reproduction for the first policy assignment of the first stratum:

```sh
ProjectCYakouHeadless --profile alpha01 --deck1 YakouAlphaGrave --deck2 YakouAlphaGrave \
  --agent1 greedy --agent2 random --first-player 1 --game-seed 70000 --agent-seed 90000 \
  --games 21 --max-turns 100 --max-commands 1000 --output fresh-local-result-dir
```

Chronological Random command logs and final hashes were also checked directly against the Phase 1 output for seeds 100 (Alpha 01) and 200 (Alpha 02). Raw per-match records stay private.

## Phase 3 observation beam comparison

Weights remained at the Phase 2 defaults. Development used seeds starting at 81000, 81010, 81100 and 81110, four seeds each with both policy assignments. Each configuration had 32 Beam vs Greedy games. The initial (4,2), (8,3) and (16,4) width/depth runs won 14, 16 and 14 games respectively. The implementation review fixed zero-material summons, placement deduplication and inactive-resource gains. Development reruns won 14, 15 and 14 respectively. Candidate evaluations/expanded nodes were 8,062/1,443, 11,796/2,884 and 15,185/4,533. Depth 4 was reached on 16 of 1,465 nontrivial decisions. We kept width 8 and depth 3 to test deeper supported chains with intermediate cost. Limits are 24 expanded nodes and 80 projection attempts.

Two earlier held-out runs are preserved. The first prototype run at seeds starting 120000 produced 131/288 Beam wins against Greedy and 264/288 against Random. The reviewed model at seeds starting 121000 produced 129/288 and 260/288. A paired replay audit of the reviewed model identified one pending-count difference in 326 fully projected edges. An isolated 4010 requires acknowledgement even when its target list is empty. The model now stops at an empty optional choice unless the authored path has a known automatic drain. The policy, weights and search configuration stayed fixed for the final independent seed set.

### Final holdout

Apple M4, 16 GB, macOS Release and four workers. For each row, run 12 consecutive seeds from the listed seed for starter 1 and 12 from seed + 30 for starter 2. Agent seed equals game seed + 20,000. Each identical seed/starter/deck specification runs Beam/Greedy and Greedy/Beam, Beam/Random and Random/Beam, and Greedy/Greedy. The caps are 100 turns and 1,000 commands per match.

| Profile | Seat 1 vs seat 2 | Starter 1 seed | Beam vs Greedy wins | Beam vs Random wins |
| --- | --- | ---: | ---: | ---: |
| Alpha 01 | Grave vs Grave | 122000 | 22/48 | 47/48 |
| Alpha 01 | Grave vs Raid | 122100 | 19/48 | 48/48 |
| Alpha 01 | Raid vs Guard | 122200 | 23/48 | 47/48 |
| Alpha 02 | BloodOni vs BloodOni | 122300 | 26/48 | 37/48 |
| Alpha 02 | Onmyoryo vs BloodOni | 122400 | 25/48 | 38/48 |
| Alpha 02 | Onmyoryo vs Onmyoryo | 122500 | 24/48 | 44/48 |

Beam won **139/288 (48.26%) against Greedy**, 64/144 in Alpha 01 and 75/144 in Alpha 02. It won 74/144 when starting and 65/144 going second. Beam won **261/288 (90.63%) against Random**. The 95% confidence intervals from a 10,000-resample paired bootstrap are 44.44–52.08% versus Greedy and 87.50–93.40% versus Random. Resampling uses a fixed seed (7427) and keeps both policy assignments together within each profile, ordered deck pair and starter stratum. The 144 Greedy mirrors control for seat/deck differences. No strength increase over Greedy was established.

| Comparison | Deck exhaustion | Other winner | Avg. ending turn | Probe rejections | Authoritative rejections | Normal finishes / replays |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Beam vs Greedy | 180 | 108 | 31.59 | 822 | 0 | 288/288 |
| Beam vs Random | 174 | 114 | 25.23 | 1,140 | 0 | 288/288 |
| Greedy vs Greedy | 86 | 58 | 31.97 | 378 | 0 | 144/144 |

In Beam/Greedy, the ending life and field-count means were 14.09/2.60 for Beam and 13.73/2.46 for Greedy. In Beam/Random they were 17.25/3.43 and 7.79/2.63. Greedy controls averaged 13.71/2.59 across both seats. The high share of deck exhaustion limits what the win count alone says about combat.

### Search and model costs

| Beam vs Greedy timing | Beam mean / P95 in µs | Greedy mean / P95 in µs |
| --- | ---: | ---: |
| Ranked policy stage | 99.367 / 468.125 | 12.857 / 57.083 |
| Probe until approval | 23.399 / 73.583 | 23.585 / 75.458 |
| Candidate generation through probes | 127.002 / 539.792 | 40.922 / 130.625 |
| Same-input main rankings, diagnostics disabled | 435.497 / 2379.880 | 28.808 / 92.208 |

The paired same-input microbenchmark rebuilt 12 Greedy-mirror records and alternated evaluation order on each of 811 multi-candidate main decisions. It excludes proposals, snapshots and probes and samples only main decisions, where the search can run. The mixed table includes the regular policy's broader distribution of forced, response and main decisions.

Beam evaluated 90,266 projected transitions and expanded 30,190 nodes in the 13,518 Beam/Greedy decisions with multiple candidates. Observed maximum depth was 0/1/2/3 for 8,498/3,103/1,282/635 decisions. Limits were reached in 291/13,518 (2.15%). In 11,663 decisions (86.28%) no root score was promoted. The first ranked action differed from Greedy in 815 decisions. The projected transition outcomes were 64,260 open, 13,690 hidden, 9,829 unsupported and 2,487 invalid. Invalid projections include legal-action proposals with an occupied slot that does not match the selected material. Such projections do not replace gateway validation.

The audit on the same 12 Greedy mirrors compared 496 accepted main summon, manifestation and selection commands. Of those, 373 fully projected commands matched the actual checked zone identities, field stats, countdown, Ki, allowance and pending count. Thirty stopped at hidden information and 93 at an unsupported boundary. This is a sampled check of visible single transitions. It does not establish how the opponent will answer or that a promising continuation remains best after observing the real result.

The supported combo improved a verified local outcome, but a small subset of the games' decisions had depth three. Stopping at response, hidden and unsupported branches means the model compares an optimistic own-only continuation with one-action estimates for other roots. Both the coverage gap and timing wall are more plausible limits than brute-force width alone. No hidden outcome was sampled and no evaluation parameter was adjusted on the holdouts.

Example command from the final holdout:

```sh
ProjectCYakouHeadless --profile alpha01 --deck1 YakouAlphaGrave --deck2 YakouAlphaGrave \
  --agent1 beam --agent2 greedy --beam-width 8 --beam-depth 3 --beam-nodes 24 --beam-evaluations 80 \
  --first-player 1 --game-seed 122000 --agent-seed 142000 --games 12 --output fresh-local-result-dir
```
