# Phase 3 observation-based forward model and beam search

## Scope and authority

Two designs were considered. Extending the observer's lightweight projection limits what the model can know and keeps it inspectable, with the cost of explicitly supporting each transition. Constructing a synthetic match could reuse the full interpreter, but would first require a consistent hidden deck, hidden hand, response stack, ledger and RNG. Such assumptions can change legality and reveal outcomes a player cannot know. The synthetic-match approach would also require a new import contract into the server's private state. This phase uses the observer projection and straightforward boundaries.

The real runner reads the authenticated ViewerSnapshot. The Beam policy opts into a server-local extension of that same projection for its own current-turn effect usages and own field units' known Devour history. This lets the model validate an effect allowance or manifestation requirement through observation. The extension is off for ordinary network snapshots and for existing Random and Greedy observations. It does not transfer any opponent usage history, chain targets, deck order, RNG or match hash. The search owns only copies of the observation and reads authored card definitions. It never holds a YakouMatch or calls an authority probe. The runner applies one real root action after ranking, through the existing probe and session.

## Supported transitions

| Decision | Projection |
| --- | --- |
| Own main summon | Removes the known hand instance, consumes exact discard, Necromancy or Devour materials, prices typed resources and places the printed body in the selected slot. Devour uses public printed material stats. Existing authoring cost parsing and exact selection validation are reused. An already manifested material with an unknown original form is a boundary. |
| Manifestation | Recomputes the authored condition over visible zones and prior own Devour history. Accounts for the existing condition waiver, Ki or typed costs, preserved damage and field bonuses, reduced countdown and one-manifestation limit. |
| Trigger registration | Queues supported public events in payment and summon order. Checks the card-name/effect count on admission and again when resolving. An accepted effect spends the use once. Declines leave the allowance. Initial observations with more than one queued effect are a boundary because the live viewer receives only the head. |
| Own selection | Handles a single visible target for countdown, healing, salvage or a next-damage shield, plus an optional decline. Automatic self/countdown and resource gains can resolve in the transition. Hidden or unsupported parts terminate the path. |
| Regeneration | Strips the authority's choice lists. Builds new manifestation, summon and pending-selection candidates against the changed state, with eight payment sets per method and a canonical legal slot per generated payment. Root order retains all authoritative slot variants. |
| Turn and response | A raid declaration identifies visible ready attackers and ends at defense assignment. An empty raid ends at the other player's turn start. The root's raid outcome, blockers, responses and passing use Phase 2's combat/chain estimates. The search does not follow those leaves through an opponent decision. Redraw, a positive mill and turn-start draws end at the information boundary. |
| Unmodeled paths | A spell that opens a response window, complex or unknown effects, multi-target selections, and hidden deck candidates remain root Greedy choices. The model will not score a partially updated unsupported successor as a successful continuation. |

Terminal snapshots are recognized. The forward model makes no attempt to resolve a hidden draw or opponent-dependent victory. A legal root action outside the supported transition slice still receives a Greedy score and stays in the returned permutation. There is no rule change or new public WebSocket DTO.

## Beam policy

1. Rank the complete root proposal list with the unchanged Phase 2 evaluator. Depth 1 or a zero expansion/evaluation budget returns that exact order.
2. Apply eligible root actions to distinct copies of the observation. Keep the best K by absolute utility relative to the root. Equivalent summon placements share one viable representative for the frontier, with all actual root proposals still in the returned ranking.
3. Rebuild each retained node's candidates, apply them under a deterministic candidate and expansion budget, and keep the best K successors. Depth counts decisions. An automatically resolved trigger is part of its causing transition.
4. A successfully projected path of depth two or deeper can promote its first action if its leaf utility improvement exceeds the original root Greedy score. Each leaf is compared against the original state once, without accumulating incremental context or repeatedly rewarding the same board. An unexpanded, rejected or bounded-out path keeps the baseline score. Ties keep the original candidate index. The caller receives the complete permutation.

The CLI options are `--agent1 beam --agent2 greedy --beam-width 8 --beam-depth 3 --beam-nodes 24 --beam-evaluations 80`. Candidate budget counts projection attempts beyond the mandatory baseline ranking, including bounded leaves. An expanded node is a retained position for which descendants were requested. `--explain N` records bounded local paths, forecast state, rank scores, counters and reasons. The runner separately records the selected legal rank. The optional diagnostic timing includes trace construction. Regular runs emit aggregate depth and budget counters with no detailed trace.

## Concrete combo

`BeamCombo` prepares both Alpha profiles with live Gateway commands. Its owner controls 2001, 2005 and a Necromancy-summoned 2002. Hand contains 2007 and the public grave has two eligible cards, 2008 and 2004. The server is offering 2002's optional salvage.

Greedy prefers moving an eligible card into the hand. Beam's first action is declining the salvage. That leaves two grave materials, creating a 2007 Necromancy candidate absent from the salvage successor. Executing the two-step path commits through the real Gateway. Both grave identities move to exile, 2007 occupies a new slot, and final projected hand/grave/exile/field identities and key turn counters match the actual state. Both branches independently verify replay. The immediate Greedy score is +27, including its known-card premium. The base state utility moves from 96 to 112 on salvage in Alpha 01 and from 129 to 145 in Alpha 02. Declining leaves state utility unchanged. The resulting 2007 summon takes the forecast and actual values to 156 and 189 respectively, a +60 change in both profiles. The alternative may be valuable over a longer game. The fixture measures the option that salvage removes this turn and compares the resulting visible utility.

`ForwardTransitions` also checks a newly generated Devour material and the hidden-mill boundary. It creates a 2101 manifestation candidate after the projected Necromancy summon of 2003 and its optional choice, then compares the field, Ki and countdown with the real Gateway.

## Limitations

The model favors its own main-phase combinations and may assign them more tactical certainty than the full game supports. Starting phase, paid costs, choices and board state remain server-authoritative. Beam width and the candidate order can drop legal alternatives. Uncertain branches fall back to single-action estimates, and a newly observed actual state can choose a different second action from the recorded principal path. This phase does not model opponent choices, determinization, chance rollouts, transposition tables or optimization beyond the bounded baseline.
