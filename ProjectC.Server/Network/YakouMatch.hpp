#pragma once
#include "YakouPrototype.hpp"
#include "YakouChain.hpp"

#include <random>
#include <array>
#include <cstdint>
#include <map>
#include <optional>
#include <set>
#include <string>
#include <tuple>
#include <unordered_map>
#include <vector>

namespace ProjectC::Network
{
// Separate, opt-in Yakou prototype state machine. Never used by legacy
// MatchSession until the remaining authoring effects and response protocol work.
enum class YakouPhase { TurnStart, Main, AssignBlockers, RaidResponse, Finished, SpellResponse };

struct YakouUnit
{
    int InstanceId = 0;
    int DefinitionId = 0;
    int BaseAttack = 0;
    int BaseMaxHp = 0;
    int BonusAttack = 0; // Printed stats inherited from devoured materials.
    int BonusMaxHp = 0;
    int Damage = 0;      // Persistent damage, not current HP.
    int Countdown = 0;
    bool WasDevourSummoned = false;
    bool Manifested = false;
    bool PostponedThisTurn = false;
    int BaseMaxBlocks = 1;
    int MaxBlocks = 1;
    [[nodiscard]] int Attack() const { return BaseAttack + BonusAttack; }
    [[nodiscard]] int MaxHp() const { return BaseMaxHp + BonusMaxHp; }
    [[nodiscard]] int Hp() const { return MaxHp() - Damage; }
};

struct YakouResourceState
{
    int Current = 0;
    int Maximum = 0;
    int RegenPerOwnTurn = 0;
};

struct YakouPlayer
{
    int Id = 0;
    int Life = 20;
    int Ki = 3; // Legacy projection; synchronized with active Ki resource.
    std::map<std::string, YakouResourceState> Resources;
    int NormalSummons = 0;
    int Manifestations = 0;
    int Redraws = 0;
    std::vector<int> Deck;
    std::vector<int> Hand;
    std::vector<int> Graveyard;
    std::vector<int> Exile;
    std::array<std::optional<YakouUnit>, 5> Field{};
};

struct YakouAttack
{
    int Card = 0;
    int Slot = 0;
    int Blocker = 0; // 0: unblocked
};
struct YakouPendingEffect
{
    int Player = 0;
    int SourceCard = 0;
    int DefinitionId = 0;
    int EffectId = 0;
    std::string Trigger;
    // Immutable event context; the source may have left the field already.
    int RelatedCard = 0;
    std::vector<int> PaidCostCards;
    bool DeferredCost = false;
};

// Server-derived selection metadata. Candidates are instance IDs, never client-authored.
struct YakouSummonChoice
{
    std::string Method;
    std::string SourceZone;
    std::size_t RequiredCount = 0;
    std::vector<int> Candidates;
    std::vector<int> AvailableSlots;
    YakouResourceAmounts ResourceCosts;
};

// Only the effect controller may receive these server-derived instance IDs.
struct YakouEffectChoice
{
    std::string Operation;
    std::string SourceZone;
    int MinCount = 0;
    int MaxCount = 0;
    std::vector<int> Candidates;
    std::vector<int> AvailableSlots;
    std::vector<int> SecondaryCandidates;
};

class YakouMatch
{
public:
    // The deck order is authoritative and pre-shuffled by the caller.
    // No random generator or network state is implicitly consulted.
    YakouMatch(YakouPrototype const& catalog,
               int firstPlayer,
               std::array<std::vector<int>, 2> deckDefinitions,
               std::uint64_t randomSeed = 0);

    [[nodiscard]] YakouPhase Phase() const { return phase_; }
    [[nodiscard]] int ActivePlayer() const { return players_[active_].Id; }
    [[nodiscard]] int TurnNumber() const { return turn_; }
    [[nodiscard]] YakouPlayer const& Player(int id) const;
    [[nodiscard]] std::vector<YakouAttack> const& Attacks() const { return attacks_; }
    [[nodiscard]] std::vector<YakouPendingEffect> const& PendingEffects() const
    {
        return pendingEffects_;
    }
    [[nodiscard]] std::vector<std::string> const& Journal() const { return journal_; }
    [[nodiscard]] int PriorityPlayer() const { return response_.PriorityPlayer(); }
    [[nodiscard]] int WinnerPlayer() const { return winner_; }
    // Viewer projection excludes both deck orders and every opponent hand identity.
    // This is a server prototype API, not yet a public WebSocket schema.
    [[nodiscard]] Json ViewerSnapshot(int viewer) const;
    void BeginPresentationBatch() { battleEvents_ = Json::array(); }
    [[nodiscard]] Json BattleEvents(int viewer) const;
    // Internal replay verification only: includes private hands and deck order.
    // Do not expose this hash or its source state to clients.
    [[nodiscard]] std::uint64_t ServerStateHash() const;

    // Every failure throws std::invalid_argument *before* any mutation.
    // These gameplay operations are not yet a public online protocol.
    // Public to the controlling player only; transport must not reveal hand IDs
    // to spectators or the opponent. Empty result means no legal summon methods.
    [[nodiscard]] std::vector<YakouSummonChoice> SummonChoices(int player,
                                                               int handInstance) const;
    // Resolve exactly one queued authored trigger, using a server-validated
    // target instance (or zero for targetless/declined optional effects).
    // Unsupported operations throw without changing match state or the queue.
    [[nodiscard]] YakouEffectChoice PendingEffectChoices(int player) const;
    void ResolvePendingEffect(int player, int selectedTarget = 0);
    void ResolvePendingEffect(int player, std::vector<int> const& selectedTargets);
    void ResolvePendingEffect(int player, std::vector<int> const& selectedTargets, int slot);
    // Drain a bounded prefix of deterministic triggers; stop on the first
    // controller-selected target, never silently choose on a player's behalf.
    // The entire batch is transactional. Server-private prototype API.
    [[nodiscard]] int ResolveAutomaticTriggers(int maxEffects = 64);
    // Explicit action-boundary integration: action and subsequent automatic
    // effects commit together, or none of them do. Player choices still pause.
    [[nodiscard]] int SummonAndRunAutomaticTriggers(
        int player, int handInstance, std::string const& method,
        std::vector<int> const& materialIds, int slot, int maxEffects = 64);
    [[nodiscard]] int ActivateMainSpellAndRunAutomaticTriggers(
        int player, int handInstance, int maxEffects = 64, std::vector<int> const& costs = {});
    [[nodiscard]] int ResolveSelectedEffectAndRunAutomaticTriggers(
        int player, int selectedTarget = 0, int maxEffects = 64);
    [[nodiscard]] int ResolveSelectedEffectsAndRunAutomaticTriggers(
        int player, std::vector<int> const& selectedTargets, int maxEffects = 64);
    [[nodiscard]] int ResolveSelectedEffectsAndRunAutomaticTriggers(
        int player, std::vector<int> const& selectedTargets, int slot, int maxEffects);
    [[nodiscard]] int ManifestAndRunAutomaticTriggers(
        int player, int fieldInstance, int manifestationDefinition,
        int maxEffects = 64);
    // Prototype-only: supports no-cost authored effects and the map's
    // discard-one cost. Paid spells do not yet enter the response window.
    void ActivateMainSpell(int player, int handInstance, std::vector<int> const& costs = {});
    // Opt-in response-aware spell path; supported counterspell: 3020 only.
    void BeginSpellResponse(int player, int handInstance, int targetInstance = 0,
                            std::vector<int> const& costs = {}, int secondaryTarget = 0);
    void RespondWithNegation(int player, int handInstance, std::vector<int> const& discarded);
    void PassSpellResponse(int player);
    void StartTurn(int player);
    void Summon(int player, int handInstance, std::string const& method,
                std::vector<int> const& materialIds, int slot);
    void Manifest(int player, int fieldInstance, int manifestationDefinition);
    void Postpone(int player, int fieldInstance);
    void Redraw(int player, std::vector<int> const& handInstances);
    void BeginRaid(int player);
    void AssignBlockers(int defendingPlayer, std::vector<std::pair<int, int>> const& assignments);
    // Two authorized consecutive passes close the raid preparation window.
    // Card response activation is deliberately unavailable until effect execution exists.
    void PassRaidResponse(int player);
    void RespondWithPiercing(int player, int raider, int graveyardCost);
    void RespondWithEffectProtection(int player, int spell, int target, int graveyardCost);
    [[nodiscard]] int FilterEffectDamage(int target, int amount) const;
    // Defensive response spell 3016: owner-only target, first damage this raid.
    void RespondWithRaidShield(int player, int handInstance, int friendlyUnit);
    // Authored raid tactics 2011/3018/3019; selected attacker and optional
    // replacement blocker are server validated, costs are explicit IDs.
    void RespondWithRaidTactic(int player, int handInstance,
                               int raidingUnit, int newBlocker,
                               std::vector<int> const& costCards);
    void ResolveRaid(int defendingPlayer);

private:
    void ActivateMainSpellImpl(int player, int handInstance, std::vector<int> const& costs);
    void BeginSpellResponseImpl(int player, int handInstance, int targetInstance,
                                std::vector<int> const& costs, int secondaryTarget);
    void RespondWithNegationImpl(int player, int handInstance, std::vector<int> const& discarded);
    void PassSpellResponseImpl(int player);
    void StartTurnImpl(int player);
    void SummonImpl(int player, int handInstance, std::string const& method,
                    std::vector<int> const& materialIds, int slot);
    void ManifestImpl(int player, int fieldInstance, int manifestationDefinition);
    void PostponeImpl(int player, int fieldInstance);
    void RedrawImpl(int player, std::vector<int> const& cards);
    void BeginRaidImpl(int player);
    void AssignBlockersImpl(int defendingPlayer, std::vector<std::pair<int, int>> const& assignments);
    void PassRaidResponseImpl(int player);
    void RespondWithPiercingImpl(int player, int raider, int graveyardCost);
    void RespondWithEffectProtectionImpl(int player, int spell, int target, int graveyardCost);
    void RespondWithRaidShieldImpl(int player, int handInstance, int friendlyUnit);
    void RespondWithRaidTacticImpl(int player, int handInstance,
                                   int raidingUnit, int newBlocker,
                                   std::vector<int> const& costCards);
    void ResolveRaidImpl(int defendingPlayer);
    [[nodiscard]] Json ServerCanonicalState() const;
    Json CardDefinition(int id) const;
    YakouPlayer& MutablePlayer(int id);
    YakouUnit& FieldUnit(YakouPlayer& player, int instanceId);
    void RequireMain(int player) const;
    void TurnOver();
    void ShuffleDeck(std::vector<int>& deck);
    void Enqueue(int player, int instanceId, int definitionId, std::string const& trigger,
                 int relatedCard = 0, std::vector<int> paidCostCards = {});
    void DeferPendingCostTriggers(std::size_t firstNewEffect);
    void ReleaseDeferredCostTriggers();
    static Json const& QueuedEffectDefinition(Json const& card, YakouPendingEffect const& queued);
    bool EffectTurnLimitReached(int player, Json const& card, Json const& effect) const;
    void SkipExhaustedTriggers();
    void MillEffect(YakouPlayer& owner, int source, int requestedCount);
    bool Alpha02() const;
    void NotifySpellResolved(int player, bool response);
    void NotifySurvivingDamage(int player, int instance, int amount, bool combat);
    void ApplyEffectDamage(int targetPlayer, int instance, int amount);
    void MarkEnemySpellTarget(int player, int target);
    void PayTypedSpellCost(int player, int spell, Json const& activation,
                           std::vector<int> const& costs);
    std::vector<int> Alpha02RaidTargets(int player, Json const& action) const;
    void RespondWithTypedRaidTactic(int player, int spell, int target,
                                     std::vector<int> const& costs);
    YakouEffectChoice ExtendedEffectChoices(YakouPendingEffect const& queued, Json const& effect) const;
    void ResolveExtendedEffect(YakouPendingEffect const& queued, Json const& effect,
                               std::vector<int> const& targets);
    int OriginalId(int instanceId) const;
    bool HasArchetype(int definitionId, std::string const& archetype) const;

    YakouPrototype const* catalog_;
    std::array<YakouPlayer, 2> players_;
    std::unordered_map<int, int> original_;
    int nextInstance_ = 1;
    int active_ = 0;
    int first_ = 0;
    int turn_ = 1;
    int winner_ = 0;
    YakouPhase phase_ = YakouPhase::TurnStart;
    YakouChain response_;
    std::vector<YakouAttack> attacks_;
    // Server-private, one-shot damage reductions, removed at raid end.
    std::map<int, int> raidShields_;
    // Persists until the targeted monster next receives positive damage.
    std::map<int, int> nextDamageShields_;
    std::array<int, 2> manifestConditionWaivers_{};
    // Signed temporary attack modifiers indexed by attacking instance.
    std::map<int, int> raidAttackModifiers_;
    std::set<int> piercingRaiders_;
    std::set<int> chainTargetedByEnemySpell_;
    std::map<int, int> chainEffectDamageReduction_;
    std::set<int> chainEffectDamagePrevention_;
    Json battleEvents_ = Json::array();
    void RecordBattleEvent(Json event);
    [[nodiscard]] Json PresentationCard(int instance, YakouUnit const* unit = nullptr) const;
    void RecordCardMove(char const* kind, int player, int instance, int slot = -1,
                        YakouUnit const* unit = nullptr, int destinationSlot = -1);
    Json PublicFieldTargets(std::vector<int> const& targets) const;
    void RecordChainStep(int player, int source, std::vector<int> const& targets, int negatedTarget = 0);
    void RecordEffect(char const* kind, int player, int source, std::vector<int> const& targets,
                      std::string const& trigger = {});
    void RecordResponseActivation();
    void RecordPendingChainPresentation(YakouPendingEffect const& queued, std::vector<int> const& targets);
    void RecordStatDelta(int player, int instance, int slot, char const* stat, int delta);
    void RecordDelta(int player, int instance, int delta, int slot = -1);
    void ChangeResource(YakouPlayer& player, std::string const& resource, int delta);
    void PayResources(YakouPlayer& player, YakouResourceAmounts const& costs);
    void SpendLegacyKi(YakouPlayer& player, int amount);

    std::vector<YakouPendingEffect> pendingEffects_;
    // Cost-trigger effects resolve only after the active spell/raid chain closes.
    std::vector<YakouPendingEffect> deferredCostEffects_;
    // Turn, controller, authored card name key and authored effect identity.
    std::map<std::tuple<int, int, std::string, int>, int> effectUses_;
    std::array<int, 2> spellResolvedTurn_{};
    // Private cost identities remain available when a main spell resolves after priority.
    std::vector<int> spellResponsePaidCosts_;
    std::uint64_t randomSeed_ = 0;
    std::uint64_t randomDraws_ = 0;
    std::mt19937_64 random_;
    int lastRevealedDefinition_ = 0;
    int lastRevealPlayer_ = 0;
    std::vector<std::string> journal_;
    // Public, replay-derived result of the most recently closed response chain.
    Json lastChainResolution_ = Json::array();
};
} // namespace ProjectC::Network
