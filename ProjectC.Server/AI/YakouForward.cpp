#include "YakouForward.hpp"

#include "YakouPrototype.hpp"

#include <algorithm>
#include <iterator>
#include <optional>
#include <utility>

namespace ProjectC::AI
{
namespace
{
using Network::YakouParseTypedCost;
using Network::YakouRequiredCost;
using Network::YakouResourceAmounts;
using Network::ValidateYakouExactSelection;

constexpr std::size_t PaymentsPerMethod = 8;
constexpr int MaximumProjectedEffects = 16;

Json& Owner(ForwardPosition& node)
{
    return node.View.State.at("Players").at(node.View.Seat - 1);
}

Json const& Owner(ForwardPosition const& node)
{
    return node.View.State.at("Players").at(node.View.Seat - 1);
}

int Id(Json const& card)
{
    return card.is_object() ? card.at("Id").get<int>() : 0;
}

auto Find(Json& cards, int id)
{
    return std::find_if(cards.begin(), cards.end(), [&](Json const& card) { return Id(card) == id; });
}

auto Find(Json const& cards, int id)
{
    return std::find_if(cards.begin(), cards.end(), [&](Json const& card) { return Id(card) == id; });
}

Json const* Source(Json const& owner, int id)
{
    for (auto const* zone : {"FieldSlots", "Graveyard", "Hand", "Exile"})
    {
        auto const& cards = owner.at(zone);
        if (auto const found = Find(cards, id); found != cards.end())
        {
            return &*found;
        }
    }
    return nullptr;
}

std::vector<int> Ids(Json const& cards, int omitted = 0)
{
    std::vector<int> ids;
    for (auto const& card : cards)
    {
        if (int const id = Id(card); id != 0 && id != omitted)
        {
            ids.push_back(id);
        }
    }
    return ids;
}

Json const& PaymentZone(Json const& owner, std::string const& zone)
{
    if (zone == "FriendlyField")
    {
        return owner.at("FieldSlots");
    }
    if (zone == "FriendlyGraveyard")
    {
        return owner.at("Graveyard");
    }
    return owner.at("Hand");
}

bool HasArchetype(Json const& card, std::string const& name)
{
    auto const& tags = card.at("Archetypes");
    return std::find(tags.begin(), tags.end(), name) != tags.end();
}

int Blocks(Json const& card)
{
    for (auto const& effect : card.at("Effects"))
    {
        if (effect.at("Trigger") == "Passive")
        {
            for (auto const& action : effect.at("Actions"))
            {
                if (action.at("Operation") == "IncreaseMaxBlocks")
                {
                    return action.at("Value").get<int>();
                }
            }
        }
    }
    return 1;
}

Json PrintedUnit(Json const& card, int instance, int attack, int hp, int countdown, bool devour = false)
{
    return {{"Id", instance}, {"DefinitionId", card.at("Id")}, {"Attack", attack},
            {"Hp", hp}, {"MaxHp", hp}, {"AttackCounter", countdown},
            {"MaxBlocks", Blocks(card)}, {"WasDevourSummoned", devour}};
}

bool CanPay(Json const& owner, YakouResourceAmounts const& cost)
{
    for (auto const& [id, sum] : cost)
    {
        if (owner.contains("Resources") && owner.at("Resources").contains(id))
        {
            if (owner.at("Resources").at(id).at("Current").get<int>() < sum)
            {
                return false;
            }
        }
        else if (owner.contains("Resources") || id != "Ki" || owner.at("Ki").get<int>() < sum)
        {
            return false;
        }
    }
    return true;
}

void Pay(Json& owner, YakouResourceAmounts const& cost)
{
    for (auto const& [id, sum] : cost)
    {
        if (owner.contains("Resources"))
        {
            auto& current = owner.at("Resources").at(id).at("Current");
            current = current.get<int>() - sum;
        }
        if (id == "Ki")
        {
            owner["Ki"] = owner.at("Ki").get<int>() - sum;
        }
    }
}

YakouResourceAmounts ManifestCost(Json const& form)
{
    auto const& cost = form.at("SummonCostJson").at("Manifestation");
    return cost.contains("Costs") ? YakouParseTypedCost(cost.at("Costs")).Resources
                                  : YakouResourceAmounts{{"Ki", cost.at("Ki").get<int>()}};
}

Json& Uses(Json& owner, ProjectedTrigger const& trigger)
{
    auto& history = owner.at("PlanningEffectUses");
    for (auto& use : history)
    {
        if (use.at("NameKey") == trigger.Card->at("NameKey") && use.at("EffectId") == trigger.Effect->at("Id"))
        {
            return use.at("Count");
        }
    }
    history.push_back({{"NameKey", trigger.Card->at("NameKey")}, {"EffectId", trigger.Effect->at("Id")},
                       {"Count", 0}});
    return history.back().at("Count");
}

std::vector<std::vector<int>> Payments(std::vector<int> const& ids, std::size_t count)
{
    std::vector<std::vector<int>> results;
    std::vector<int> selected;
    auto collect = [&](auto&& self, std::size_t start) -> void
    {
        if (selected.size() == count)
        {
            results.push_back(selected);
            return;
        }
        auto const remaining = count - selected.size();
        for (std::size_t i = start; i + remaining <= ids.size() && results.size() < PaymentsPerMethod; ++i)
        {
            selected.push_back(ids[i]);
            self(self, i + 1);
            selected.pop_back();
        }
    };
    collect(collect, 0);
    return results;
}

std::optional<int> Slot(Json const& field, std::vector<int> const& devour)
{
    for (std::size_t i = 0; i < field.size(); ++i)
    {
        if (field[i].is_null() || std::ranges::find(devour, Id(field[i])) != devour.end())
        {
            return static_cast<int>(i);
        }
    }
    return std::nullopt;
}

bool Automatic(std::string const& operation, std::string const& target)
{
    return operation == "Mill" || operation == "ModifyResource" || target == "Self" ||
           target == "DevouringMonster";
}

bool Supported(std::string const& operation)
{
    return operation == "Mill" || operation == "ModifyResource" ||
           operation == "ModifyCountdown" || operation == "SetCountdown" ||
           operation == "HealAccumulatedDamage" || operation == "Salvage" ||
           operation == "ReduceDamage";
}
}

char const* BoundaryName(SearchBoundary boundary)
{
    switch (boundary)
    {
        case SearchBoundary::Open: return "Open";
        case SearchBoundary::OtherDecision: return "OtherDecision";
        case SearchBoundary::HiddenInformation: return "HiddenInformation";
        case SearchBoundary::Unsupported: return "Unsupported";
        case SearchBoundary::Invalid: return "Invalid";
        case SearchBoundary::Finished: return "Finished";
    }
    return "Invalid";
}

ForwardModel::ForwardModel(Json const& publicCards)
{
    for (auto const& card : publicCards)
    {
        _definitions.emplace(card.at("Id").get<int>(), card);
    }
}

Json const* ForwardModel::Definition(int id) const
{
    auto const found = _definitions.find(id);
    return found == _definitions.end() ? nullptr : &found->second;
}

ForwardPosition ForwardModel::Root(PlayerObservation const& view) const
{
    ForwardPosition root{view, {}, SearchBoundary::Open, false};
    auto& state = root.View.State;
    // Remove all authoritative choices. At the root only the supplied real
    // proposal list is used. Each descendant regenerates its own choices.
    for (auto const* name : {"DefenseOptions", "ResponseOptions", "ResponseStack", "BattleEvents",
                              "ChainResolution", "LastDeckSearchReveal"})
    {
        state.erase(name);
    }
    for (auto& player : state.at("Players"))
    {
        for (auto const* name : {"SummonChoices", "ManifestChoices", "PaidSpellOptions", "MainSpellOptions"})
        {
            player.erase(name);
        }
    }
    if (state.at("Phase") == "Finished")
    {
        root.Boundary = SearchBoundary::Finished;
    }
    else if (state.at("Phase") == "TurnStart" && state.at("ActivePlayerId") == view.Seat)
    {
        root.Boundary = SearchBoundary::HiddenInformation;
    }
    else if (state.at("PriorityPlayerId") != 0 || state.at("Phase") != "Main" ||
             state.at("ActivePlayerId") != view.Seat)
    {
        root.Boundary = SearchBoundary::OtherDecision;
    }
    else if (!Owner(root).contains("PlanningEffectUses") || state.at("PendingEffectCount").get<int>() > 1)
    {
        root.Boundary = SearchBoundary::Unsupported;
    }
    else if (state.at("PendingEffectCount") == 1)
    {
        root.RootSelection = state.contains("PendingSelection") && state.at("PendingSelection").at("Status") == "Ready";
        if (!root.RootSelection)
        {
            root.Boundary = SearchBoundary::OtherDecision;
        }
    }
    return root;
}

void ForwardModel::Enqueue(ForwardPosition& node, Json const& card, int instance, char const* event,
                           std::vector<int> const& paid, int related) const
{
    auto& owner = Owner(node);
    for (auto const& effect : card.at("Effects"))
    {
        if (effect.at("Trigger") != event)
        {
            continue;
        }
        ProjectedTrigger trigger{instance, &card, &effect, paid, related};
        int const limit = effect.value("PerTurnLimit", 0);
        if (limit == 0 || Uses(owner, trigger) < limit)
        {
            node.Triggers.push_back(std::move(trigger));
        }
    }
}

bool ForwardModel::Summon(ForwardPosition& node, Json const& action) const
{
    auto& owner = Owner(node);
    auto& hand = owner.at("Hand");
    auto& field = owner.at("FieldSlots");
    int const instance = action.at("CardId").get<int>();
    int const slot = action.at("Slot").get<int>();
    auto const source = Find(hand, instance);
    if (source == hand.end() || slot < 0 || slot >= static_cast<int>(field.size()))
    {
        return false;
    }
    auto const* card = Definition(source->at("DefinitionId").get<int>());
    auto const method = action.at("Method").get<std::string>();
    auto const& methods = card->at("SummonMethods");
    if (std::find(methods.begin(), methods.end(), method) == methods.end() ||
        (method == "Normal" && owner.at("NormalSummonsUsed") != 0))
    {
        return false;
    }
    auto const cost = YakouRequiredCost(*card, method);
    auto const selected = action.at("Materials").get<std::vector<int>>();
    bool const devour = cost.SourceZone == "FriendlyField";
    bool const necromancy = cost.SourceZone == "FriendlyGraveyard";
    bool const validPayment = cost.ExactCount == 0 ? selected.empty() :
        ValidateYakouExactSelection(Ids(PaymentZone(owner, cost.SourceZone), instance), selected, cost.ExactCount);
    if (!CanPay(owner, cost.Resources) || !validPayment ||
        (!field[slot].is_null() && !(devour && std::ranges::find(selected, Id(field[slot])) != selected.end())))
    {
        return false;
    }

    int attack = card->at("Attack").get<int>();
    int hp = card->at("MaxHp").get<int>();
    for (int payment : selected)
    {
        auto& zone = devour ? field : necromancy ? owner.at("Graveyard") : hand;
        auto material = Find(zone, payment);
        auto const* definition = Definition(material->at("DefinitionId").get<int>());
        if (devour && definition->at("Type") == "Manifestation")
        {
            node.Boundary = SearchBoundary::Unsupported; // Original printed form is absent from the view.
            return true;
        }
        auto item = *material;
        if (devour)
        {
            attack += definition->at("Attack").get<int>();
            hp += definition->at("MaxHp").get<int>();
            *material = nullptr;
        }
        else
        {
            zone.erase(material);
        }
        owner.at(necromancy ? "Exile" : "Graveyard").push_back(std::move(item));
        Enqueue(node, *definition, payment,
                devour ? "OnDevoured" : necromancy ? "OnBanishedForNecromancyCost" : "OnDiscarded", {}, instance);
    }
    hand.erase(Find(hand, instance));
    owner["HandCount"] = hand.size();
    Pay(owner, cost.Resources);
    field[slot] = PrintedUnit(*card, instance, attack, hp, card->at("AttackInterval").get<int>(), devour);
    if (method == "Normal")
    {
        owner["NormalSummonsUsed"] = 1;
    }
    Enqueue(node, *card, instance, "OnSummoned", selected);
    if (devour)
    {
        Enqueue(node, *card, instance, "OnDevourSummoned");
    }
    if (necromancy)
    {
        Enqueue(node, *card, instance, "OnNecromancySummoned");
    }
    return true;
}

bool ForwardModel::ManifestAllowed(Json const& owner, Json const& unit, Json const& form, bool& waiver) const
{
    auto const* base = Definition(unit.at("DefinitionId").get<int>());
    auto const& forms = base->at("AllowedManifestations");
    if (owner.at("ManifestationsUsed") != 0 || base->at("Type") == "Manifestation" ||
        std::find(forms.begin(), forms.end(), form.at("Id")) == forms.end() || !CanPay(owner, ManifestCost(form)))
    {
        return false;
    }
    auto const& condition = form.at("SummonCostJson").at("Manifestation").at("Condition");
    int unmet = 0;
    if (condition.contains("WasDevourSummoned"))
    {
        if (!unit.contains("WasDevourSummoned"))
        {
            return false;
        }
        unmet += unit.at("WasDevourSummoned") != condition.at("WasDevourSummoned");
    }
    auto count = [&](char const* zone, std::string const& archetype, bool monstersOnly)
    {
        auto const& cards = owner.at(zone);
        return std::count_if(cards.begin(), cards.end(), [&](Json const& card)
        {
            auto const* def = Definition(card.at("DefinitionId").get<int>());
            return HasArchetype(*def, archetype) && (!monstersOnly || def->at("Type") == "Monster");
        });
    };
    if (condition.contains("FriendlyGraveyardArchetypeCountAtLeast"))
    {
        unmet += count("Graveyard", condition.at("Archetype").get<std::string>(), false)
                 < condition.at("FriendlyGraveyardArchetypeCountAtLeast").get<int>();
    }
    if (condition.contains("ArchetypeMonsterTotalAcrossZones"))
    {
        auto const& requirement = condition.at("ArchetypeMonsterTotalAcrossZones");
        auto const archetype = requirement.at("Archetype").get<std::string>();
        unmet += count("Graveyard", archetype, true) + count("Exile", archetype, true) < requirement.at("AtLeast").get<int>();
    }
    waiver = unmet == 1 && owner.at("ManifestConditionWaivers").get<int>() > 0;
    return unmet == 0 || waiver;
}

bool ForwardModel::Manifest(ForwardPosition& node, Json const& action) const
{
    auto& owner = Owner(node);
    auto& field = owner.at("FieldSlots");
    int const instance = action.at("CardId").get<int>();
    auto unit = Find(field, instance);
    auto const* form = Definition(action.at("DefinitionId").get<int>());
    bool waiver = false;
    if (unit == field.end() || form == nullptr || !ManifestAllowed(owner, *unit, *form, waiver))
    {
        return false;
    }
    auto const* base = Definition(unit->at("DefinitionId").get<int>());
    int const damage = unit->at("MaxHp").get<int>() - unit->at("Hp").get<int>();
    int const attack = form->at("Attack").get<int>() + unit->at("Attack").get<int>() - base->at("Attack").get<int>();
    int const maxHp = form->at("MaxHp").get<int>() + unit->at("MaxHp").get<int>() - base->at("MaxHp").get<int>();
    Pay(owner, ManifestCost(*form));
    owner["ManifestationsUsed"] = 1;
    if (waiver)
    {
        owner["ManifestConditionWaivers"] = owner.at("ManifestConditionWaivers").get<int>() - 1;
    }
    if (maxHp <= damage)
    {
        *unit = nullptr;
        owner.at("Graveyard").push_back({{"Id", instance}, {"DefinitionId", base->at("Id")}});
        return true;
    }
    int const shield = unit->value("NextDamageShield", 0);
    int const adjustedBlocks = Blocks(*form) + unit->at("MaxBlocks").get<int>() - Blocks(*base);
    *unit = PrintedUnit(*form, instance, attack, maxHp, std::max(0, unit->at("AttackCounter").get<int>() - 1),
                        unit->value("WasDevourSummoned", false));
    (*unit)["Hp"] = maxHp - damage;
    (*unit)["MaxBlocks"] = adjustedBlocks;
    if (shield > 0)
    {
        (*unit)["NextDamageShield"] = shield;
    }
    Enqueue(node, *form, instance, "OnManifested");
    return true;
}

std::vector<int> ForwardModel::Targets(ForwardPosition const& node, ProjectedTrigger const& trigger,
                                       Json const& action) const
{
    auto const& owner = Owner(node);
    std::vector<int> targets;
    if (action.at("Operation") == "Salvage")
    {
        auto const archetype = action.value("RequiredArchetype", std::string());
        for (auto const& item : owner.at("Graveyard"))
        {
            auto const* card = Definition(item.at("DefinitionId").get<int>());
            int const id = Id(item);
            if (card->at("Type") == action.at("CardType") &&
                (archetype.empty() || HasArchetype(*card, archetype)) &&
                (!action.value("ExcludePaidCostCards", false) || std::ranges::find(trigger.Paid, id) == trigger.Paid.end()))
            {
                targets.push_back(id);
            }
        }
        return targets;
    }
    auto const target = action.value("Target", std::string());
    auto const& side = target == "EnemyMonster" ? node.View.State.at("Players").at(2 - node.View.Seat) : owner;
    for (auto const& unit : side.at("FieldSlots"))
    {
        if (unit.is_null())
        {
            continue;
        }
        int const id = Id(unit);
        if ((target == "FriendlyMonster" || target == "EnemyMonster" ||
             (target == "OtherFriendlyMonster" && id != trigger.Source)) &&
            (!action.contains("TargetCondition") || unit.at("Hp") != unit.at("MaxHp")))
        {
            targets.push_back(id);
        }
    }
    return targets;
}

bool ForwardModel::Resolve(ForwardPosition& node, ProjectedTrigger const& trigger, Json const& action, int target) const
{
    auto& owner = Owner(node);
    auto const operation = action.at("Operation").get<std::string>();
    if (operation == "Mill")
    {
        if (owner.at("DeckCount").get<int>() > 0)
        {
            node.Boundary = SearchBoundary::HiddenInformation;
        }
    }
    else if (operation == "ModifyResource")
    {
        auto const name = action.at("ResourceId").get<std::string>();
        int const delta = action.at("Delta").get<int>();
        if (owner.contains("Resources") && owner.at("Resources").contains(name))
        {
            auto& resource = owner.at("Resources").at(name);
            auto const value = resource.at("Current").get<int>() + delta;
            if (value < 0)
            {
                return false;
            }
            resource["Current"] = std::min(value, resource.at("Max").get<int>());
            if (name == "Ki")
            {
                owner["Ki"] = resource.at("Current");
            }
        }
        else if (delta < 0)
        {
            return false;
        }
    }
    else if (target != 0 && operation == "Salvage")
    {
        auto& grave = owner.at("Graveyard");
        auto const card = Find(grave, target);
        if (card == grave.end())
        {
            return false;
        }
        owner.at("Hand").push_back(*card);
        grave.erase(card);
        owner["HandCount"] = owner.at("Hand").size();
    }
    else if (target != 0)
    {
        auto& side = action.value("Target", std::string()) == "EnemyMonster"
            ? node.View.State.at("Players").at(2 - node.View.Seat) : owner;
        auto& field = side.at("FieldSlots");
        auto unit = Find(field, target);
        if (unit == field.end())
        {
            return false;
        }
        if (operation == "ModifyCountdown")
        {
            (*unit)["AttackCounter"] = std::max(0, unit->at("AttackCounter").get<int>() + action.at("Delta").get<int>());
        }
        else if (operation == "SetCountdown")
        {
            (*unit)["AttackCounter"] = action.at("Value");
        }
        else if (operation == "HealAccumulatedDamage")
        {
            (*unit)["Hp"] = std::min(unit->at("MaxHp").get<int>(), unit->at("Hp").get<int>() + action.at("Amount").get<int>());
        }
        else if (operation == "ReduceDamage" && action.value("Duration", std::string()) == "NextDamageEvent")
        {
            (*unit)["NextDamageShield"] = unit->value("NextDamageShield", 0) + action.at("Amount").get<int>();
        }
        else
        {
            return false;
        }
    }
    if ((target != 0 || !action.value("Optional", false)) && trigger.Effect->value("PerTurnLimit", 0) > 0)
    {
        auto& uses = Uses(owner, trigger);
        uses = uses.get<int>() + 1;
    }
    return true;
}

void ForwardModel::AdvanceEffects(ForwardPosition& node) const
{
    auto& state = node.View.State;
    state.erase("PendingSelection");
    int steps = 0;
    while (!node.Triggers.empty() && node.Boundary == SearchBoundary::Open)
    {
        auto const& trigger = node.Triggers.front();
        int const limit = trigger.Effect->value("PerTurnLimit", 0);
        if (limit > 0 && Uses(Owner(node), trigger) >= limit)
        {
            node.Triggers.erase(node.Triggers.begin());
            continue;
        }
        auto const& actions = trigger.Effect->at("Actions");
        if (++steps > MaximumProjectedEffects || actions.size() != 1 ||
            !Supported(actions[0].at("Operation").get<std::string>()) || actions[0].contains("Condition") ||
            (actions[0].at("Operation") == "HealAccumulatedDamage" && actions[0].contains("TargetCondition")))
        {
            node.Boundary = SearchBoundary::Unsupported;
            break;
        }
        auto const& action = actions[0];
        auto const operation = action.at("Operation").get<std::string>();
        auto const target = action.value("Target", std::string());
        if (Automatic(operation, target))
        {
            if (!Resolve(node, trigger, action, target == "Self" ? trigger.Source :
                         target == "DevouringMonster" ? trigger.Related : 0))
            {
                node.Boundary = SearchBoundary::Unsupported;
            }
            node.Triggers.erase(node.Triggers.begin());
            continue;
        }
        auto const targets = Targets(node, trigger, action);
        if (!targets.empty())
        {
            state["PendingSelection"] = {{"SourceCardId", trigger.Source}, {"EffectId", trigger.Effect->at("Id")},
                {"Trigger", trigger.Effect->at("Trigger")}, {"Status", "Ready"}, {"Operation", operation},
                {"MinCount", action.value("Optional", false) ? 0 : 1}, {"MaxCount", 1}, {"Candidates", targets}};
            break;
        }
        // Empty optional choices can still require a real acknowledgement
        // (for example an isolated countdown source). Only this authored
        // Necromancy salvage path guarantees a targetless automatic drain.
        if (operation == "Salvage" && trigger.Effect->at("Trigger") == "OnNecromancySummoned" &&
            action.value("Optional", false))
        {
            node.Triggers.erase(node.Triggers.begin());
            continue;
        }
        node.Boundary = SearchBoundary::Unsupported;
        break;
    }
    state["PendingEffectCount"] = node.Triggers.size();
}

ForwardPosition ForwardModel::Apply(ForwardPosition const& parent, Json const& action) const
{
    ForwardPosition next = parent;
    if (next.Boundary != SearchBoundary::Open)
    {
        return next;
    }
    auto& state = next.View.State;
    auto const& type = action.at("Type").get_ref<std::string const&>();
    if (type == "BeginRaid")
    {
        if (state.contains("PendingSelection"))
        {
            next.Boundary = SearchBoundary::Invalid;
            return next;
        }
        Json attacks = Json::array();
        auto const& field = Owner(next).at("FieldSlots");
        for (std::size_t slot = 0; slot < field.size(); ++slot)
        {
            auto const& unit = field[slot];
            if (unit.is_object() && unit.at("AttackCounter") == 0)
            {
                attacks.push_back({{"AttackerId", Id(unit)}, {"Slot", slot}, {"BlockerId", 0}});
            }
        }
        if (attacks.empty())
        {
            state["Phase"] = "TurnStart";
            state["ActivePlayerId"] = 3 - next.View.Seat;
            state["TurnNumber"] = state.at("TurnNumber").get<int>() + 1;
        }
        else
        {
            state["Phase"] = "AssignBlockers";
            state["Attacks"] = std::move(attacks);
        }
        next.Boundary = SearchBoundary::OtherDecision;
        return next;
    }
    if (type == "ActivateMainSpell")
    {
        next.Boundary = SearchBoundary::OtherDecision;
        return next;
    }
    if (type == "Redraw")
    {
        next.Boundary = SearchBoundary::HiddenInformation;
        return next;
    }
    bool applied = false;
    if (state.contains("PendingSelection"))
    {
        if (type != "ChooseEffect")
        {
            next.Boundary = SearchBoundary::Invalid;
            return next;
        }
        auto const& selection = state.at("PendingSelection");
        int target = action.value("TargetId", 0);
        if (action.contains("TargetIds"))
        {
            auto const& ids = action.at("TargetIds");
            if (ids.size() > 1)
            {
                next.Boundary = SearchBoundary::Unsupported;
                return next;
            }
            target = ids.empty() ? 0 : ids.front().get<int>();
        }
        if (selection.at("MaxCount") != 1 || action.contains("Slot"))
        {
            next.Boundary = SearchBoundary::Unsupported;
            return next;
        }
        auto const& options = selection.at("Candidates");
        if ((target == 0 && selection.at("MinCount") != 0) ||
            (target != 0 && std::find(options.begin(), options.end(), target) == options.end()))
        {
            next.Boundary = SearchBoundary::Invalid;
            return next;
        }
        if (next.RootSelection)
        {
            int const instance = selection.at("SourceCardId").get<int>();
            auto const* source = Source(Owner(next), instance);
            if (source != nullptr)
            {
                auto const* card = Definition(source->at("DefinitionId").get<int>());
                for (auto const& effect : card->at("Effects"))
                {
                    if (effect.at("Id") == selection.at("EffectId") && effect.at("Trigger") == selection.at("Trigger"))
                    {
                        next.Triggers.push_back({instance, card, &effect, {}, 0});
                        break;
                    }
                }
            }
            next.RootSelection = false;
        }
        if (next.Triggers.empty() || next.Triggers.front().Effect->at("Actions").size() != 1)
        {
            next.Boundary = SearchBoundary::Unsupported;
            return next;
        }
        auto trigger = next.Triggers.front();
        auto const& effect = trigger.Effect->at("Actions").front();
        if (!Supported(effect.at("Operation").get<std::string>()))
        {
            next.Boundary = SearchBoundary::Unsupported;
            return next;
        }
        applied = Resolve(next, trigger, effect, target);
        next.Triggers.erase(next.Triggers.begin());
    }
    else if (type == "Summon")
    {
        applied = Summon(next, action);
    }
    else if (type == "Manifest")
    {
        applied = Manifest(next, action);
    }
    else
    {
        next.Boundary = SearchBoundary::Unsupported;
        return next;
    }
    if (!applied)
    {
        next.Boundary = SearchBoundary::Invalid;
    }
    else if (next.Boundary == SearchBoundary::Open)
    {
        AdvanceEffects(next);
    }
    return next;
}

std::vector<Json> ForwardModel::Summons(ForwardPosition const& node, std::size_t limit) const
{
    auto const& owner = Owner(node);
    auto const& field = owner.at("FieldSlots");
    std::vector<Json> actions;
    for (auto const& instance : owner.at("Hand"))
    {
        auto const* card = Definition(instance.at("DefinitionId").get<int>());
        if (card->at("Type") != "Monster")
        {
            continue;
        }
        for (auto const& value : card->at("SummonMethods"))
        {
            auto const method = value.get<std::string>();
            if (method == "Normal" && owner.at("NormalSummonsUsed") != 0)
            {
                continue;
            }
            auto const cost = YakouRequiredCost(*card, method);
            if (!CanPay(owner, cost.Resources))
            {
                continue;
            }
            auto const id = Id(instance);
            auto const options = Payments(Ids(PaymentZone(owner, cost.SourceZone), id), cost.ExactCount);
            for (auto const& selected : options)
            {
                auto const slot = Slot(field, cost.SourceZone == "FriendlyField" ? selected : std::vector<int>{});
                if (slot.has_value())
                {
                    actions.push_back({{"Type", "Summon"}, {"CardId", id}, {"Method", method},
                                       {"Materials", selected}, {"Slot", *slot}});
                    if (actions.size() == limit)
                    {
                        return actions;
                    }
                }
            }
        }
    }
    return actions;
}

std::vector<Json> ForwardModel::Manifestations(ForwardPosition const& node) const
{
    auto const& owner = Owner(node);
    std::vector<Json> result;
    for (auto const& unit : owner.at("FieldSlots"))
    {
        if (!unit.is_object())
        {
            continue;
        }
        auto const* card = Definition(unit.at("DefinitionId").get<int>());
        for (auto const& id : card->at("AllowedManifestations"))
        {
            auto const* form = Definition(id.get<int>());
            bool waiver = false;
            if (ManifestAllowed(owner, unit, *form, waiver))
            {
                result.push_back({{"Type", "Manifest"}, {"CardId", Id(unit)}, {"DefinitionId", id}});
            }
        }
    }
    return result;
}

std::vector<Json> ForwardModel::Candidates(ForwardPosition const& node, std::size_t limit) const
{
    if (limit == 0 || node.Boundary != SearchBoundary::Open || node.RootSelection)
    {
        return {};
    }
    std::vector<Json> actions;
    auto const& state = node.View.State;
    if (state.contains("PendingSelection"))
    {
        auto const& choice = state.at("PendingSelection");
        if (choice.at("MinCount") == 0)
        {
            actions.push_back({{"Type", "ChooseEffect"}, {"TargetIds", Json::array()}});
        }
        for (auto const& target : choice.at("Candidates"))
        {
            if (actions.size() >= limit)
            {
                break;
            }
            actions.push_back({{"Type", "ChooseEffect"}, {"TargetId", target}});
        }
        return actions;
    }
    actions = Manifestations(node);
    if (actions.size() >= limit)
    {
        actions.resize(limit);
        return actions;
    }
    auto summons = Summons(node, limit - actions.size());
    actions.insert(actions.end(), std::make_move_iterator(summons.begin()), std::make_move_iterator(summons.end()));
    return actions;
}
}
