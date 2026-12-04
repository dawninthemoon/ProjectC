# Phase 1 development log

- Verified the actual Yakou Gateway, session, viewer and replay code on main `4976dbe`. Some existing header comments describe pre-online stages, while the current WebSocket hub already uses these APIs.
- Implemented the authority/agent split and the two-player headless runner before tuning any choices. Inverse seat tests cover response priority and private deck targeting.
- Smoke testing reproduced an Alpha 01 no-target salvage stall. Full benchmarks retain failed runs and their replay verification status.
- Reviewed the bounded candidate ordering and measurement boundaries. Reported per-decision time includes observation-derived proposal generation and agent ranking. It excludes viewer projection and gateway probes, which contribute to complete match time.

## Stabilization

- Verified both versions of the approved 2002 and 3018/4017 fixes through audited commands, combat outcomes, and replay. Updated the fixed canonical hash reference because the schema fingerprints the catalog content.
- Ran macOS CTest 22/22 and Unity PlayMode 16/16. The online Unity test received 2002's optional selection over WebSocket. A prefab playback test confirmed that an authored `Fizzled` entry dims and clears normally.
- Added separate offline timing samples for proposals, ranking, match copies, probe and authoritative command application, and dispatch. Kept the original benchmark and added a same-seed comparison and 1,000-game expansion.

## Final stabilization

- Reused one allowance check for queued triggers across Alpha 01 and Alpha 02. Discard or necromancy zone movements are recorded even if they generate no trigger. Queued entries remain eligible until the head is checked, so a declined optional effect leaves its successor eligible.
- Kept command and batch rollback checks for genuine errors. Targeted tests distinguish a suppressed trigger from an illegal explicit activation, verify shared names and distinct effect IDs, and replay the paid 2010 special summon when its summon trigger is exhausted.
- Applied one mill operation to standalone and compound effects. Used full, partial and empty outcomes and then performed a later draw to verify that the deck-loss rule still applies.
- Replayed all 15 original blockers, reran the same 1,100 games and finished 1,000 new games. The original benchmark and private historical logs were preserved.
