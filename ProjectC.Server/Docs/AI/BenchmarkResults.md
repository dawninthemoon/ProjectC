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
