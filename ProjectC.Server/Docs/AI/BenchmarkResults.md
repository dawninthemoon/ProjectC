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
