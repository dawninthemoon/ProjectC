#include "YakouAi.hpp"
#include "YakouPrototype.hpp"
#include "YakouRandom.hpp"

#include <algorithm>
#include <numeric>
#include <string>
#include <utility>

namespace ProjectC::AI
{
namespace
{
constexpr std::size_t CombinationLimit = 8;
constexpr std::size_t BlockingLimit = 24;
constexpr std::size_t VariantsPerOption = 64;
constexpr std::size_t MaximumRedrawCards = 3;
using Actions = std::vector<Json>;
using Ids = std::vector<int>;
Json const EmptyArray = Json::array();

Json const& Array(Json const& object, char const* key)
{
    auto const found = object.find(key);
    return found != object.end() ? *found : EmptyArray;
}

Ids IdList(Json const& object, char const* key)
{
    return Array(object, key).get<Ids>();
}

void Combinations(Ids const& candidates, std::size_t count, std::size_t begin,
                  Ids& current, std::vector<Ids>& result)
{
    if (current.size() == count)
    {
        result.push_back(current);
        return;
    }
    auto const remaining = count - current.size();
    for (auto index = begin; index + remaining <= candidates.size() && result.size() < CombinationLimit; ++index)
    {
        current.push_back(candidates[index]);
        Combinations(candidates, count, index + 1, current, result);
        current.pop_back();
    }
}

std::vector<Ids> Combinations(Ids const& candidates, std::size_t count)
{
    std::vector<Ids> result;
    Ids current;
    if (count <= candidates.size())
    {
        Combinations(candidates, count, 0, current, result);
    }
    return result;
}

void AddEffect(Actions& actions, Json const& choice)
{
    if (choice.at("Status") != "Ready" || choice.at("MaxCount") == 0)
    {
        return;
    }

    auto const targets = IdList(choice, "Candidates");
    auto const secondary = IdList(choice, "SecondaryCandidates");
    auto const slots = IdList(choice, "AvailableSlots");
    auto const minimum = choice.at("MinCount").get<std::size_t>();
    auto const maximum = choice.at("MaxCount").get<std::size_t>();
    if (!secondary.empty() || !slots.empty())
    {
        for (int target : targets)
        {
            for (int other : secondary.empty() ? slots : secondary)
            {
                if (actions.size() >= VariantsPerOption)
                {
                    return;
                }
                if (secondary.empty())
                {
                    actions.push_back({{"Type", "ChooseEffect"}, {"TargetId", target}, {"Slot", other}});
                }
                else if (target != other)
                {
                    actions.push_back({{"Type", "ChooseEffect"}, {"TargetIds", {target, other}}});
                }
            }
        }
        if (minimum == 0)
        {
            actions.push_back({{"Type", "ChooseEffect"}, {"TargetIds", EmptyArray}});
        }
        return;
    }

    for (auto count = minimum; count <= std::min(maximum, targets.size()); ++count)
    {
        for (auto const& ids : Combinations(targets, count))
        {
            actions.push_back({{"Type", "ChooseEffect"}, {"TargetIds", ids}});
        }
    }
}

void AddOption(Actions& actions, Json const& option, std::string const& type)
{
    auto const start = actions.size();
    auto targets = IdList(option, "TargetCandidates");
    auto secondary = IdList(option, "SecondaryTargetCandidates");
    auto replacements = IdList(option, "ReplacementCandidates");
    for (auto* ids : {&targets, &secondary, &replacements})
    {
        if (ids->empty())
        {
            ids->push_back(0);
        }
    }
    auto const payments = Combinations(IdList(option, "CostCandidates"), option.value("CostCount", std::size_t{0}));
    for (int target : targets)
    {
        for (int other : secondary)
        {
            for (int replacement : replacements)
            {
                for (auto const& cost : payments)
                {
                    if (actions.size() - start >= VariantsPerOption)
                    {
                        return;
                    }
                    Json command = {{"Type", type}, {"CardId", option.at("CardId")}};
                    if (type == "ActivateMainSpell" || type == "RespondWithRaidTactic" || type == "RespondWithNegation")
                    {
                        command["Costs"] = cost;
                    }
                    if (type == "RespondWithRaidTactic")
                    {
                        command["ReplacementBlocker"] = replacement;
                    }
                    if (type == "RespondWithRaidTactic" || type == "RespondWithRaidShield" ||
                        type == "RespondWithEffectProtection" || target != 0)
                    {
                        command["TargetId"] = target;
                    }
                    if (other != 0)
                    {
                        command["SecondaryTargetId"] = other;
                    }
                    if (type == "RespondWithPiercing" || type == "RespondWithEffectProtection")
                    {
                        if (cost.size() != 1)
                        {
                            continue;
                        }
                        command["CostId"] = cost.front();
                    }
                    actions.push_back(std::move(command));
                }
            }
        }
    }
}

void BlockerDrafts(Actions& actions, Json const& pairs, std::size_t begin, Json& current, Json& capacity)
{
    for (auto index = begin; index < pairs.size() && actions.size() < BlockingLimit; ++index)
    {
        auto const& pair = pairs[index];
        auto const& attacker = pair.at("AttackerId");
        auto const key = std::to_string(pair.at("DefenderId").get<int>());
        auto& available = capacity.at(key).get_ref<Json::number_integer_t&>();
        if (available <= 0 || std::any_of(current.begin(), current.end(), [&](Json const& entry)
            { return entry.at("Attacker") == attacker; }))
        {
            continue;
        }
        --available;
        current.push_back({{"Attacker", attacker}, {"Blocker", pair.at("DefenderId")}});
        actions.push_back({{"Type", "AssignBlockers"}, {"Blockers", current}});
        BlockerDrafts(actions, pairs, index + 1, current, capacity);
        current.erase(current.end() - 1);
        ++available;
    }
}
}

LegalActionProvider::LegalActionProvider(Network::YakouPrototype const& catalog)
{
    for (auto const& card : catalog.Cards.at("Cards"))
    {
        if (card.at("Type") == "Spell" && card.at("Effects").size() == 1 &&
            card.at("Effects").front().value("Timing", std::string("Main")) == "Main" &&
            card.at("SummonCostJson").at("Activation").empty())
        {
            freeMainSpells_.push_back(card.at("Id").get<int>());
        }
    }
}

std::vector<Json> LegalActionProvider::Propose(PlayerObservation const& observation) const
{
    auto const& state = observation.State;
    auto const& phase = state.at("Phase");
    auto const active = state.at("ActivePlayerId").get<int>();
    auto const priority = state.at("PriorityPlayerId").get<int>();
    Actions actions;
    if (phase == "Finished")
    {
        return actions;
    }
    if (priority != 0)
    {
        if (priority == observation.Seat)
        {
            actions.push_back({{"Type", phase == "RaidResponse" ? "PassRaidResponse" : "PassSpellResponse"}});
            for (auto const& option : Array(state, "ResponseOptions"))
            {
                AddOption(actions, option, option.at("Type").get<std::string>());
            }
        }
        return actions;
    }
    if (state.contains("PendingSelection"))
    {
        AddEffect(actions, state.at("PendingSelection"));
        return actions;
    }
    if (state.at("PendingEffectCount") != 0)
    {
        return actions;
    }
    if (phase == "AssignBlockers" && state.contains("DefenseOptions"))
    {
        auto const& defense = state.at("DefenseOptions");
        Json draft = EmptyArray;
        Json capacity = defense.at("DefenderLimits");
        actions.push_back({{"Type", "AssignBlockers"}, {"Blockers", draft}});
        BlockerDrafts(actions, defense.at("AllowedPairs"), 0, draft, capacity);
    }
    else if (phase == "RaidResponse" && observation.Seat != active)
    {
        actions.push_back({{"Type", "ResolveRaid"}});
    }
    else if (observation.Seat == active && phase == "TurnStart")
    {
        actions.push_back({{"Type", "StartTurn"}});
    }
    else if (observation.Seat == active && phase == "Main")
    {
        auto const& own = state.at("Players").at(static_cast<std::size_t>(observation.Seat - 1));
        actions.push_back({{"Type", "BeginRaid"}});
        for (auto const& choice : own.at("SummonChoices"))
        {
            auto const materials = Combinations(IdList(choice, "Candidates"), choice.at("RequiredCount").get<std::size_t>());
            for (auto const& cost : materials)
            {
                for (auto const& slot : choice.at("AvailableSlots"))
                {
                    actions.push_back({{"Type", "Summon"}, {"CardId", choice.at("CardId")},
                        {"Method", choice.at("Method")}, {"Materials", cost}, {"Slot", slot}});
                }
            }
        }
        for (auto const& form : own.at("ManifestChoices"))
        {
            actions.push_back({{"Type", "Manifest"}, {"CardId", form.at("CardId")}, {"DefinitionId", form.at("DefinitionId")}});
        }
        for (auto const& spell : Array(own, "MainSpellOptions"))
        {
            AddOption(actions, spell, "ActivateMainSpell");
        }
        for (auto const& spell : own.at("PaidSpellOptions"))
        {
            // Alpha 02 mirrors typed paid spells into this legacy UI field.
            if (std::none_of(Array(own, "MainSpellOptions").begin(), Array(own, "MainSpellOptions").end(), [&](Json const& typed)
                { return typed.at("CardId") == spell.at("CardId"); }))
            {
                AddOption(actions, spell, "ActivateMainSpell");
            }
        }
        Ids hand;
        for (auto const& card : own.at("Hand"))
        {
            int const id = card.at("Id").get<int>();
            hand.push_back(id);
            if (std::find(freeMainSpells_.begin(), freeMainSpells_.end(), card.at("DefinitionId").get<int>()) != freeMainSpells_.end())
            {
                actions.push_back({{"Type", "ActivateMainSpell"}, {"CardId", id}});
            }
        }
        if (own.at("Ki").get<int>() > 0)
        {
            for (auto const& unit : own.at("FieldSlots"))
            {
                if (!unit.is_null() && unit.at("AttackCounter") == 0)
                {
                    actions.push_back({{"Type", "Postpone"}, {"CardId", unit.at("Id")}});
                }
            }
            if (own.at("RedrawsUsed") == 0)
            {
                auto const limit = std::min({MaximumRedrawCards, hand.size(), own.at("DeckCount").get<std::size_t>()});
                for (std::size_t count = 1; count <= limit; ++count)
                {
                    for (auto const& cards : Combinations(hand, count))
                    {
                        actions.push_back({{"Type", "Redraw"}, {"Cards", cards}});
                    }
                }
            }
        }
    }
    return actions;
}

std::vector<std::size_t> RandomAgent::Rank(PlayerObservation const&, std::span<Json const> proposals)
{
    std::vector<std::size_t> order(proposals.size());
    std::iota(order.begin(), order.end(), std::size_t{0});
    Shuffle(order, random_);
    return order;
}
}
