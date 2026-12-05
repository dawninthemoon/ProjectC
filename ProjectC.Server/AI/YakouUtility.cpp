#include "YakouUtility.hpp"

#include <algorithm>
#include <array>
#include <numeric>
#include <string_view>
#include <utility>

namespace ProjectC::AI
{
namespace
{
Json const EmptyArray = Json::array();
Json const EmptyObject = Json::object();
constexpr int StatCap = 20;
constexpr int ReadinessScale = 4;
constexpr int GraveyardCap = 6;
constexpr int SafeDrawReserve = 6;
constexpr int HandTarget = 5;
constexpr int MaximumRefill = 3;
constexpr int ResourceCap = 12;
constexpr std::size_t DiagnosticCandidates = 5;

Json const& Array(Json const& object, char const* key)
{
    auto const it = object.find(key);
    return it != object.end() && it->is_array() ? *it : EmptyArray;
}

Json const& FindCard(Json const& zone, int id)
{
    auto const it = std::find_if(zone.begin(), zone.end(), [&](Json const& card)
    {
        return card.is_object() && card.value("Id", 0) == id;
    });
    return it == zone.end() ? EmptyObject : *it;
}

struct Unit
{
    int Id = 0;
    int Definition = 0;
    int Attack = 0;
    int Hp = 0;
    int MaxHp = 0;
    int Countdown = 0;
    int Blocks = 1;
    int Shield = 0;
    int EffectReduction = 0;
    bool Piercing = false;
    bool EffectImmune = false;
    int Blocked = 0;
    int RaidAttack = 0;
};

using Units = std::vector<Unit>;
struct Side
{
    int Life = 0;
    int Deck = 0;
    int Hand = 0;
    int Resources = 0;
    int Grave = 0;
    Units Field;
};
using Board = std::array<Side, 2>;
struct Attack
{
    int Source;
    int Blocker;
};
using Attacks = std::vector<Attack>;

Unit const MissingUnit{};
Unit const& Find(Units const& units, int id)
{
    auto const found = std::find_if(units.begin(), units.end(), [&](Unit const& unit) { return unit.Id == id; });
    return found == units.end() ? MissingUnit : *found;
}

Unit* Find(Units& units, int id)
{
    auto const found = std::find_if(units.begin(), units.end(), [&](Unit const& unit) { return unit.Id == id; });
    return found == units.end() ? nullptr : &*found;
}

int DrawCount(int hand)
{
    return hand >= HandTarget ? 1 : std::min(MaximumRefill, HandTarget - hand);
}

int BoundStat(int value)
{
    return std::clamp(value, 0, StatCap);
}

int Readiness(Unit const& unit)
{
    return BoundStat(unit.Attack) * ReadinessScale / (1 + BoundStat(unit.Countdown));
}

int FieldValue(Unit const& unit, UtilityWeights const& weights)
{
    if (unit.Hp <= 0)
    {
        return 0;
    }
    return weights.Presence + weights.Attack * BoundStat(unit.Attack)
        + weights.Health * BoundStat(unit.Hp) + weights.ExtraBlock * std::clamp(unit.Blocks - 1, 0, 4);
}

int DeckValue(Side const& side, UtilityWeights const& weights)
{
    int const shortage = std::max(0, DrawCount(side.Hand) - side.Deck);
    return 3 * std::min(side.Deck, SafeDrawReserve) - shortage * weights.DrawShortage;
}

UtilityScore Difference(UtilityScore a, UtilityScore const& b)
{
    return {a.Life - b.Life, a.Field - b.Field, a.Readiness - b.Readiness, a.Hand - b.Hand,
            a.Resources - b.Resources, a.Graveyard - b.Graveyard, a.DeckSafety - b.DeckSafety,
            a.Context - b.Context};
}

UtilityScore Value(Board const& board, int seat, UtilityWeights const& weights)
{
    UtilityScore score;
    for (int side = 0; side < static_cast<int>(board.size()); ++side)
    {
        auto const& player = board[side];
        int const sign = side == seat ? 1 : -1;
        score.Life += sign * weights.Life * BoundStat(player.Life);
        score.Hand += sign * weights.Hand * std::min(player.Hand, HandTarget);
        score.Resources += sign * weights.Resource * std::min(player.Resources, ResourceCap);
        score.Graveyard += sign * weights.Graveyard * std::min(player.Grave, GraveyardCap);
        score.DeckSafety += sign * DeckValue(player, weights);
        for (auto const& unit : player.Field)
        {
            score.Field += sign * FieldValue(unit, weights);
            if (unit.Hp > 0)
            {
                score.Readiness += sign * weights.Readiness * Readiness(unit);
            }
        }
    }
    return score;
}

class Estimate
{
public:
    Estimate(PlayerObservation const& observation, std::map<int, Json> const& definitions,
             UtilityWeights const& weights)
        : _state(observation.State), _definitions(definitions), _weights(weights),
          _seat(observation.Seat - 1), _active(_state.value("ActivePlayerId", observation.Seat) - 1),
          _own(_state.at("Players").at(_seat))
    {
        for (int side = 0; side < static_cast<int>(_board.size()); ++side)
        {
            auto const& player = _state.at("Players").at(side);
            auto& model = _board[side];
            model.Life = player.at("Life").get<int>();
            model.Hand = player.at("HandCount").get<int>();
            model.Deck = player.at("DeckCount").get<int>();
            model.Grave = static_cast<int>(Array(player, "Graveyard").size());
            auto const resources = player.find("Resources");
            if (resources == player.end())
            {
                model.Resources = player.value("Ki", 0);
            }
            else
            {
                for (auto const& item : *resources)
                {
                    model.Resources += item.is_number() ? item.get<int>() : item.value("Current", 0);
                }
            }
            for (auto const* zone : {"Hand", "Graveyard", "Exile", "FieldSlots"})
            {
                for (auto const& visible : Array(player, zone))
                {
                    if (visible.is_object())
                    {
                        _instances.emplace(visible.at("Id").get<int>(), visible.at("DefinitionId").get<int>());
                    }
                }
            }
            for (auto const& unit : Array(player, "FieldSlots"))
            {
                if (unit.is_object())
                {
                    model.Field.push_back({unit.at("Id").get<int>(), unit.at("DefinitionId").get<int>(),
                        unit.at("Attack").get<int>(), unit.at("Hp").get<int>(), unit.at("MaxHp").get<int>(),
                        unit.at("AttackCounter").get<int>(), unit.value("MaxBlocks", 1),
                        unit.value("NextDamageShield", 0), unit.value("EffectDamageReductionThisChain", 0),
                        unit.value("PiercingThisRaid", false), unit.value("PreventEffectDamageThisChain", false)});
                }
            }
        }
        for (auto const& item : Array(_state, "Attacks"))
        {
            _attacks.push_back({item.at("AttackerId").get<int>(), item.at("BlockerId").get<int>()});
        }
        for (auto const& unit : _board[_active].Field)
        {
            if (unit.Countdown == 0)
            {
                _ready.push_back({unit.Id, 0});
            }
        }
        _value = Value(_board, _seat, _weights);
        int const winner = _state.value("WinnerPlayerId", 0);
        if (winner != 0)
        {
            _value.Context = winner == observation.Seat ? _weights.Terminal : -_weights.Terminal;
        }
    }

    [[nodiscard]] UtilityScore Current() const { return _value; }

    [[nodiscard]] UtilityScore Action(Json const& proposal) const
    {
        auto const& type = proposal.at("Type").get_ref<std::string const&>();
        if (type == "BeginRaid")
        {
            UtilityScore score;
            // A tempo baseline lets useful main actions happen before attacking.
            // An immediately projected lethal raid takes precedence.
            if (Raid(_board, _ready, true)[1 - _active].Life <= 0)
            {
                score.Context = _weights.Terminal;
            }
            return score;
        }
        if (type == "AssignBlockers")
        {
            auto attacks = _attacks;
            for (auto& attack : attacks)
            {
                for (auto const& pair : proposal.at("Blockers"))
                {
                    if (pair.at("Attacker") == attack.Source)
                    {
                        attack.Blocker = pair.at("Blocker").get<int>();
                    }
                }
            }
            return CombatScore(_board, attacks);
        }
        if (type == "ResolveRaid")
        {
            return CombatScore(_board, _attacks);
        }
        if (type == "PassRaidResponse" || type == "PassSpellResponse")
        {
            return {};
        }

        Board result = _board;
        auto& own = result[_seat];
        int context = 0;
        int const id = proposal.value("CardId", 0);
        auto const& card = Definition(InstanceDefinition(id));
        if (type == "Summon")
        {
            auto const& method = proposal.at("Method").get_ref<std::string const&>();
            Unit summoned = Printed(card, id);
            for (auto const& material : Array(proposal, "Materials"))
            {
                int const payment = material.get<int>();
                if (method == "Devour")
                {
                    if (auto* consumed = Find(own.Field, payment))
                    {
                        auto const base = Printed(Definition(consumed->Definition), payment);
                        summoned.Attack += base.Attack;
                        summoned.MaxHp += base.MaxHp;
                        summoned.Hp += base.MaxHp;
                        consumed->Hp = 0;
                        ++own.Grave;
                    }
                }
                else
                {
                    context += PayMaterial(own, payment);
                }
            }
            if (auto const* choice = Option(_own, "SummonChoices", id, "Method", method))
            {
                own.Resources -= ResourceCost(*choice);
            }
            --own.Hand;
            context -= HandPremium(id) / 2;
            own.Field.push_back(summoned);
            context += TriggerPotential(result, card, "OnSummoned", id);
            if (method == "Necromancy")
            {
                context += TriggerPotential(result, card, "OnNecromancySummoned", id);
            }
            if (method == "Devour")
            {
                context += TriggerPotential(result, card, "OnDevourSummoned", id);
            }
        }
        else if (type == "Manifest")
        {
            if (auto* previous = Find(own.Field, id))
            {
                int const form = proposal.at("DefinitionId").get<int>();
                auto const& transform = Definition(form);
                auto next = Printed(transform, id);
                auto const printed = Printed(card, id);
                next.Attack += previous->Attack - printed.Attack;
                next.MaxHp += previous->MaxHp - printed.MaxHp;
                next.Hp = next.MaxHp - (previous->MaxHp - previous->Hp);
                next.Countdown = std::max(0, previous->Countdown - 1);
                next.Shield = previous->Shield;
                *previous = next;
                for (auto const& option : Array(_own, "ManifestChoices"))
                {
                    if (option.at("CardId") == id && option.at("DefinitionId") == form)
                    {
                        own.Resources -= ResourceCost(option);
                        break;
                    }
                }
                context += TriggerPotential(result, transform, "OnManifested", id);
            }
        }
        else if (type == "ChooseEffect")
        {
            auto const& selection = _state.at("PendingSelection");
            auto const targets = Targets(proposal);
            if (!targets.empty())
            {
                int const source = selection.value("SourceCardId", 0);
                auto const& definition = Definition(InstanceDefinition(source));
                for (auto const& effect : Array(definition, "Effects"))
                {
                    if (effect.at("Id") == selection.at("EffectId") && effect.at("Trigger") == selection.at("Trigger"))
                    {
                        context += ApplyEffect(result, effect, source, targets, &selection);
                        break;
                    }
                }
            }
        }
        else if (type == "ActivateMainSpell")
        {
            context += PaySpell(own, proposal, id, _own, "MainSpellOptions");
            auto const targets = Targets(proposal);
            for (auto const& effect : Array(card, "Effects"))
            {
                context += targets.empty() ? EffectPotential(result, effect, id, &Array(proposal, "Costs")) :
                    ApplyEffect(result, effect, id, targets);
            }
        }
        else if (type == "Postpone")
        {
            auto attacks = _ready;
            std::erase_if(attacks, [&](Attack const& attack) { return attack.Source == id; });
            context = CombatScore(_board, attacks, true).Total() - CombatScore(_board, _ready, true).Total();
            --own.Resources;
            if (auto* unit = Find(own.Field, id))
            {
                unit->Countdown = 1;
            }
        }
        else if (type == "Redraw")
        {
            // Average unknown replacement quality is fixed, with urgency from
            // visible lack of development. No deck definitions/order are sampled.
            int const available = static_cast<int>(Array(_own, "SummonChoices").size());
            for (auto const& selected : proposal.at("Cards"))
            {
                context += (available == 0 && own.Field.empty() ? 14 : 2) - HandPremium(selected.get<int>());
            }
            --own.Resources;
            if (own.Deck < SafeDrawReserve)
            {
                context -= SafeDrawReserve - own.Deck;
            }
        }
        else if (type.starts_with("Respond"))
        {
            return Response(proposal, type, id, card);
        }
        auto score = Difference(Value(result, _seat, _weights), _value);
        score.Context += context;
        if (result[_seat].Life <= 0 && _board[_seat].Life > 0)
        {
            score.Context -= _weights.Terminal;
        }
        return score;
    }

private:
    Json const& Definition(int id) const
    {
        auto const found = _definitions.find(id);
        return found == _definitions.end() ? EmptyObject : found->second;
    }

    int InstanceDefinition(int id) const
    {
        auto const found = _instances.find(id);
        return found == _instances.end() ? 0 : found->second;
    }

    static Unit Printed(Json const& def, int id)
    {
        int const hp = def.value("MaxHp", 0);
        Unit unit{id, def.value("Id", 0), def.value("Attack", 0), hp, hp, def.value("AttackInterval", 1)};
        for (auto const& effect : Array(def, "Effects"))
        {
            for (auto const& action : Array(effect, "Actions"))
            {
                if (effect.at("Trigger") == "Passive" && action.at("Operation") == "IncreaseMaxBlocks")
                {
                    unit.Blocks = action.value("Value", 1);
                }
            }
        }
        return unit;
    }

    int HandPremium(int id) const
    {
        auto const& card = Definition(InstanceDefinition(id));
        auto const unit = Printed(card, id);
        if (unit.Hp == 0)
        {
            return card.empty() ? 0 : 5;
        }
        bool const normal = std::any_of(Array(card, "SummonMethods").begin(), Array(card, "SummonMethods").end(),
                                       [](Json const& method) { return method == "Normal"; });
        return (normal ? 7 : 0) + BoundStat(unit.Attack + unit.Hp) + Readiness(unit) / 2;
    }

    static Json const* Option(Json const& player, char const* key, int id,
                              char const* field = "Type", std::string_view value = {})
    {
        for (auto const& entry : Array(player, key))
        {
            if (entry.at("CardId") == id && (value.empty() || entry.value(field, std::string()) == value))
            {
                return &entry;
            }
        }
        return nullptr;
    }

    static int ResourceCost(Json const& option)
    {
        int total = option.value("KiCost", 0);
        if (auto const costs = option.find("ResourceCosts"); costs != option.end())
        {
            for (auto const& cost : *costs)
            {
                total += cost.get<int>();
            }
        }
        return total;
    }

    int PayMaterial(Side& side, int id) const
    {
        if (!FindCard(Array(_own, "Hand"), id).empty())
        {
            --side.Hand;
            ++side.Grave;
            return -HandPremium(id);
        }
        if (!FindCard(Array(_own, "Graveyard"), id).empty())
        {
            --side.Grave;
            auto const unit = Printed(Definition(InstanceDefinition(id)), id);
            return -(unit.Attack + unit.Hp) / 2;
        }
        return 0;
    }

    int PaySpell(Side& side, Json const& action, int id, Json const& owner, char const* options) const
    {
        if (!FindCard(Array(_own, "Hand"), id).empty())
        {
            --side.Hand;
            ++side.Grave;
        }
        int context = -HandPremium(id) / 2;
        for (auto const& cost : Array(action, "Costs"))
        {
            context += PayMaterial(side, cost.get<int>());
        }
        if (int const payment = action.value("CostId", 0); payment != 0)
        {
            context += PayMaterial(side, payment);
        }
        if (auto const* option = Option(owner, options, id, "Type",
                                        std::string_view(options) == "ResponseOptions"
                                            ? action.at("Type").get_ref<std::string const&>() : std::string_view{}))
        {
            side.Resources -= ResourceCost(*option);
        }
        return context;
    }

    static std::vector<int> Targets(Json const& action)
    {
        std::vector<int> result;
        for (auto const& id : Array(action, "TargetIds"))
        {
            result.push_back(id.get<int>());
        }
        for (auto const* key : {"TargetId", "SecondaryTargetId"})
        {
            if (int const id = action.value(key, 0); id != 0)
            {
                result.push_back(id);
            }
        }
        return result;
    }

    int ApplyEffect(Board& board, Json const& effect, int source, std::vector<int> const& targets,
                    Json const* selection = nullptr) const
    {
        auto& own = board[_seat];
        auto& enemy = board[1 - _seat];
        int context = 0;
        int const primary = targets.empty() ? 0 : targets.front();
        for (auto const& action : Array(effect, "Actions"))
        {
            auto const& operation = action.at("Operation").get_ref<std::string const&>();
            auto const target = action.value("Target", std::string());
            if (operation == "Mill")
            {
                int const moved = std::min(own.Deck, action.value("Count", 0));
                own.Deck -= moved;
                own.Grave += moved;
            }
            else if (operation == "ModifyResource")
            {
                own.Resources += action.value("Delta", 0);
            }
            else if (operation == "DealDamage" && target == "FriendlyPlayer")
            {
                own.Life -= action.value("Amount", 0);
            }
            else if (operation == "Salvage" || operation == "SpecialSummon")
            {
                if (!FindCard(Array(_own, "Graveyard"), primary).empty())
                {
                    --own.Grave;
                    if (operation == "Salvage")
                    {
                        ++own.Hand;
                        context += HandPremium(primary);
                    }
                    else
                    {
                        own.Field.push_back(Printed(Definition(InstanceDefinition(primary)), primary));
                    }
                }
            }
            else if (operation == "LookAndChoose" || operation == "SearchDeck")
            {
                if (primary != 0 && own.Deck > 0)
                {
                    --own.Deck;
                    ++own.Hand;
                    if (selection != nullptr)
                    {
                        auto const& chosen = FindCard(Array(*selection, "CandidateCards"), primary);
                        auto const unit = Printed(Definition(chosen.value("DefinitionId", 0)), primary);
                        context += BoundStat(unit.Attack + unit.Hp) + Readiness(unit);
                    }
                }
            }
            else if (operation == "IgnoreOneManifestCondition")
            {
                for (auto const& unit : own.Field)
                {
                    if (!Array(Definition(unit.Definition), "AllowedManifestations").empty())
                    {
                        context += 8;
                        break;
                    }
                }
            }
            else
            {
                std::vector<int> selected;
                if (target == "Self")
                {
                    selected.push_back(source);
                }
                else if (target == "DistinctFriendlyMonsters")
                {
                    selected = targets;
                }
                else
                {
                    selected.push_back(primary);
                }
                for (int id : selected)
                {
                    auto* unit = Find(own.Field, id);
                    if (unit == nullptr)
                    {
                        unit = Find(enemy.Field, id);
                    }
                    if (unit == nullptr || unit->Hp <= 0)
                    {
                        continue;
                    }
                    if (operation == "ModifyCountdown" || operation == "SetCountdown")
                    {
                        if (auto const condition = action.find("Condition"); condition != action.end())
                        {
                            if (condition->contains("DevouredMaterialDamageAtLeast") ||
                                (condition->contains("FriendlyWoundedMonsterExists") &&
                                    std::none_of(own.Field.begin(), own.Field.end(), [](Unit const& ally)
                                    {
                                        return ally.Hp > 0 && ally.Hp < ally.MaxHp;
                                    })))
                            {
                                continue;
                            }
                        }
                        unit->Countdown = std::max(0, action.value("Value", unit->Countdown + action.value("Delta", 0)));
                    }
                    else if (operation == "HealAccumulatedDamage")
                    {
                        unit->Hp = std::min(unit->MaxHp, unit->Hp + action.value("Amount", 0));
                    }
                    else if (operation == "DealDamage" && !unit->EffectImmune)
                    {
                        int amount = action.value("Amount", 0);
                        if (action.contains("AmountFrom") && targets.size() == 2)
                        {
                            auto const& donor = Find(std::as_const(own.Field), targets[1]);
                            amount = std::min(action.at("AmountFrom").value("Maximum", 0),
                                              donor.MaxHp - donor.Hp);
                        }
                        unit->Hp -= std::max(0, amount - unit->EffectReduction);
                    }
                    else if (operation == "ReduceDamage")
                    {
                        context += std::min(action.value("Amount", 0), unit->Hp) * _weights.Health / 2;
                    }
                }
            }
        }
        return context;
    }

    int EffectPotential(Board const& board, Json const& effect, int source,
                        Json const* paid = nullptr) const
    {
        auto const& actions = Array(effect, "Actions");
        if (actions.empty())
        {
            return 0;
        }
        auto const actual = Value(board, _seat, _weights);
        auto changed = board;
        int estimate = ApplyEffect(changed, effect, source, {}) + Difference(Value(changed, _seat, _weights), actual).Total();
        auto const& action = actions.front().at("Operation") == "Mill" ? actions.back() : actions.front();
        auto const op = action.at("Operation").get<std::string>();
        auto const target = action.value("Target", std::string());
        if (op == "LookAndChoose" || op == "SearchDeck")
        {
            return board[_seat].Deck > DrawCount(board[_seat].Hand) ? _weights.Hand + 12 : 0;
        }
        if (op == "Salvage" || op == "SpecialSummon")
        {
            if (op == "SpecialSummon" && std::count_if(board[_seat].Field.begin(), board[_seat].Field.end(),
                    [](Unit const& unit) { return unit.Hp > 0; }) >= 5)
            {
                return 0;
            }
            int best = 0;
            int eligible = 0;
            for (auto const& candidate : Array(_own, "Graveyard"))
            {
                auto const defId = candidate.at("DefinitionId").get<int>();
                auto const& def = Definition(defId);
                auto const& archetype = action.value("RequiredArchetype", std::string());
                auto const& groups = Array(def, "Archetypes");
                if ((paid != nullptr && action.value("ExcludePaidCostCards", false) &&
                        std::find(paid->begin(), paid->end(), candidate.at("Id")) != paid->end()) ||
                    def.value("Type", std::string()) != action.value("CardType", std::string("Monster")) ||
                    def.value("Attack", 0) > action.value("MaxPrintedAttack", StatCap) ||
                    (!archetype.empty() && std::find(groups.begin(), groups.end(), archetype) == groups.end()))
                {
                    continue;
                }
                ++eligible;
                changed = board;
                auto const gain = ApplyEffect(changed, effect, source, {candidate.at("Id").get<int>()});
                best = std::max(best, gain + Difference(Value(changed, _seat, _weights), actual).Total());
            }
            auto const condition = action.find("Condition");
            if (condition != action.end() && eligible < std::max(
                    condition->value("GraveyardArchetypeCountAtLeast", 0),
                    condition->value("GraveyardCardTypeCountAtLeast", 0)))
            {
                return 0;
            }
            return best;
        }
        if (target == "FriendlyMonster" || target == "OtherFriendlyMonster" || target == "EnemyMonster" ||
            target == "DistinctFriendlyMonsters")
        {
            auto const side = target == "EnemyMonster" ? 1 - _seat : _seat;
            for (auto const& unit : board[side].Field)
            {
                if (unit.Hp <= 0 || (target == "OtherFriendlyMonster" && unit.Id == source))
                {
                    continue;
                }
                changed = board;
                auto const gain = ApplyEffect(changed, effect, source, {unit.Id});
                estimate = std::max(estimate, gain + Difference(Value(changed, _seat, _weights), actual).Total());
            }
        }
        return estimate;
    }

    int TriggerPotential(Board const& board, Json const& card, char const* trigger, int source) const
    {
        int value = 0;
        for (auto const& effect : Array(card, "Effects"))
        {
            if (effect.at("Trigger") == trigger)
            {
                // Discount queued effects whose availability or target may change.
                value += EffectPotential(board, effect, source) / 2;
            }
        }
        return value;
    }

    bool CombatCondition(Side const& owner, Unit const& unit, Json const& action, int side) const
    {
        auto const condition = action.find("Condition");
        if (condition == action.end())
        {
            return true;
        }
        if (condition->contains("AccumulatedDamageAtLeast"))
        {
            return unit.MaxHp - unit.Hp >= condition->at("AccumulatedDamageAtLeast").get<int>();
        }
        if (condition->contains("FriendlyGraveyardArchetypeCountAtLeast"))
        {
            auto const archetype = condition->at("Archetype");
            auto const& player = _state.at("Players").at(side);
            auto const& grave = Array(player, "Graveyard");
            auto const count = std::count_if(grave.begin(), grave.end(), [&](Json const& card)
            {
                auto const& tags = Array(Definition(card.at("DefinitionId").get<int>()), "Archetypes");
                return std::find(tags.begin(), tags.end(), archetype) != tags.end();
            });
            return owner.Grave > 0 && count >= condition->at("FriendlyGraveyardArchetypeCountAtLeast").get<int>();
        }
        return false;
    }

    void Clash(Board& board, Attack const& attack) const
    {
        auto& attacking = board[_active];
        auto& defending = board[1 - _active];
        auto* source = Find(attacking.Field, attack.Source);
        if (source == nullptr || source->Hp <= 0)
        {
            return;
        }
        int strength = source->Attack + source->RaidAttack;
        bool piercing = source->Piercing;
        for (auto const& effect : Array(Definition(source->Definition), "Effects"))
        {
            if (effect.at("Trigger") != "OnRaid")
            {
                continue;
            }
            for (auto const& action : Array(effect, "Actions"))
            {
                if (CombatCondition(attacking, *source, action, _active))
                {
                    if (action.at("Operation") == "ModifyAttack")
                    {
                        strength += action.value("Delta", 0);
                    }
                    if (action.at("Operation") == "GrantPiercing" && !action.contains("OptionalCost"))
                    {
                        piercing = true;
                    }
                }
            }
        }
        if (attack.Blocker == 0)
        {
            defending.Life -= std::max(0, strength);
        }
        else if (auto* blocker = Find(defending.Field, attack.Blocker); blocker != nullptr && blocker->Hp > 0)
        {
            int reduction = 0;
            for (auto const& effect : Array(Definition(blocker->Definition), "Effects"))
            {
                if (effect.at("Trigger") != "OnAssignedAsBlocker")
                {
                    continue;
                }
                for (auto const& action : Array(effect, "Actions"))
                {
                    if (CombatCondition(defending, *blocker, action, 1 - _active))
                    {
                        if (action.at("Operation") == "ReduceDamage")
                        {
                            reduction += action.value("Amount", 0);
                        }
                        else if (action.at("Operation") == "ModifyAttack")
                        {
                            strength += action.value("Delta", 0);
                        }
                    }
                }
            }
            int const incoming = std::max(0, strength - reduction);
            int const actual = std::max(0, incoming - blocker->Shield);
            if (incoming > 0)
            {
                blocker->Shield = 0;
            }
            if (blocker->Attack > 0)
            {
                source->Hp -= std::max(0, blocker->Attack - source->Shield);
                source->Shield = 0;
            }
            if (piercing)
            {
                defending.Life -= std::max(0, actual - blocker->Hp);
            }
            blocker->Hp -= actual;
        }
        source->Countdown = Definition(source->Definition).value("AttackInterval", 1);
    }

    Board Raid(Board board, Attacks const& attacks, bool guessBlocks) const
    {
        for (auto attack : attacks)
        {
            if (guessBlocks)
            {
                auto direct = board;
                Clash(direct, attack);
                auto defenderSeat = 1 - _active;
                auto utility = [&](Board const& position)
                {
                    return Value(position, defenderSeat, _weights).Total()
                        - (position[defenderSeat].Life <= 0 ? _weights.Terminal : 0);
                };
                int best = utility(direct);
                for (auto const& unit : board[defenderSeat].Field)
                {
                    if (unit.Hp <= 0 || unit.Blocked >= unit.Blocks)
                    {
                        continue;
                    }
                    auto blocked = board;
                    Clash(blocked, {attack.Source, unit.Id});
                    int const score = utility(blocked);
                    if (score > best)
                    {
                        best = score;
                        attack.Blocker = unit.Id;
                    }
                }
                if (auto* unit = Find(board[defenderSeat].Field, attack.Blocker))
                {
                    ++unit->Blocked;
                }
            }
            Clash(board, attack);
            if (board[1 - _active].Life <= 0)
            {
                break;
            }
        }
        return board;
    }

    UtilityScore CombatScore(Board const& board, Attacks const& attacks, bool guess = false) const
    {
        auto const end = Raid(board, attacks, guess);
        auto delta = Difference(Value(end, _seat, _weights), _value);
        if (end[1 - _active].Life <= 0)
        {
            delta.Context += _active == _seat ? _weights.Terminal : -_weights.Terminal;
        }
        return delta;
    }

    UtilityScore Response(Json const& action, std::string_view type, int id, Json const& card) const
    {
        auto board = _board;
        auto& own = board[_seat];
        int context = PaySpell(own, action, id, _state, "ResponseOptions");
        auto attacks = _attacks;
        int const target = action.value("TargetId", 0);
        if (type == "RespondWithNegation")
        {
            auto const& chain = Array(_state, "ResponseStack");
            if (!chain.empty() && chain.back().at("Controller") != _seat + 1)
            {
                auto const& top = Definition(chain.back().at("Card").at("DefinitionId").get<int>());
                for (auto const& effect : Array(top, "Effects"))
                {
                    for (auto const& op : Array(effect, "Actions"))
                    {
                        auto const& name = op.at("Operation");
                        if (name == "DealDamage" && op.value("Target", std::string()) != "FriendlyPlayer")
                        {
                            context += _weights.Life * op.value("Amount", 1) / 2;
                        }
                        else if (name == "NegateSpellEffect" || name == "SpecialSummon")
                        {
                            context += _weights.Presence;
                        }
                    }
                }
            }
        }
        else if (type == "RespondWithPiercing")
        {
            if (auto* unit = Find(own.Field, id))
            {
                unit->Piercing = true;
            }
        }
        else
        {
            for (auto const& effect : Array(card, "Effects"))
            {
                for (auto const& op : Array(effect, "Actions"))
                {
                    auto const& name = op.at("Operation");
                    if (name == "ReassignBlocker")
                    {
                        for (auto& attack : attacks)
                        {
                            if (attack.Source == target)
                            {
                                attack.Blocker = action.value("ReplacementBlocker", attack.Blocker);
                            }
                        }
                    }
                    else if (name == "ModifyAttack")
                    {
                        if (auto* attacker = Find(board[_active].Field, target))
                        {
                            attacker->RaidAttack += op.value("Delta", 0);
                        }
                    }
                    else if (name == "ReduceDamage")
                    {
                        int const amount = op.value("Amount", 0);
                        if (op.at("Target") == "AllFriendlyAssignedBlockers")
                        {
                            for (auto& unit : own.Field)
                            {
                                if (std::any_of(attacks.begin(), attacks.end(), [&](Attack const& attack)
                                    { return attack.Blocker == unit.Id; }))
                                {
                                    unit.Shield += amount;
                                }
                            }
                        }
                        else
                        {
                            int const replacement = action.value("ReplacementBlocker", 0);
                            if (auto* unit = Find(own.Field, replacement != 0 ? replacement : target))
                            {
                                unit->Shield += amount;
                            }
                        }
                    }
                    else if (name == "GrantPiercing")
                    {
                        if (auto* attacker = Find(board[_active].Field, target))
                        {
                            attacker->Piercing = true;
                        }
                    }
                    else if (name == "PreventEffectDamage")
                    {
                        if (auto const& unit = Find(std::as_const(own.Field), target); unit.Id != 0)
                        {
                            auto const& chain = Array(_state, "ResponseStack");
                            if (!chain.empty())
                            {
                                auto const& top = Definition(chain.back().at("Card").at("DefinitionId").get<int>());
                                for (auto const& incoming : Array(top, "Effects"))
                                {
                                    for (auto const& damage : Array(incoming, "Actions"))
                                    {
                                        if (damage.at("Operation") == "DealDamage" &&
                                            damage.value("Target", std::string()) == "EnemyMonster")
                                        {
                                            context += FieldValue(unit, _weights) / 2;
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            }
        }
        auto score = attacks.empty()
            ? Difference(Value(board, _seat, _weights), _value)
            : Difference(CombatScore(board, attacks), CombatScore(_board, _attacks));
        score.Context += context;
        return score;
    }

    Json const& _state;
    std::map<int, Json> const& _definitions;
    UtilityWeights const& _weights;
    int _seat;
    int _active;
    Json const& _own;
    Board _board;
    std::map<int, int> _instances;
    Attacks _attacks;
    Attacks _ready;
    UtilityScore _value;
};
}

int UtilityScore::Total() const
{
    return Life + Field + Readiness + Hand + Resources + Graveyard + DeckSafety + Context;
}

UtilityEvaluator::UtilityEvaluator(Json const& publicCards, UtilityWeights weights) : _weights(weights)
{
    for (auto const& card : publicCards)
    {
        _definitions.emplace(card.at("Id").get<int>(), card);
    }
}

UtilityScore UtilityEvaluator::Evaluate(PlayerObservation const& observation) const
{
    return Estimate(observation, _definitions, _weights).Current();
}

std::vector<UtilityScore> UtilityEvaluator::EstimateActions(
    PlayerObservation const& observation, std::span<Json const> proposals) const
{
    Estimate estimate(observation, _definitions, _weights);
    std::vector<UtilityScore> scores;
    scores.reserve(proposals.size());
    for (auto const& proposal : proposals)
    {
        scores.push_back(estimate.Action(proposal));
    }
    return scores;
}

GreedyAgent::GreedyAgent(UtilityEvaluator const& evaluator, std::size_t diagnosticLimit)
    : _evaluator(evaluator), _diagnosticLimit(diagnosticLimit)
{
}

std::vector<std::size_t> GreedyAgent::Rank(PlayerObservation const& observation, std::span<Json const> proposals)
{
    if (proposals.size() <= 1 && _diagnostics.size() >= _diagnosticLimit)
    {
        return proposals.empty() ? std::vector<std::size_t>{} : std::vector<std::size_t>{0};
    }
    auto const scores = _evaluator.EstimateActions(observation, proposals);
    std::vector<std::size_t> order(scores.size());
    std::iota(order.begin(), order.end(), std::size_t{0});
    std::stable_sort(order.begin(), order.end(), [&](std::size_t left, std::size_t right)
    {
        return scores[left].Total() > scores[right].Total();
    });
    if (_diagnostics.size() < _diagnosticLimit)
    {
        Json ranked = Json::array();
        for (std::size_t i = 0; i < std::min(DiagnosticCandidates, order.size()); ++i)
        {
            auto const index = order[i];
            auto const& score = scores[index];
            ranked.push_back({{"proposal", proposals[index]}, {"utility", score.Total()},
                {"life", score.Life}, {"field", score.Field}, {"readiness", score.Readiness},
                {"hand", score.Hand}, {"resources", score.Resources}, {"graveyard", score.Graveyard},
                {"deckSafety", score.DeckSafety}, {"context", score.Context}});
        }
        _diagnostics.push_back({{"turn", observation.State.at("TurnNumber")},
                                {"phase", observation.State.at("Phase")}, {"topCandidates", std::move(ranked)}});
    }
    return order;
}
}
