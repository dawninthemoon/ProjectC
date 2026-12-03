#include "CardCatalog.hpp"
#include "YakouAi.hpp"
#include "YakouCommandGateway.hpp"
#include "YakouHeadless.hpp"
#include "YakouSession.hpp"

#include <algorithm>
#include <array>
#include <functional>
#include <iostream>
#include <map>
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
    Check(reply.at("Accepted") == true, "Gateway rejected test action");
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
        MainAndCombat(alpha01, decks01);
        PrivateChoiceAndProbe(alpha02, decks02);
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
