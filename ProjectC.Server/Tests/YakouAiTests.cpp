#include "CardCatalog.hpp"
#include "YakouAi.hpp"
#include "YakouBeam.hpp"
#include "YakouCommandGateway.hpp"
#include "YakouHeadless.hpp"
#include "YakouUtility.hpp"
#include "YakouSession.hpp"

#include <algorithm>
#include <array>
#include <functional>
#include <iostream>
#include <map>
#include <random>
#include <stdexcept>
#include <string>
#include <string_view>

using namespace ProjectC::AI;
using namespace ProjectC::Network;

namespace
{
void Check(bool condition, char const* reason)
{
    if (!condition)
    {
        throw std::runtime_error(reason);
    }
}

std::vector<int> WithOpening(std::vector<int> opening, std::vector<int> const& filler)
{
    std::map<int, int> counts;
    for (int id : opening)
    {
        ++counts[id];
    }
    for (int id : filler)
    {
        if (counts[id] < 3 && opening.size() < 30)
        {
            opening.push_back(id);
            ++counts[id];
        }
    }
    return opening;
}

PlayerObservation Observe(YakouSession const& session, int seat)
{
    return {seat, session.Snapshot(seat == 1 ? "one" : "two")};
}

void Apply(YakouSession& session, int seat, Json const& command)
{
    auto const reply = session.Dispatch(seat == 1 ? "one" : "two", std::to_string(session.Audit().size()), command);
    if (reply.at("Accepted") != true)
    {
        std::string reason;
        (void)ProbeYakouCommand(session.Match(), seat, command, &reason);
        throw std::runtime_error("Gateway rejected seat " + std::to_string(seat) + " " + command.dump() + ": " + reason);
    }
}

void Play(LegalActionProvider const& provider, YakouSession& session, int seat, std::string_view type,
          std::function<bool(Json const&)> const& matches = [](Json const&) { return true; })
{
    auto const proposals = provider.Propose(Observe(session, seat));
    auto const approved = std::find_if(proposals.begin(), proposals.end(), [&](Json const& candidate)
    {
        return candidate.at("Type").get_ref<std::string const&>() == type && matches(candidate) &&
            ProbeYakouCommand(session.Match(), seat, candidate);
    });
    Check(approved != proposals.end(), ("Missing approved " + std::string(type)).c_str());
    Apply(session, seat, *approved);
}

void ObservationPrivacy(YakouPrototype const& alpha, Decks const& decks)
{
    auto other = decks;
    // Change an opponent opening card and the viewer's future draws, keeping
    // public counts and the viewer's hand unchanged.
    auto const distinct = std::find_if(other[1].begin() + 5, other[1].end(), [&](int id)
        { return id != other[1].front(); });
    std::iter_swap(other[1].begin(), distinct);
    auto const future = std::find_if(other[0].begin() + 6, other[0].end(), [&](int id)
        { return id != other[0][5]; });
    std::iter_swap(other[0].begin() + 5, future);
    YakouCommandGateway left(alpha, 1, decks, 13);
    YakouCommandGateway right(alpha, 1, other, 97);
    Json const start = {{"Type", "StartTurn"}};
    Check(left.Execute(1, start).at("Accepted") == true && right.Execute(1, start).at("Accepted") == true,
        "Privacy fixture start");
    PlayerObservation const a{1, left.Snapshot(1)};
    PlayerObservation const b{1, right.Snapshot(1)};
    UtilityEvaluator const evaluator(alpha.Cards.at("Cards"));
    LegalActionProvider const utilityProvider(alpha);
    auto const utilityProposals = utilityProvider.Propose(a);
    auto const scoresA = evaluator.EstimateActions(a, utilityProposals);
    auto const scoresB = evaluator.EstimateActions(b, utilityProvider.Propose(b));
    Check(!scoresA.empty() && scoresA.size() == scoresB.size(), "Privacy test must exercise utility scores");
    for (std::size_t i = 0; i < scoresA.size(); ++i)
    {
        Check(scoresA[i].Total() == scoresB[i].Total(),
              "Private match differences must not change a utility score");
    }
    Check(left.Match().ServerStateHash() != right.Match().ServerStateHash() && a.State == b.State,
        "Hidden decks, hands and private seed must not influence this observation");
    auto const& enemy = a.State.at("Players").at(1);
    Check(enemy.at("Hand").empty() && enemy.at("HandCount") == 5 && enemy.contains("DeckCount") &&
        !enemy.contains("Deck") && !enemy.contains("SummonChoices") && !enemy.contains("ManifestChoices") &&
        !a.State.contains("ServerStateHash") && !a.State.contains("RandomSeed") && !a.State.contains("RandomDraws"),
        "Observation exposes only authorized fields");
    LegalActionProvider const provider(alpha);
    auto const actions = provider.Propose(a);
    Check(!actions.empty() && actions == provider.Propose(b), "Hidden information changed proposals");
    RandomAgent first(5);
    RandomAgent second(5);
    auto const order = first.Rank(a, actions);
    Check(order == second.Rank(b, actions), "Agent seed and observation must determine preference order");
    for (auto index : order)
    {
        bool const accepted = ProbeYakouCommand(left.Match(), 1, actions.at(index));
        Check(accepted == ProbeYakouCommand(right.Match(), 1, actions.at(index)),
            "The privacy fixture should have the same executable decisions");
    }
}

Json ObservedUnit(int id, int definition, int attack, int hp, int countdown)
{
    return {{"Id", id}, {"DefinitionId", definition}, {"Attack", attack}, {"Hp", hp},
        {"MaxHp", hp}, {"AttackCounter", countdown}, {"MaxBlocks", 1}};
}

void UtilityRules(YakouPrototype const& catalog, Decks const& decks)
{
    UtilityEvaluator const evaluator(catalog.Cards.at("Cards"));
    GreedyAgent greedy(evaluator, 1);
    YakouSession session(catalog, 1, {WithOpening({2001, 2008, 2011, 3007, 2005}, decks[0]), decks[1]}, 17);
    session.Bind(1, "one");
    session.Bind(2, "two");
    Apply(session, 1, {{"Type", "StartTurn"}});
    auto observed = Observe(session, 1);
    auto const start = observed;
    auto& own = observed.State["Players"][0];
    auto& enemy = observed.State["Players"][1];
    own["Life"] = 15;
    Check(evaluator.Evaluate(observed).Total() < evaluator.Evaluate(start).Total(),
          "Lost life must reduce utility");
    own["FieldSlots"][0] = ObservedUnit(97, 2001, 2, 3, 2);
    auto const field = evaluator.Evaluate(observed);
    Check(field.Field > evaluator.Evaluate(start).Field, "Field presence must improve utility");
    own["FieldSlots"][0]["AttackCounter"] = 0;
    Check(evaluator.Evaluate(observed).Readiness > field.Readiness, "Ready attackers have higher utility");
    auto const safe = evaluator.Evaluate(observed);
    own["DeckCount"] = 0;
    Check(evaluator.Evaluate(observed).DeckSafety < safe.DeckSafety,
          "Short refill capacity must reduce utility");
    own["DeckCount"] = 24;

    own["FieldSlots"][1] = ObservedUnit(98, 2001, 9, 7, 0);
    int const devour = own["Hand"][1].at("Id").get<int>();
    Json cheap = {{"Type", "Summon"}, {"CardId", devour}, {"Method", "Devour"},
        {"Materials", {97}}, {"Slot", 0}};
    auto expensive = cheap;
    expensive["Materials"] = {98};
    auto const materialScores = evaluator.EstimateActions(observed, std::array{cheap, expensive});
    Check(materialScores[0].Total() > materialScores[1].Total(),
          "Devour should preserve a strong ready unit when it inherits the same printed stats");
    Json option = {{"CardId", devour}, {"Method", "Devour"}};
    own["SummonChoices"] = Json::array({option});
    auto const beforeCost = evaluator.EstimateActions(observed, std::array{cheap}).front();
    own["SummonChoices"][0]["ResourceCosts"] = {{"Ki", 2}};
    auto const afterCost = evaluator.EstimateActions(observed, std::array{cheap}).front();
    Check(afterCost.Resources < beforeCost.Resources, "Typed resource payment must reduce utility");

    enemy["FieldSlots"][0] = ObservedUnit(100, 2001, 4, 3, 0);
    observed.State["Phase"] = "AssignBlockers";
    observed.State["ActivePlayerId"] = 2;
    own["Life"] = 3;
    observed.State["Attacks"] = Json::array({{{"AttackerId", 100}, {"BlockerId", 0}}});
    Json skip = {{"Type", "AssignBlockers"}, {"Blockers", Json::array()}};
    auto good = skip;
    good["Blockers"].push_back({{"Attacker", 100}, {"Blocker", 98}});
    auto bad = skip;
    bad["Blockers"].push_back({{"Attacker", 100}, {"Blocker", 97}});
    auto const blocks = std::array{skip, bad, good};
    Check(greedy.Rank(observed, blocks) == std::vector<std::size_t>{2, 1, 0},
          "Defense should favor surviving removal and prevent lethal direct damage");

    observed.State["Phase"] = "Main";
    observed.State["ActivePlayerId"] = 1;
    enemy["FieldSlots"][0] = nullptr;
    Json const raid = {{"Type", "BeginRaid"}};
    Json const postpone = {{"Type", "Postpone"}, {"CardId", 98}};
    Check(greedy.Rank(observed, std::array{postpone, raid}).front() == 1,
          "Do not pay to postpone a safe attack");
    Check(greedy.Rank(observed, std::array{raid, raid}) == std::vector<std::size_t>{0, 1},
          "Equal scores must preserve deterministic proposal order");
    Check(greedy.Diagnostics().size() == 1, "Greedy diagnostics must respect the configured cap");

    int const source = own["Hand"][3].at("Id").get<int>();
    observed.State["PendingSelection"] = {{"SourceCardId", source}, {"EffectId", 1},
        {"Trigger", "OnSummoned"}, {"MinCount", 0}, {"MaxCount", 1}};
    Json const decline = {{"Type", "ChooseEffect"}, {"TargetIds", Json::array()}};
    Json const choose = {{"Type", "ChooseEffect"}, {"TargetId", 97}};
    Check(greedy.Rank(observed, std::array{decline, choose}).front() == 0,
          "Decline a countdown effect on a ready monster");
    own["FieldSlots"][0]["AttackCounter"] = 2;
    Check(greedy.Rank(observed, std::array{decline, choose}).front() == 1,
          "Use an optional effect when countdown acceleration helps");

    observed.State["Phase"] = "RaidResponse";
    auto const responding = own["Hand"][2].at("Id").get<int>();
    observed.State["Attacks"] = Json::array({{{"AttackerId", 98}, {"BlockerId", 0}}});
    Json const pass = {{"Type", "PassRaidResponse"}};
    Json const useless = {{"Type", "RespondWithRaidTactic"}, {"CardId", responding},
        {"TargetId", 100}, {"Costs", {own["Hand"][4].at("Id")}}};
    Check(greedy.Rank(observed, std::array{useless, pass}).front() == 1,
          "Pass should outrank a paid response with no estimated benefit");
}

void BeamCombo(YakouPrototype const& catalog, Decks const& decks)
{
    auto const opening = WithOpening({2001, 2005, 2002, 2007, 2008, 2003, 2004}, decks[0]);
    auto prepare = [&]
    {
        YakouSession session(catalog, 1, {opening, decks[1]}, 41);
        session.Bind(1, "one");
        session.Bind(2, "two");
        Apply(session, 1, {{"Type", "StartTurn"}});
        Apply(session, 1, {{"Type", "Summon"}, {"CardId", 1}, {"Method", "Normal"}, {"Materials", Json::array()}, {"Slot", 0}});
        Apply(session, 1, {{"Type", "Summon"}, {"CardId", 2}, {"Method", "Discard"}, {"Materials", {5}}, {"Slot", 1}});
        Apply(session, 1, {{"Type", "Summon"}, {"CardId", 3}, {"Method", "Necromancy"}, {"Materials", {6}}, {"Slot", 2}});
        return session;
    };
    auto actual = prepare();
    auto comparison = prepare();
    auto const publicView = actual.Snapshot("one");
    auto const view = PlayerObservation{1, actual.Snapshot("one", false, true)};
    auto const& owner = view.State.at("Players")[0];
    Check(owner.at("Graveyard").size() == 2 && owner.at("HandCount") == 1 &&
          view.State.at("PendingSelection").at("Candidates").size() == 2, "Combo needs two eligible materials and one optional choice");
    Check(!publicView.at("Players")[0].contains("PlanningEffectUses") &&
          !view.State.at("Players")[1].contains("PlanningEffectUses") &&
          !view.State.at("Players")[1].at("FieldSlots")[0].is_object(),
          "Planning supplement must be opt-in and seat scoped");

    UtilityEvaluator const evaluator(catalog.Cards.at("Cards"));
    ForwardModel const model(catalog.Cards.at("Cards"));
    LegalActionProvider const provider(catalog);
    GreedyAgent greedy(evaluator);
    BeamSettings settings{8, 3, 24, 80};
    BeamSearchAgent beam(model, evaluator, settings, 1);
    BeamSearchAgent shallow(model, evaluator, {8, 1, 24, 80});
    BeamSearchAgent limited(model, evaluator, {8, 3, 0, 0});
    BeamSearchAgent budget(model, evaluator, {2, 3, 1, 1});
    auto const proposals = provider.Propose(view);
    auto const greedyOrder = greedy.Rank(view, proposals);
    auto const beamOrder = beam.Rank(view, proposals);
    Check(shallow.Rank(view, proposals) == greedyOrder && limited.Rank(view, proposals) == greedyOrder,
          "Depth one and disabled expansion must rank exactly like Greedy");
    Check(budget.Rank(view, proposals) == greedyOrder && budget.LastDecision().ExhaustedBudget &&
          budget.LastDecision().Evaluated == 1 && budget.LastDecision().Expanded == 0,
          "Node and evaluation budgets must preserve the fallback order");
    Check(beamOrder.front() != greedyOrder.front() &&
          proposals[beamOrder.front()].at("TargetIds").empty() &&
          !proposals[greedyOrder.front()].at("TargetIds").empty(),
          "Beam must preserve both grave materials by declining the attractive salvage");
    Check(beam.Rank(view, proposals) == beamOrder && beam.LastDecision().ReachedDepth >= 2 &&
          beam.LastDecision().Evaluated <= settings.MaxEvaluations && beam.LastDecision().Expanded <= settings.MaxExpanded,
          "Beam order and node counts must be deterministic and bounded");

    auto const root = model.Root(view);
    auto const step = model.Apply(root, proposals[beamOrder.front()]);
    auto const followups = model.Candidates(step, 20);
    Check(followups.size() == 1 && followups.front().at("CardId") == 4 &&
          followups.front().at("Method") == "Necromancy", "Decline must unlock the two-material summon");
    auto const falseStart = model.Apply(root, followups.front());
    Check(falseStart.Boundary == SearchBoundary::Invalid, "Pending effect must block main-phase actions");
    auto const after = model.Apply(step, followups.front());
    auto const simulatedOwner = after.View.State.at("Players")[0];
    Check(after.Boundary == SearchBoundary::Open && simulatedOwner.at("Hand").empty() &&
          simulatedOwner.at("Graveyard").empty() && model.Candidates(after, 20).empty() &&
          model.Apply(after, followups.front()).Boundary == SearchBoundary::Invalid,
          "Projected summon must consume the card, slot and both grave materials exactly once");
    Check(root.View.State.at("PendingSelection") == view.State.at("PendingSelection") && owner.at("Graveyard").size() == 2,
          "Model application must not mutate the original observation");

    Apply(actual, 1, proposals[beamOrder.front()]);
    Apply(actual, 1, followups.front());
    Apply(comparison, 1, proposals[greedyOrder.front()]);
    auto const observed = PlayerObservation{1, actual.Snapshot("one", false, true)};
    auto const finalOwner = observed.State.at("Players")[0];
    for (auto const* key : {"HandCount", "Ki", "NormalSummonsUsed", "ManifestationsUsed"})
    {
        Check(finalOwner.at(key) == simulatedOwner.at(key), "Projected scalar differs from gateway outcome");
    }
    for (auto const* key : {"Hand", "Graveyard", "Exile", "FieldSlots"})
    {
        auto const& real = finalOwner.at(key);
        auto const& predicted = simulatedOwner.at(key);
        Check(real.size() == predicted.size(), "Projected zone size differs from gateway outcome");
        for (std::size_t i = 0; i < real.size(); ++i)
        {
            Check(real[i].is_null() == predicted[i].is_null() &&
                  (real[i].is_null() || real[i].at("Id") == predicted[i].at("Id")),
                  "Projected zone identity differs from gateway outcome");
        }
    }
    auto const greedyView = Observe(comparison, 1);
    auto const available = provider.Propose(greedyView);
    Check(std::none_of(available.begin(), available.end(), [](Json const& action)
          { return action.at("Type") == "Summon" && action.at("CardId") == 4; }) &&
          evaluator.Evaluate(observed).Total() > evaluator.Evaluate(greedyView).Total() &&
          actual.VerifyReplay() && comparison.VerifyReplay(), "Gateway and replay must confirm the planned strategic tradeoff");

    auto const raid = model.Apply(after, {{"Type", "BeginRaid"}});
    Check(raid.Boundary == SearchBoundary::OtherDecision && model.Candidates(raid, 20).empty(),
          "Starting the raid must hand control to the opponent without assuming an answer");
}

void ForwardTransitions(YakouPrototype const& catalog, Decks const& decks)
{
    auto const opening = WithOpening({2001, 2003, 2005, 2008, 2002, 2004, 2006}, decks[0]);
    YakouSession session(catalog, 1, {opening, decks[1]}, 53);
    session.Bind(1, "one");
    session.Bind(2, "two");
    Apply(session, 1, {{"Type", "StartTurn"}});
    ForwardModel const model(catalog.Cards.at("Cards"));
    auto root = [&] { return model.Root({1, session.Snapshot("one", false, true)}); };
    auto const openingState = root();
    Json const quietNormal = {{"Type", "Summon"}, {"CardId", 5}, {"Method", "Normal"},
        {"Materials", Json::array()}, {"Slot", 0}};
    auto const afterNormal = model.Apply(openingState, quietNormal);
    Check(afterNormal.Boundary == SearchBoundary::Open &&
          afterNormal.View.State.at("Players")[0].at("NormalSummonsUsed") == 1,
          "A costless normal summon must update the turn allowance");
    auto const followups = model.Candidates(afterNormal, 64);
    Check(std::none_of(followups.begin(), followups.end(), [](Json const& action)
          { return action.at("Type") == "Summon" && action.at("Method") == "Normal"; }),
          "Regenerated candidates must not spend the normal-summon allowance twice");
    auto duplicate = quietNormal;
    duplicate["CardId"] = 1;
    duplicate["Slot"] = 1;
    Check(model.Apply(afterNormal, duplicate).Boundary == SearchBoundary::Invalid,
          "A repeated normal summon must be rejected by the forward model");
    auto const recoveredDevour = std::find_if(followups.begin(), followups.end(), [](Json const& action)
        { return action.at("Type") == "Summon" && action.at("Method") == "Devour" && action.at("Materials") == Json::array({5}); });
    Check(recoveredDevour != followups.end() &&
          model.Apply(afterNormal, *recoveredDevour).Boundary == SearchBoundary::HiddenInformation,
          "A new Devour material should be generated, then the hidden mill should end the path");

    Json const mill = {{"Type", "Summon"}, {"CardId", 1}, {"Method", "Normal"}, {"Materials", Json::array()}, {"Slot", 0}};
    Check(model.Apply(openingState, mill).Boundary == SearchBoundary::HiddenInformation,
          "Forward model must not invent the milled deck identities");
    Apply(session, 1, mill);
    Apply(session, 1, {{"Type", "Summon"}, {"CardId", 3}, {"Method", "Discard"}, {"Materials", {4}}, {"Slot", 1}});
    Json const necromancy = {{"Type", "Summon"}, {"CardId", 2}, {"Method", "Necromancy"},
        {"Materials", {6, 7}}, {"Slot", 2}};
    auto const beforeSummon = root();
    auto wrongSlot = necromancy;
    wrongSlot["Slot"] = 0;
    Check(model.Apply(beforeSummon, wrongSlot).Boundary == SearchBoundary::Invalid,
          "A non-Devour summon cannot reuse an occupied slot");
    auto const summoned = model.Apply(beforeSummon, necromancy);
    Apply(session, 1, necromancy);
    auto const withEffect = model.Candidates(summoned, 20);
    Check(withEffect.size() >= 2 && withEffect.front().at("Type") == "ChooseEffect",
          "A summon-created optional effect must preempt further main actions");
    auto const resolved = model.Apply(summoned, withEffect.front());
    Apply(session, 1, withEffect.front());
    auto const actions = model.Candidates(resolved, 20);
    auto const manifest = std::find_if(actions.begin(), actions.end(), [](Json const& command)
        { return command.at("Type") == "Manifest" && command.at("CardId") == 2 && command.at("DefinitionId") == 2101; });
    Check(manifest != actions.end(), "A newly summoned 2003 must expose its eligible manifestation");
    auto const manifested = model.Apply(resolved, *manifest);
    Apply(session, 1, *manifest);
    auto const forecast = manifested.View.State.at("Players")[0];
    auto const actual = session.Snapshot("one", false, true).at("Players")[0];
    Check(forecast.at("Ki") == actual.at("Ki") &&
          forecast.at("ManifestationsUsed") == actual.at("ManifestationsUsed") &&
          forecast.at("FieldSlots")[2].at("DefinitionId") == actual.at("FieldSlots")[2].at("DefinitionId") &&
          forecast.at("FieldSlots")[2].at("AttackCounter") == actual.at("FieldSlots")[2].at("AttackCounter") &&
          session.VerifyReplay(), "Manifest resources, field and countdown must match the authority");
}

void EmptyOptionalBoundary(YakouPrototype const& catalog, Decks const& decks)
{
    auto const opening = WithOpening({4010}, decks[0]);
    YakouSession session(catalog, 1, {opening, decks[1]}, 73);
    session.Bind(1, "one");
    session.Bind(2, "two");
    Apply(session, 1, {{"Type", "StartTurn"}});
    ForwardModel const model(catalog.Cards.at("Cards"));
    auto const root = model.Root({1, session.Snapshot("one", false, true)});
    Json const summon = {{"Type", "Summon"}, {"CardId", 1}, {"Method", "Normal"}, {"Materials", Json::array()}, {"Slot", 0}};
    auto const projected = model.Apply(root, summon);
    Apply(session, 1, summon);
    auto const choice = session.Snapshot("one").at("PendingSelection");
    Check(projected.Boundary == SearchBoundary::Unsupported && model.Candidates(projected, 20).empty() &&
          choice.at("Candidates").empty() && choice.at("MinCount") == 0 && choice.at("MaxCount") == 1,
          "An empty optional choice may still require acknowledgement, so end the projected path");
}

void ForwardTriggerAllowance(YakouPrototype const& catalog, Decks const& decks)
{
    auto const opening = WithOpening({2001, 2002, 2002, 2009, 2008, 2005, 2005}, decks[0]);
    YakouSession session(catalog, 1, {opening, decks[1]}, 61);
    session.Bind(1, "one");
    session.Bind(2, "two");
    Apply(session, 1, {{"Type", "StartTurn"}});
    Apply(session, 1, {{"Type", "Summon"}, {"CardId", 1}, {"Method", "Normal"}, {"Materials", Json::array()}, {"Slot", 0}});
    ForwardModel const model(catalog.Cards.at("Cards"));
    auto const root = model.Root({1, session.Snapshot("one", false, true)});
    Json const first = {{"Type", "Summon"}, {"CardId", 2}, {"Method", "Necromancy"}, {"Materials", {6}}, {"Slot", 1}};
    Json const use = {{"Type", "ChooseEffect"}, {"TargetId", 1}};
    Json const decline = {{"Type", "ChooseEffect"}, {"TargetIds", Json::array()}};
    Json const second = {{"Type", "Summon"}, {"CardId", 3}, {"Method", "Necromancy"}, {"Materials", {7}}, {"Slot", 2}};
    auto const summoned = model.Apply(root, first);
    auto const reduced = model.Apply(summoned, use);
    auto const declined = model.Apply(reduced, decline);
    auto const final = model.Apply(declined, second);
    Check(final.Boundary == SearchBoundary::Open &&
          final.View.State.at("PendingEffectCount") == 0,
          "An already spent trigger must not recur when another copy is paid");
    for (auto const* command : {&first, &use, &decline, &second})
    {
        Apply(session, 1, *command);
    }
    auto const expected = final.View.State.at("Players")[0].at("FieldSlots")[0].at("AttackCounter");
    auto const actual = session.Snapshot("one", false, true);
    Check(actual.at("Players")[0].at("FieldSlots")[0].at("AttackCounter") == expected &&
          actual.at("PendingEffectCount") == 0 && session.VerifyReplay(),
          "Suppressed trigger and retained summon must match the real server");
}

void BeamInformationBoundary(YakouPrototype const& catalog, Decks const& decks)
{
    auto other = decks;
    std::swap(other[0][5], other[0][6]);
    std::swap(other[1][0], other[1][9]);
    YakouCommandGateway a(catalog, 1, decks, 31);
    YakouCommandGateway b(catalog, 1, other, 77);
    Json const start = {{"Type", "StartTurn"}};
    Check(a.Execute(1, start).at("Accepted") == true && b.Execute(1, start).at("Accepted") == true,
          "Planning isolation fixture must start");
    PlayerObservation const one{1, a.Snapshot(1, true)}, two{1, b.Snapshot(1, true)};
    Check(one.State == two.State && a.Match().ServerStateHash() != b.Match().ServerStateHash(),
          "Different hidden states must yield the same planning observation");
    ForwardModel const model(catalog.Cards.at("Cards"));
    UtilityEvaluator const evaluator(catalog.Cards.at("Cards"));
    LegalActionProvider const provider(catalog);
    BeamSearchAgent left(model, evaluator), right(model, evaluator);
    auto const proposals = provider.Propose(one);
    Check(left.Rank(one, proposals) == right.Rank(two, provider.Propose(two)) &&
          left.Statistics() == right.Statistics(), "Hidden game differences must not affect beam order or expansion");
    auto const root = model.Root(one);
    Check(model.Apply(root, {{"Type", "Redraw"}, {"Cards", Json::array()}}).Boundary == SearchBoundary::HiddenInformation,
          "Unknown redraw must be a boundary");
    auto response = one;
    response.State["Phase"] = "SpellResponse";
    response.State["PriorityPlayerId"] = 2;
    Check(model.Root(response).Boundary == SearchBoundary::OtherDecision, "Opponent priority cannot be searched");
}

void GreedyReplay(YakouPrototype const& catalog, Decks const& decks)
{
    UtilityEvaluator const evaluator(catalog.Cards.at("Cards"));
    MatchSettings const settings;
    auto run = [&]
    {
        GreedyAgent greedy(evaluator);
        RandomAgent random(71);
        return RunMatch(catalog, decks, settings, {&greedy, &random});
    };
    auto const first = run();
    auto const second = run();
    Check(first.at("winner").get<int>() != 0 && first.at("replayVerified") == true &&
        first.at("commandRejections") == 0 && first.at("commandLog") == second.at("commandLog") &&
        first.at("finalStateHash") == second.at("finalStateHash"),
        "Greedy must preserve authority, deterministic command order and replay");
}

void MainAndCombat(YakouPrototype const& proto, Decks const& decks)
{
    LegalActionProvider const provider(proto);
    auto left = WithOpening({2001, 2008, 2004, 2005, 2009}, decks[0]);
    auto right = WithOpening({2001, 3016, 3004, 3009, 3007}, decks[1]);
    YakouSession session(proto, 1, {left, right}, 3);
    session.Bind(1, "one");
    session.Bind(2, "two");
    Check(provider.Propose(Observe(session, 2)).empty(), "Inactive seat received a turn command");
    Play(provider, session, 1, "StartTurn");
    auto const hand = session.Match().Player(1).Hand;
    auto summon = [&](int id, std::string_view method, int slot, std::vector<int> const& costs)
    {
        Play(provider, session, 1, "Summon", [&](Json const& action)
        {
            return action.at("CardId") == id && action.at("Method").get_ref<std::string const&>() == method &&
                action.at("Slot") == slot && action.at("Materials") == costs;
        });
    };
    summon(hand[0], "Normal", 0, {});
    summon(hand[1], "Devour", 0, {hand[0]});
    summon(hand[2], "Discard", 1, {hand[3]});
    Play(provider, session, 1, "ChooseEffect", [](Json const& action)
        { return action.at("TargetIds").empty(); });
    Play(provider, session, 1, "Manifest", [&](Json const& action)
        { return action.at("CardId") == hand[1] && action.at("DefinitionId") == 2102; });
    Check(session.Match().Player(1).Field.at(0)->DefinitionId == 2102, "Manifest did not change the field form");
    Play(provider, session, 1, "BeginRaid");
    Play(provider, session, 2, "StartTurn");
    Play(provider, session, 2, "Summon", [](Json const& action)
        { return action.at("Method") == "Normal"; });
    Play(provider, session, 2, "BeginRaid");

    // The manifested countdown reaches zero after two own turn starts.
    Play(provider, session, 1, "StartTurn");
    Play(provider, session, 1, "BeginRaid");
    if (session.Match().Phase() == YakouPhase::TurnStart)
    {
        Play(provider, session, 2, "StartTurn");
        Play(provider, session, 2, "BeginRaid");
        Play(provider, session, 1, "StartTurn");
        Play(provider, session, 1, "BeginRaid");
    }
    Check(session.Match().Phase() == YakouPhase::AssignBlockers &&
        provider.Propose(Observe(session, 1)).empty(), "The defender owns the assignment");
    Play(provider, session, 2, "AssignBlockers",
        [](Json const& action) { return !action.at("Blockers").empty(); });
    auto actor = session.Match().PriorityPlayer();
    Check(actor != 0 && provider.Propose(Observe(session, 3 - actor)).empty(),
        "Only current response owner gets actions");
    if (actor == 1)
    {
        Play(provider, session, 1, "PassRaidResponse");
    }
    Play(provider, session, 2, "RespondWithRaidShield");
    while ((actor = session.Match().PriorityPlayer()) != 0)
    {
        Play(provider, session, actor, "PassRaidResponse");
    }
    Play(provider, session, 2, "ResolveRaid");
    Check(session.VerifyReplay(), "Combat and manifestation replay diverged");
}

void PrivateChoiceAndProbe(YakouPrototype const& proto, Decks const& decks)
{
    auto fixture = proto;
    fixture.Config["resource.definitions"]["Spirit"]["InitialValue"] = 2;
    LegalActionProvider const provider(fixture);
    auto const left = WithOpening({5117, 5101}, decks[0]);
    auto const right = decks[1];
    YakouSession session(fixture, 1, {left, right}, 42);
    session.Bind(1, "one");
    session.Bind(2, "two");
    Play(provider, session, 1, "StartTurn");
    auto const spell = session.Match().Player(1).Hand.front();
    Play(provider, session, 1, "ActivateMainSpell", [&](Json const& action)
        { return action.at("CardId") == spell; });
    Check(provider.Propose(Observe(session, 1)).empty(), "Caster received opponent priority");
    Play(provider, session, 2, "PassSpellResponse");
    Play(provider, session, 1, "PassSpellResponse");
    auto const own = Observe(session, 1);
    auto const enemy = Observe(session, 2);
    Check(own.State.at("PendingSelection").contains("CandidateCards") &&
        !enemy.State.contains("PendingSelection") && provider.Propose(enemy).empty(),
        "Private deck selection leak or wrong decision seat");

    auto const options = provider.Propose(own);
    Check(!options.empty(), "Missing deck selection");
    auto const before = session.Match().ServerStateHash();
    auto const journal = session.Match().Journal();
    auto const events = session.Match().BattleEvents(1);
    auto const audit = session.Audit();
    auto const sequence = session.Sequence();
    Check(ProbeYakouCommand(session.Match(), 1, options.front()) &&
          !ProbeYakouCommand(session.Match(), 2, options.front()), "Probe must exercise shuffle and reject the wrong seat");
    Check(session.Match().ServerStateHash() == before && session.Match().Journal() == journal &&
        session.Match().BattleEvents(1) == events && session.Sequence() == sequence &&
        session.Audit().size() == audit.size() && session.Snapshot("one") == own.State && session.VerifyReplay(),
        "A probe mutated the session, hash, RNG, events, journal or replay");
    for (std::size_t index = 0; index < audit.size(); ++index)
    {
        auto const& actual = session.Audit()[index];
        auto const& expected = audit[index];
        Check(actual.Seat == expected.Seat && actual.RequestId == expected.RequestId &&
            actual.Command == expected.Command && actual.Accepted == expected.Accepted &&
            actual.BeforeHash == expected.BeforeHash && actual.AfterHash == expected.AfterHash, "Audit probe mutation");
    }
    Play(provider, session, 1, "ChooseEffect");
    Check(session.VerifyReplay() && session.Match().ServerStateHash() != before,
        "Accepted shuffle must change the hash and replay");
}

void OptionalNecromancy(YakouPrototype const& proto, Decks const& decks)
{
    for (int mode = 0; mode < 3; ++mode)
    {
        // Mode 0 mills one eligible monster and one spell. The single monster
        // is then consumed as payment, leaving the effect without a target.
        auto const opening = WithOpening({2001, 2002, 2003, 3001, 3007, 2007, mode == 0 ? 2009 : 2008}, decks[0]);
        YakouSession session(proto, 1, {opening, decks[1]}, 5);
        session.Bind(1, "one");
        session.Bind(2, "two");
        auto const hand = session.Match().Player(1).Hand;
        Apply(session, 1, {{"Type", "StartTurn"}});
        Apply(session, 1, {{"Type", "Summon"}, {"CardId", hand[0]}, {"Method", "Normal"},
            {"Materials", Json::array()}, {"Slot", 0}});
        auto const materials = session.Match().Player(1).Graveyard;
        Check(materials.size() == 2, "Necromancy fixture must mill its two materials");
        int const paid = materials[0], target = materials[1];
        Apply(session, 1, {{"Type", "Summon"}, {"CardId", hand[1]}, {"Method", "Necromancy"},
            {"Materials", {paid}}, {"Slot", 1}});
        auto const owner = session.Snapshot("one");
        if (mode == 0)
        {
            Check(!owner.contains("PendingSelection"), "Empty optional salvage must auto-skip");
        }
        else
        {
            auto const& choice = owner.at("PendingSelection");
            Check(choice.at("MinCount") == 0 && choice.at("MaxCount") == 1 &&
                choice.at("Candidates") == Json::array({target}) &&
                !session.Snapshot("two").contains("PendingSelection"), "Optional salvage projection");
            auto const hash = session.Match().ServerStateHash();
            auto const rejected = session.Dispatch("one", "invalid",
                {{"Type", "ChooseEffect"}, {"TargetId", paid}});
            Check(rejected.at("Accepted") == false && session.Match().ServerStateHash() == hash,
                "A paid card cannot be recovered");
            Apply(session, 1, {{"Type", "ChooseEffect"}, {"TargetId", mode == 1 ? 0 : target}});
        }
        auto const& player = session.Match().Player(1);
        Check(player.Exile == std::vector<int>{paid} && player.Field[1]->InstanceId == hand[1] &&
            player.Graveyard == (mode == 2 ? std::vector<int>{} : std::vector<int>{target}) &&
            !session.Snapshot("one").contains("PendingSelection"),
            "Salvage must preserve the summon and payment");
        Apply(session, 1, {{"Type", "BeginRaid"}});
        Check(session.VerifyReplay(), "Optional necromancy replay diverged");
    }
}

void ReplacementFizzle(YakouPrototype const& proto, Decks const& decks)
{
    for (bool shieldFizzles : {true, false})
    {
        auto const left = WithOpening({3003}, decks[0]);
        auto const right = WithOpening({2001, 2002, 4017, 3018, 3001}, decks[1]);
        YakouSession session(proto, 1, {left, right}, 9);
        session.Bind(1, "one");
        session.Bind(2, "two");
        auto const raider = session.Match().Player(1).Hand[0];
        auto const hand = session.Match().Player(2).Hand;
        auto summon = [&](int seat, int card, int slot)
        {
            Apply(session, seat, {{"Type", "Summon"}, {"CardId", card}, {"Method", "Normal"},
                {"Materials", Json::array()}, {"Slot", slot}});
        };
        auto turn = [&](int seat)
        {
            Apply(session, seat, {{"Type", "StartTurn"}});
        };
        auto raid = [&](int seat)
        {
            Apply(session, seat, {{"Type", "BeginRaid"}});
        };
        turn(1);
        summon(1, raider, 0);
        raid(1);
        turn(2);
        summon(2, hand[0], 0);
        raid(2);
        turn(1);
        raid(1);
        turn(2);
        summon(2, hand[1], 1);
        raid(2);
        turn(1);
        raid(1);
        Apply(session, 2, {{"Type", "AssignBlockers"}, {"Blockers",
            Json::array({{{"Attacker", raider}, {"Blocker", hand[0]}}})}});
        auto const available = session.Match().Player(2).Hand;
        std::vector<int> payment;
        for (int card : available)
        {
            if (card != hand[2] && card != hand[3])
            {
                payment.push_back(card);
            }
        }
        Check(payment.size() >= 3, "Replacement fixture needs three cost cards");
        Json const shield = {{"Type", "RespondWithRaidTactic"}, {"CardId", hand[2]},
            {"TargetId", raider}, {"ReplacementBlocker", hand[1]}, {"Costs", {payment[0], payment[1]}}};
        Json const replace = {{"Type", "RespondWithRaidTactic"}, {"CardId", hand[3]},
            {"TargetId", raider}, {"ReplacementBlocker", hand[1]}, {"Costs", {payment[2]}}};
        auto invalid = replace;
        invalid["ReplacementBlocker"] = hand[0];
        auto const before = session.Match().ServerStateHash();
        Check(session.Dispatch("two", "same-blocker", invalid).at("Accepted") == false &&
            session.Match().ServerStateHash() == before, "Illegal initial target must reject atomically");
        Apply(session, 2, shieldFizzles ? shield : replace);
        Apply(session, 1, {{"Type", "PassRaidResponse"}});
        Apply(session, 2, shieldFizzles ? replace : shield);
        Apply(session, 1, {{"Type", "PassRaidResponse"}});
        Apply(session, 2, {{"Type", "PassRaidResponse"}});
        auto const resolution = session.Snapshot("one").at("ChainResolution");
        Check(resolution.size() == 2 && resolution[0].at("Result") == "Resolved" &&
            resolution[1].at("Result") == "Fizzled" &&
            resolution[1].at("Card").at("DefinitionId") == (shieldFizzles ? 4017 : 3018) &&
            session.Match().Attacks()[0].Blocker == hand[1],
            "Closing pass must preserve the newer assignment and public LIFO result");
        auto const& grave = session.Match().Player(2).Graveyard;
        for (int id : {hand[2], hand[3], payment[0], payment[1], payment[2]})
        {
            Check(std::find(grave.begin(), grave.end(), id) != grave.end(), "Paid response material disappeared");
        }
        // Alpha 01 can expose a targetless discard effect after the stack closes.
        while (!session.Match().PendingEffects().empty())
        {
            auto const owner = session.Match().PendingEffects().front().Player;
            auto const choice = session.Match().PendingEffectChoices(owner);
            Check(choice.MaxCount == 0, "Unexpected fixture choice after responses");
            Apply(session, owner, {{"Type", "ChooseEffect"}, {"TargetId", 0}});
        }
        Apply(session, 2, {{"Type", "ResolveRaid"}});
        auto const& blocker = session.Match().Player(2).Field[1];
        Check(shieldFizzles ? !blocker : blocker && blocker->Hp() == 1,
            "4017 applies its reduction only on successful replacement");
        Check(session.VerifyReplay(), "Mixed blocker chain replay diverged");
    }
}

void TriggerAllowances(YakouPrototype const& base, Decks const& decks)
{
    auto catalog = base;
    for (auto& card : catalog.Cards.at("Cards"))
    {
        if (card.at("Id") == 3007)
        {
            card["SummonCostJson"]["Discard"]["Count"] = 2;
        }
    }
    auto const opening = WithOpening({2001, 3007, 2005, 2005, 4005, 2003, 2007, 2008, 2009, 2001}, decks[0]);
    for (bool declineFirst : {false, true})
    {
        YakouSession session(catalog, 1, {opening, decks[1]}, 7);
        session.Bind(1, "one");
        session.Bind(2, "two");
        auto const hand = session.Match().Player(1).Hand;
        auto summon = [&](int card, char const* method, std::vector<int> const& materials, int slot)
        {
            Apply(session, 1, {{"Type", "Summon"}, {"CardId", card}, {"Method", method},
                {"Materials", materials}, {"Slot", slot}});
        };
        auto select = [&](int target)
        {
            Apply(session, 1, {{"Type", "ChooseEffect"}, {"TargetId", target}});
        };
        Apply(session, 1, {{"Type", "StartTurn"}});
        summon(hand[0], "Normal", {}, 0); // 2001's ID 1 mills two cards.
        auto const beforeDiscard = session.Match().Player(1).Deck.size();
        summon(hand[1], "Discard", {hand[2], hand[3]}, 1);
        Check(session.Match().Player(1).Deck.size() == beforeDiscard - 1,
              "Only the first queued copy of 2005's ID 1 may mill");
        select(0); // Decline 3007's own countdown.
        auto const beforeNecromancy = session.Match().Player(1).Deck.size();
        summon(hand[4], "Necromancy", {hand[2], hand[3]}, 2);
        Check(session.Match().PendingEffects().size() == 3 &&
              session.Match().PendingEffects().front().EffectId == 2,
              "2005's independent ID 2 must queue twice before either copy is used");
        auto const countdown = session.Match().Player(1).Field[0]->Countdown;
        auto const hash = session.Match().ServerStateHash();
        Check(session.Dispatch("two", "wrong-trigger-owner",
            {{"Type", "ChooseEffect"}, {"TargetId", hand[0]}}).at("Accepted") == false &&
            session.Match().ServerStateHash() == hash &&
            !session.Snapshot("two").contains("PendingSelection"),
            "Only the trigger owner may access or choose its targets");
        select(declineFirst ? 0 : hand[0]);
        if (declineFirst)
        {
            Check(session.Match().PendingEffects().size() == 2 &&
                  session.Match().PendingEffects().front().SourceCard == hand[3],
                  "Declining the first trigger must leave the second copy available");
            select(hand[0]);
        }
        auto const& player = session.Match().Player(1);
        Check(session.Match().PendingEffects().empty() && player.Field[2]->InstanceId == hand[4] &&
              player.Exile == std::vector<int>{hand[2], hand[3]} &&
              player.Field[0]->Countdown == countdown - 1 &&
              player.Deck.size() == beforeNecromancy - 1,
              "Skip only the exhausted copy and still resolve 4005's different card-name effect");
        Apply(session, 1, {{"Type", "BeginRaid"}});
        Apply(session, 2, {{"Type", "StartTurn"}});
        Apply(session, 2, {{"Type", "BeginRaid"}});
        Apply(session, 1, {{"Type", "StartTurn"}});
        auto const nextCopy = session.Match().Player(1).Hand.front();
        auto const nextTurnDeck = session.Match().Player(1).Deck.size();
        summon(nextCopy, "Normal", {}, 3);
        Check(session.Match().Player(1).Deck.size() == nextTurnDeck - 2,
              "2001 must mill again on the next own turn");
        Check(session.VerifyReplay(), "Trigger allowance replay diverged");
    }
}

void SpecialSummonWithExhaustedTrigger(YakouPrototype const& catalog, Decks const& decks)
{
    auto const opening = WithOpening({2001, 2009, 2010, 3001, 3007, 2001, 2005, 2007, 2008}, decks[0]);
    YakouSession session(catalog, 1, {opening, decks[1]}, 17);
    session.Bind(1, "one");
    session.Bind(2, "two");
    auto const hand = session.Match().Player(1).Hand;
    Apply(session, 1, {{"Type", "StartTurn"}});
    Apply(session, 1, {{"Type", "Summon"}, {"CardId", hand[0]}, {"Method", "Normal"},
        {"Materials", Json::array()}, {"Slot", 0}});
    auto settle = [&](int spell, std::vector<int> const& costs)
    {
        Apply(session, 1, {{"Type", "BeginSpellResponse"}, {"CardId", spell}, {"Costs", costs}});
        Apply(session, 2, {{"Type", "PassSpellResponse"}});
        Apply(session, 1, {{"Type", "PassSpellResponse"}});
    };
    settle(hand[1], {});
    auto const grave = session.Match().Player(1).Graveyard;
    Check(grave.size() == 5, "Special summon fixture requires two mills and one spell");
    auto const reviving = grave[0];
    std::vector<int> const costs{grave[3], grave[4]};
    settle(hand[2], costs);
    auto const before = session.Match().Player(1).Deck.size();
    Apply(session, 1, {{"Type", "ChooseEffect"}, {"TargetId", reviving}, {"Slot", 1}});
    auto const& player = session.Match().Player(1);
    Check(player.Field[1]->InstanceId == reviving && player.Exile == costs &&
          player.Deck.size() == before && session.Match().PendingEffects().empty(),
          "2010 must keep the summon and payment when 2001 cannot trigger again");
    Check(session.VerifyReplay(), "Special summon with exhausted trigger replay diverged");
}

void EffectMillShortage(YakouPrototype const& base, Decks const& decks)
{
    for (int openingMill : {2, 24, 25})
    {
        auto catalog = base;
        for (auto& card : catalog.Cards.at("Cards"))
        {
            if (card.at("Id") == 2001)
            {
                card["Effects"][0]["Actions"][0]["Count"] = openingMill;
            }
        }
        auto const opening = WithOpening({2001, 2009, 4007, 4005, 3001}, decks[0]);
        YakouSession session(catalog, 1, {opening, decks[1]}, 11);
        session.Bind(1, "one");
        session.Bind(2, "two");
        auto const hand = session.Match().Player(1).Hand;
        auto summon = [&](int card, char const* method, std::vector<int> const& materials, int slot)
        {
            return Json{{"Type", "Summon"}, {"CardId", card}, {"Method", method},
                {"Materials", materials}, {"Slot", slot}};
        };
        auto spell = [&](int card)
        {
            Apply(session, 1, {{"Type", "BeginSpellResponse"}, {"CardId", card}});
            Apply(session, 2, {{"Type", "PassSpellResponse"}});
            Apply(session, 1, {{"Type", "PassSpellResponse"}});
        };
        Apply(session, 1, {{"Type", "StartTurn"}});
        auto const unpaid = session.Match().ServerStateHash();
        Check(session.Dispatch("one", "unpaid",
            summon(hand[3], "Necromancy", {}, 1)).at("Accepted") == false &&
            session.Match().ServerStateHash() == unpaid,
            "A mill effect cannot make an unpaid necromancy summon legal");
        Apply(session, 1, summon(hand[0], "Normal", {}, 0));
        auto const deck = session.Match().Player(1).Deck;
        auto const moved = std::min(deck.size(), std::size_t{2});
        auto expectedGrave = session.Match().Player(1).Graveyard;
        expectedGrave.push_back(hand[1]);
        expectedGrave.insert(expectedGrave.end(), deck.begin(), deck.begin() + moved);
        spell(hand[1]);
        auto const& afterMill = session.Match().Player(1);
        Check(afterMill.Graveyard == expectedGrave && afterMill.Deck.size() == deck.size() - moved &&
              session.Match().WinnerPlayer() == 0 &&
              session.Match().Journal().back() == "SpellResponseClosed",
              "Mill must move exactly the available prefix without ending the match");
        auto const expectedMill = "EffectMill:" + std::to_string(hand[1]) + ":" + std::to_string(moved);
        Check(std::find(session.Match().Journal().begin(), session.Match().Journal().end(), expectedMill) !=
              session.Match().Journal().end(), "Mill journal must use the actual number moved");
        if (openingMill >= 24)
        {
            spell(hand[2]);
            auto const countdown = session.Match().Player(1).Field[0]->Countdown;
            Apply(session, 1, {{"Type", "ChooseEffect"}, {"TargetId", hand[0]}});
            Check(session.Match().Player(1).Field[0]->Countdown == countdown - 1 &&
                  session.Match().Player(1).Deck.empty() && session.Match().WinnerPlayer() == 0,
                  "4007 must continue with its countdown change after zero-card mill");
            Apply(session, 1, summon(hand[3], "Necromancy", {expectedGrave[0], expectedGrave[1]}, 1));
            Check(session.Match().Player(1).Field[1]->InstanceId == hand[3] &&
                  session.Match().Player(1).Exile.size() == 2 && session.Match().WinnerPlayer() == 0,
                  "4005 must keep its paid summon after zero-card mill");
            Apply(session, 1, {{"Type", "BeginRaid"}});
            Apply(session, 2, {{"Type", "StartTurn"}});
            Apply(session, 2, {{"Type", "BeginRaid"}});
            Apply(session, 1, {{"Type", "StartTurn"}});
            Check(session.Match().WinnerPlayer() == 2,
                  "Drawing from the empty deck must still lose");
        }
        Check(session.VerifyReplay(), "Mill shortage replay diverged");
    }
}

void ProgressionSeeds(YakouPrototype const& alpha01, YakouPrototype const& alpha02)
{
    struct Scenario
    {
        int Seed;
        int Starter;
        char const* FirstDeck;
        char const* SecondDeck;
        bool Alpha02 = false;
    };
    constexpr auto Grave = "YakouAlphaGrave";
    constexpr auto Raid = "YakouAlphaRaid";
    constexpr auto Guard = "YakouAlphaGuard";
    constexpr auto cases = std::array{
        Scenario{10083, 2, Grave, Raid}, Scenario{10088, 2, Grave, Raid},
        Scenario{10108, 1, Grave, Guard}, Scenario{10126, 1, Grave, Guard},
        Scenario{10177, 2, Grave, Guard}, Scenario{10178, 2, Grave, Guard},
        Scenario{10184, 2, Grave, Guard}, Scenario{10302, 1, Grave, Grave},
        Scenario{10315, 1, Grave, Grave}, Scenario{10316, 1, Grave, Grave},
        Scenario{10333, 1, Grave, Grave}, Scenario{10340, 1, Grave, Grave},
        Scenario{10342, 1, Grave, Grave}, Scenario{10378, 2, Grave, Grave},
        Scenario{10824, 1, Grave, "Alpha02Onmyoryo", true}};
    for (auto const& test : cases)
    {
        auto const& catalog = test.Alpha02 ? alpha02 : alpha01;
        MatchSettings settings;
        settings.FirstPlayer = test.Starter;
        settings.GameSeed = test.Seed;
        settings.AgentSeed = test.Seed + 20000;
        settings.MaxTurns = 100;
        settings.MaxCommands = 1000;
        auto const decks = ShuffledDecks(catalog, {test.FirstDeck, test.SecondDeck}, settings.GameSeed);
        std::mt19937_64 seeds(settings.AgentSeed);
        RandomAgent first(seeds());
        RandomAgent second(seeds());
        auto const match = RunMatch(catalog, decks, settings, {&first, &second});
        auto const reason = match.at("reason");
        if ((reason != "WinnerDecided" && reason != "DeckExhausted") ||
            match.at("commandRejections") != 0 || match.at("replayVerified") != true)
        {
            throw std::runtime_error("Progression seed " + std::to_string(test.Seed) +
                                     " failed: " + reason.dump());
        }
    }
}

class InvalidAgent final : public Agent
{
    [[nodiscard]] std::vector<std::size_t> Rank(PlayerObservation const&, std::span<Json const>) override
    {
        return {};
    }
};

void Runner(YakouPrototype const& proto, Decks const& decks)
{
    auto run = [&](MatchSettings const& settings)
    {
        RandomAgent first(settings.AgentSeed);
        RandomAgent second(settings.AgentSeed + 1);
        return RunMatch(proto, decks, settings, {&first, &second});
    };
    MatchSettings settings;
    settings.MaxCommands = 4;
    settings.FirstPlayer = 2;
    auto const left = run(settings);
    auto const right = run(settings);
    Check(left.at("reason") == "CommandLimit" && left.at("commands") == 4 &&
        left.at("winner") == 0 && left.at("replayVerified") == true &&
        left.at("commandLog") == right.at("commandLog") &&
        left.at("finalStateHash") == right.at("finalStateHash") &&
        left.at("initialDecks") == decks, "Deterministic capped game or reproduction record failed");
    Check(VerifyRecordedMatch(proto, Json::parse(left.dump())), "Serialized replay did not verify");
    auto altered = left;
    altered["commandLog"][0]["afterHash"] = 0;
    Check(!VerifyRecordedMatch(proto, altered), "Replay accepted a mismatched hash");
    for (auto stage : TimingStages)
    {
        Check(!left.at("timingUs").at(stage).empty(), "Missing offline timing samples");
    }
    settings.MaxCommands = 100;
    settings.MaxTurns = 1;
    Check(run(settings).at("reason") == "TurnLimit", "Turn limit must have its own classification");
    InvalidAgent invalid;
    auto const failed = RunMatch(proto, decks, settings, {&invalid, &invalid});
    Check(failed.at("reason") == "InvalidAgentOrder" && failed.at("commands") == 0 &&
        failed.at("initialDecks") == decks && failed.at("replayVerified") == true,
        "Invalid agent must preserve a deterministic error record");
}
}

int main()
{
    try
    {
        auto const alpha01 = LoadProfile(DefaultDataDirectory(), "alpha01");
        auto const alpha02 = LoadProfile(DefaultDataDirectory(), "alpha02");
        auto const decks01 = ShuffledDecks(alpha01, {"YakouAlphaGrave", "YakouAlphaGuard"}, 19);
        auto const decks02 = ShuffledDecks(alpha02, {"Alpha02Onmyoryo", "Alpha02BloodOni"}, 21);
        ObservationPrivacy(alpha01, decks01);
        UtilityRules(alpha01, decks01);
        BeamCombo(alpha01, decks01);
        BeamCombo(alpha02, decks02);
        BeamInformationBoundary(alpha01, decks01);
        ForwardTransitions(alpha01, decks01);
        ForwardTransitions(alpha02, decks02);
        ForwardTriggerAllowance(alpha01, decks01);
        ForwardTriggerAllowance(alpha02, decks02);
        EmptyOptionalBoundary(alpha01, decks01);
        GreedyReplay(alpha01, decks01);
        GreedyReplay(alpha02, decks02);
        MainAndCombat(alpha01, decks01);
        PrivateChoiceAndProbe(alpha02, decks02);
        OptionalNecromancy(alpha01, decks01);
        OptionalNecromancy(alpha02, decks02);
        ReplacementFizzle(alpha01, decks01);
        ReplacementFizzle(alpha02, decks02);
        TriggerAllowances(alpha01, decks01);
        TriggerAllowances(alpha02, decks02);
        SpecialSummonWithExhaustedTrigger(alpha01, decks01);
        SpecialSummonWithExhaustedTrigger(alpha02, decks02);
        EffectMillShortage(alpha01, decks01);
        EffectMillShortage(alpha02, decks02);
        ProgressionSeeds(alpha01, alpha02);
        Runner(alpha01, decks01);
        Runner(alpha02, decks02);
        std::cout << "Yakou AI privacy, actions, simulation and replay passed\n";
        return 0;
    }
    catch (std::exception const& error)
    {
        std::cerr << "YakouAiTests: " << error.what() << '\n';
        return 1;
    }
}
