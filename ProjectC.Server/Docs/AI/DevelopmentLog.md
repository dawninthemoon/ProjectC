# Phase 1 development log

- Verified the actual Yakou Gateway, session, viewer and replay code on main `4976dbe`. Some existing header comments describe pre-online stages, while the current WebSocket hub already uses these APIs.
- Implemented the authority/agent split and the two-player headless runner before tuning any choices. Inverse seat tests cover response priority and private deck targeting.
- Smoke testing reproduced an Alpha 01 no-target salvage stall. Full benchmarks retain failed runs and their replay verification status.
- Reviewed the bounded candidate ordering and measurement boundaries. Reported per-decision time includes observation-derived proposal generation and agent ranking. It excludes viewer projection and gateway probes, which contribute to complete match time.
