# Yakou Phase 2 utility and greedy policy

The agent ranks the same bounded proposals as RandomAgent. It accepts a seat-authorized observation and public card definitions. A one-action estimate scores the visible consequences of each proposal. Stable ordering preserves the original proposal index on ties. Only the existing runner uses the authority copy, probes the ranked commands, and commits the first approved command. The ranker never receives probe results, hidden zones, RNG state or a YakouMatch.

## Evaluation

State utility is the integer weighted sum of observable features for the acting seat minus the opposing seat. Candidate scores use the change in those features, with a separate context term for costs, uncertain effects and tactical forecasts. The integer scale makes ties inspectable and reproducible. `UtilityWeights` separates the primary weights from the estimator. Positive terms favor the acting seat.

| Feature | Input and normalization | Weight | Purpose |
| --- | --- | ---: | --- |
| Life | Current leader life capped at 20 | 45 per life | Direct progress toward victory and danger from passing |
| Presence | Each living field monster | 24 | Values an attack source and a blocker, including low-attack units |
| Attack | Current attack per living unit, capped at 20 | 10 | Values trading and direct damage separately from how soon it raids |
| Health | Remaining HP, capped at 20 | 6 | Values survival without counting maximum HP a second time |
| Readiness | Integer floor of 4 × attack / (1 + countdown), with attack and countdown capped at 20 | 4 | Rewards converting the same board into earlier pressure |
| Blocking capacity | Extra assignments over the first, capped at four | 7 | Avoids double counting the first block already represented by presence |
| Hand | Hand count capped at five | 20 | Reflects replenishment and avoids hoarding solely to grow hand count |
| Resources | Total visible special-resource units capped at 12; legacy Ki when the map is absent | 11 | Prices both resource schemas without counting mirrored Ki twice |
| Graveyard | Public card count capped at six | 4 | Treats the first few cards as material; paid material also gets a small quality penalty |
| Draw shortage | Known shortfall against the visible hand's next refill requirement | 140 per missing card | Distinguishes spending draw capacity from growing the graveyard |
| Terminal | Observed winner or estimated lethal combat | 10,000 | Gives victory and imminent loss priority over ordinary exchanges |

Deck reserve also adds three points per card up to six. Identified hand cards may receive a small context premium for normal summon access, stats and readiness. This premium affects consumption, retrieval and redraw choices and never inspects the identity of an unrevealed replacement. Unknown effects and hidden target choices do not gain speculative full value. Queued summon effects are discounted by half.

## Action estimates

- **Summon and manifestation.** Add the printed field body and price hand, graveyard or resource payments. Devour trades the visible body for its printed attack/HP contribution to the new body's stats. The new countdown uses the summoned card's printed interval. Manifestation retains existing bonus stats and accumulated damage while accelerating the countdown by one. Slot legality and resource conditions come from server proposals. Equal summon placements retain proposal order.
- **Spell and effect choice.** Read authored Operations for public damage, healing, countdown, salvage, deck look/search, special summon, milling, shields, condition waiver and resource changes. Ordered damage selection uses the visible allied unit's accumulated damage where the definition specifies it. Pending selection uses the server's candidate set. The activation estimate uses discounted or bounded target potential when a spell has no declared target. Unknown Operations contribute no invented result. Premature activation can still be refused by the authority.
- **Raid and defense.** Estimate ordered clashes using visible attack, HP, assigned blockers, remaining shield and known piercing. A blocked clash exchanges damage. A blocker already removed by an earlier clash does not turn a later assigned clash into a direct hit. An unblocked attack damages the leader and surviving attackers reset their countdown. The main-phase forecast assigns likely blocks locally, subject to visible blocking capacity. This approximation only compares the current raid and does not evaluate future turn sequences. Actual defense ranks all existing bounded assignment proposals.
- **Postpone.** Compare the raid estimate with and without the ready unit, then price the Ki and readiness loss. Safe attacks are generally left in the raid.
- **Response and pass.** Score tactical attack changes, shield, piercing and blocker replacement from estimated combat differences. Treat passing as the zero-cost baseline. Spell negation and protection use public chain depth, controller and authored Operation as threat evidence. The projection does not contain pending chain targets, so the evaluator does not reconstruct prior links or predict unknown counter-responses.
- **Redraw.** Trade the visible returned-card quality against Ki and a fixed unknown-replacement expectation, with a modest urgency bonus for an empty field without summon choices. Redraw rotates the known returned cards to the bottom and keeps the deck count. No future draw is inspected.
- **Turn start.** A single forced command needs no ranking calculation when diagnostics are off. The state's shortfall feature uses Yakou's refill of up to three cards toward five, or one when holding five or more. The server decides the opening-turn exception and terminal draw failure.

## Approximation and next experiment

The raid estimate does not reproduce every conditional trigger, card-name limit, hidden chain target or on-damage resource event. Printed effects only inform tactical estimates. The bounded provider may omit an assignment or cost combination that would be stronger. A later observation-based forward model would need explicit uncertainty over hidden hands and decks, timing/priority transitions, bounded outcome branching and a clear distinction between sampled beliefs and authority validation. This phase uses neither future-action search nor learned parameters.

The CLI keeps default Random vs Random behavior and accepts `--agent1 random|greedy --agent2 random|greedy`. `--explain N` records the first N ranked decisions per seat and game, limited to 32, with five top candidate scores and the actual approved rank in separate diagnostics. Scores show life, field, readiness, hand, resources, graveyard, deck pressure and context. Diagnostics are disabled by default. The raw runner output remains local because command records contain private data.
