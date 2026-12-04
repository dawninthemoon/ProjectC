# Yakou AI roadmap

| Phase | Scope |
| --- | --- |
| 1 | Viewer-limited observations, bounded authority-validated actions, RandomAgent, replayable local matches |
| 2 | Greedy evaluation over visible board, resources, options and known tactical outcomes |
| 3 | Bounded Beam Search with comparative strength and latency measurements |
| 4 | Profile branching, reduce repeated projection work, define a search-specific key |
| 5 | Data-driven scoring and Unity player-vs-AI integration |
| 6 | Self-play and genetic tuning against held-out seeds and deck pairs |
| 7 | Optional information-set MCTS or MLP experiments, measured against earlier agents |

Before Phase 2, agree on the Alpha 01 stalls in [BugReports.md](BugReports.md), establish a broader deck/seat benchmark and design an observation-based simulation interface. The private authority probe tests transactional correctness and does not provide a search model for a live agent.
