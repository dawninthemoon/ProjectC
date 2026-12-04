# Portfolio evidence

The project owner supplied the game, rule constraints, phased goals and portfolio objectives. Codex implemented this phase, inspected the public references and generated the measured results. Verify the code and run the supplied seeds before describing personal contributions in an application.

Interview topics supported by Phase 1 evidence:

- A TCG agent must follow response priority and private effect ownership even when those differ from the turn player.
- The observation/action boundary reuses production server rules and prevents an agent from inspecting hidden draws.
- A deterministic random reference policy is useful for surfacing rule defects and establishing a latency baseline.
- The benchmark includes incomplete matches and distinguishes a bounded search miss from an authoritative dispatch rejection. Explain the unresolved salvage data/description discrepancy and how the recorded prefix reproduces it.

The branch contains no evaluation function, Beam Search implementation, learned model, or human-vs-AI Unity flow. Use future measurements before claiming strength, search speedups or improved player experience.

## Stabilization evidence

- The first automatically played 100 matches exposed two previously unobserved progression bugs despite the prior server test suite passing. Fourteen incomplete Alpha 01 games reduced its completion rate to 72%.
- Saved ordered decks, starter, command log, prior/next state hashes and the last server rejection made two independent reproduction paths possible. Run RandomAgent with the original seeds to reproduce its decisions. Replay the recorded commands under the matching catalog to verify the state where the run stopped.
- The game owner resolved the two gameplay questions. Codex encoded 2002's optional recovery in both catalogs, reused the existing fizzle result for stale LIFO replacement links, and added server and Unity regressions. Costs remain committed. Initial invalid targets still reject. 4017 grants its shield only on a successful replacement.
- Identical-seed completion changed from 36/50 to 50/50 in Alpha 01 and stayed 50/50 in Alpha 02. The 1,000 additional games across ten deck pairs completed 985 matches. The replay checks matched all 1,100 runs, including 15 newly observed stalls.
- A rules-level fix changes the replay catalog fingerprint, so preserve historical benchmarks with their implementation commit. Separate decision costs from copies, probe execution and authority dispatch. The measurements show that session dispatch cost dominates this baseline. The next optimization experiment should first measure the cost of per-command canonical state hashing and projections before changing behavior.

## Final stabilization evidence

- The project owner decided that an unactivated trigger should be suppressed by an exhausted allowance and that effect milling should move as many remaining cards as possible. Codex compared the queue paths, implemented the shared checks, wrote regressions and ran the experiments.
- Alpha 01 let an exhausted successor reach target selection, so the atomic batch rolled back even when the first effect and its payment were valid. Alpha 02 tried to prevent this at admission by checking both spent uses and duplicate queued entries. Reserving a use when enqueuing could suppress an eligible successor if the first optional effect was declined. Checking spent uses at admission and again before exposing the head preserves that decision. A separate explicit activation path still rejects illegal commands.
- Effect mill and mandatory draw now have independently tested outcomes at an empty deck. A spell can successfully move zero cards and still execute its following action. A later turn draw that requires cards still loses for the player without enough cards.
- The same 1,100 matches went from 1,085 to 1,100 finishes. The 1,000 new seeds also finished and replayed. Ten of the 15 focal seeds followed the exact previously approved prefix. Targeted fixtures identify the rule behavior for the cases where the earlier RandomAgent choices changed. This is evidence for the tested schedules and decks. The random coverage does not establish completeness over all playable combinations.
