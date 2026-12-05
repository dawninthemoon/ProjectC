#include "YakouHeadless.hpp"
#include "YakouPrototype.hpp"
#include "YakouRandom.hpp"
#include "YakouSession.hpp"

#include <algorithm>
#include <chrono>
#include <stdexcept>
#include <string_view>

namespace ProjectC::AI
{
namespace
{
using Clock = std::chrono::steady_clock;
constexpr std::array<char const*, 2> Connections = {"headless-one", "headless-two"};

double Microseconds(Clock::duration time)
{
    return std::chrono::duration<double, std::micro>(time).count();
}

int DecisionSeat(Network::YakouMatch const& match)
{
    int const priority = match.PriorityPlayer();
    if (priority != 0)
    {
        return priority;
    }
    if (!match.PendingEffects().empty())
    {
        return match.PendingEffects().front().Player;
    }
    return match.Phase() == Network::YakouPhase::AssignBlockers ||
           match.Phase() == Network::YakouPhase::RaidResponse
        ? 3 - match.ActivePlayer() : match.ActivePlayer();
}

bool ValidOrder(std::vector<std::size_t> const& order, std::size_t count)
{
    if (order.size() != count)
    {
        return false;
    }
    std::vector<bool> seen(count);
    for (auto index : order)
    {
        if (index >= count || seen[index])
        {
            return false;
        }
        seen[index] = true;
    }
    return true;
}
}

Network::YakouPrototype LoadProfile(std::filesystem::path const& data, std::string const& profile)
{
    if (profile == "alpha01")
    {
        return Network::YakouPrototype::Load(data / "YakouPrototype");
    }
    if (profile == "alpha02")
    {
        return Network::YakouPrototype::LoadAuthoringSnapshot(data / "Alpha02" / "AuthoringSnapshot.json", true);
    }
    throw std::invalid_argument("Profile must be alpha01 or alpha02");
}

Decks ShuffledDecks(Network::YakouPrototype const& catalog, std::array<std::string, 2> const& deckIds,
                    std::uint64_t seed)
{
    Decks decks;
    std::mt19937_64 deckSeeds(seed);
    for (std::size_t seat = 0; seat < decks.size(); ++seat)
    {
        auto const& available = catalog.Decks.at("Decks");
        auto const deck = std::find_if(available.begin(), available.end(), [&](Json const& item)
            { return item.at("Id") == deckIds[seat]; });
        if (deck == available.end())
        {
            throw std::invalid_argument("Unknown deck: " + deckIds[seat]);
        }
        decks[seat] = deck->at("Cards").get<std::vector<int>>();
        std::mt19937_64 random(deckSeeds());
        Shuffle(decks[seat], random);
    }
    return decks;
}

Json RunMatch(Network::YakouPrototype const& catalog, Decks const& decks, MatchSettings const& settings,
              std::array<Agent*, 2> const& agents)
{
    auto const start = Clock::now();
    Json result = {{"gameSeed", settings.GameSeed}, {"agentSeed", settings.AgentSeed},
        {"firstPlayer", settings.FirstPlayer}, {"initialDecks", decks}, {"maxTurns", settings.MaxTurns},
        {"maxCommands", settings.MaxCommands}, {"probeRejections", 0}, {"commandRejections", 0},
        {"automaticCommands", 0}, {"decisionUs", Json::array()}, {"commandLog", Json::array()},
        {"reason", "Exception"}, {"replayVerified", false}, {"winner", 0}, {"turn", 0}, {"commands", 0}};
    for (auto stage : TimingStages)
    {
        result["timingUs"][stage] = Json::array();
    }
    result["seatDecisionUs"] = Json::array();
    for (int seat : {1, 2})
    {
        result["seatDecisionUs"].push_back({{"seat", seat}, {"rank", Json::array()},
            {"probe", Json::array()}, {"full", Json::array()}});
    }
    std::array<std::size_t, 2> diagnostics{};
    if (settings.DiagnosticDecisions > 0)
    {
        result["rankedDispatches"] = Json::array();
    }
    auto sample = [&](char const* stage, Clock::duration duration)
    {
        result["timingUs"][stage].push_back(Microseconds(duration));
    };
    try
    {
        if ((settings.FirstPlayer != 1 && settings.FirstPlayer != 2) ||
            settings.MaxTurns < 1 || settings.MaxCommands == 0 || agents[0] == nullptr || agents[1] == nullptr)
        {
            throw std::invalid_argument("Invalid headless match settings");
        }
        Network::YakouSession session(catalog, settings.FirstPlayer, decks, settings.GameSeed);
        for (std::size_t index = 0; index < Connections.size(); ++index)
        {
            session.Bind(static_cast<int>(index) + 1, Connections[index]);
        }
        LegalActionProvider provider(catalog);
        try
        {
            while (session.Match().Phase() != Network::YakouPhase::Finished)
            {
                auto const& match = session.Match();
                if (match.TurnNumber() > settings.MaxTurns)
                {
                    result["reason"] = "TurnLimit";
                    break;
                }
                if (session.Audit().size() >= settings.MaxCommands)
                {
                    result["reason"] = "CommandLimit";
                    break;
                }

                int const actor = DecisionSeat(match);
                auto const index = static_cast<std::size_t>(actor - 1);
                PlayerObservation const observation{actor, session.Snapshot(Connections[index], false, agents[index]->UsesPlanningObservation())};
                auto const choice = observation.State.find("PendingSelection");
                bool const automatic = match.PriorityPlayer() == 0 && choice != observation.State.end() &&
                    choice->at("Status") == "Ready" && choice->at("MaxCount") == 0;

                Json command;
                if (automatic)
                {
                    // Legacy phases can expose a targetless queue head. Run it
                    // as a server step through the same audited command boundary.
                    command = {{"Type", "ChooseEffect"}, {"TargetIds", Json::array()}};
                    result["automaticCommands"] = result.at("automaticCommands").get<int>() + 1;
                }
                else
                {
                    auto const begin = Clock::now();
                    auto const proposals = provider.Propose(observation);
                    auto const generated = Clock::now();
                    sample("candidateGeneration", generated - begin);
                    if (proposals.empty())
                    {
                        result["reason"] = "NoCandidate";
                        result["stalledObservation"] = observation.State;
                        break;
                    }
                    auto const rankStart = Clock::now();
                    auto const order = agents[index]->Rank(observation, proposals);
                    auto const ranked = Clock::now();
                    sample("agentRank", ranked - rankStart);
                    auto& seatSamples = result["seatDecisionUs"][index];
                    seatSamples["rank"].push_back(Microseconds(ranked - rankStart));
                    result["decisionUs"].push_back(Microseconds((generated - begin) + (ranked - rankStart)));
                    if (!ValidOrder(order, proposals.size()))
                    {
                        result["reason"] = "InvalidAgentOrder";
                        break;
                    }
                    // Never return probe outcomes or authoritative hashes to the
                    // agent. The first approved entry in a uniform permutation
                    // is uniform over the approved subset.
                    auto const probeStart = Clock::now();
                    std::size_t approvedRank = 0;
                    for (auto selected : order)
                    {
                        std::string rejection;
                        Network::YakouCommandTiming timing;
                        bool const approved = Network::ProbeYakouCommand(match, actor, proposals[selected], &rejection, &timing);
                        sample("probeCopy", timing.Copy);
                        sample("probeApply", timing.Apply);
                        if (approved)
                        {
                            command = proposals[selected];
                            break;
                        }
                        ++approvedRank;
                        result["probeRejections"] = result.at("probeRejections").get<int>() + 1;
                        result["lastRejectedProbe"] = {{"seat", actor}, {"command", proposals[selected]},
                            {"reason", rejection}};
                    }
                    auto const probeEnd = Clock::now();
                    sample("probeDecision", probeEnd - probeStart);
                    sample("fullDecision", probeEnd - begin);
                    seatSamples["probe"].push_back(Microseconds(probeEnd - probeStart));
                    seatSamples["full"].push_back(Microseconds(probeEnd - begin));
                    if (diagnostics[index] < settings.DiagnosticDecisions)
                    {
                        result["rankedDispatches"].push_back({{"seat", actor}, {"decision", diagnostics[index]++},
                            {"auditIndex", session.Audit().size()}, {"approvedRank", command.is_null()
                                ? Json(nullptr) : Json(approvedRank)}, {"proposal", command}});
                    }
                    if (command.is_null())
                    {
                        result["reason"] = "NoApprovedCandidate";
                        result["stalledObservation"] = observation.State;
                        result["proposals"] = proposals;
                        break;
                    }
                }

                Network::YakouCommandTiming timing;
                auto const dispatchStart = Clock::now();
                auto const reply = session.Dispatch(Connections[index],
                    "ai-" + std::to_string(session.Audit().size()), command, &timing);
                sample("sessionDispatch", Clock::now() - dispatchStart);
                sample("commandCopy", timing.Copy);
                sample("commandApply", timing.Apply);
                if (reply.at("Accepted") != true)
                {
                    result["commandRejections"] = result.at("commandRejections").get<int>() + 1;
                    result["reason"] = "CommandRejected";
                    result["rejectedCommand"] = {{"seat", actor}, {"command", command}, {"reason", reply.at("Reason")}};
                    break;
                }
            }
        }
        catch (std::exception const& error)
        {
            result["reason"] = "Exception";
            result["error"] = error.what();
        }
        auto const& match = session.Match();
        if (match.Phase() == Network::YakouPhase::Finished)
        {
            auto const& journal = match.Journal();
            result["reason"] = !journal.empty() && std::string_view(journal.back()).starts_with("DeckExhausted:")
                ? "DeckExhausted" : "WinnerDecided";
        }
        result["winner"] = match.WinnerPlayer();
        result["turn"] = match.TurnNumber();
        result["finalBoard"] = Json::array();
        for (int seat : {1, 2})
        {
            auto const& player = match.Player(seat);
            Json field = Json::array();
            for (auto const& unit : player.Field)
            {
                if (unit)
                {
                    field.push_back({{"definitionId", unit->DefinitionId}, {"attack", unit->Attack()},
                                     {"hp", unit->Hp()}, {"countdown", unit->Countdown}});
                }
            }
            result["finalBoard"].push_back({{"life", player.Life}, {"field", std::move(field)}});
        }
        result["commands"] = session.Sequence();
        result["finalStateHash"] = match.ServerStateHash();
        for (auto const& attempt : session.Audit())
        {
            result["commandLog"].push_back({{"seat", attempt.Seat}, {"command", attempt.Command},
                {"accepted", attempt.Accepted}, {"beforeHash", attempt.BeforeHash}, {"afterHash", attempt.AfterHash}});
        }
        result["playUs"] = Microseconds(Clock::now() - start);
        result["replayVerified"] = session.VerifyReplay();
        if (result.at("replayVerified") != true)
        {
            result["preReplayReason"] = result.at("reason");
            result["reason"] = "ReplayMismatch";
        }
    }
    catch (std::exception const& error)
    {
        result["reason"] = "Exception";
        result["error"] = error.what();
    }
    result["totalUs"] = Microseconds(Clock::now() - start);
    return result;
}

bool VerifyRecordedMatch(Network::YakouPrototype const& catalog, Json const& record)
{
    Network::YakouSession session(catalog, record.at("firstPlayer").get<int>(),
        record.at("initialDecks").get<Decks>(), record.at("gameSeed").get<std::uint64_t>());
    for (std::size_t index = 0; index < Connections.size(); ++index)
    {
        session.Bind(static_cast<int>(index) + 1, Connections[index]);
    }
    for (auto const& attempt : record.at("commandLog"))
    {
        auto const seat = attempt.at("seat").get<int>();
        if ((seat != 1 && seat != 2) || session.Match().ServerStateHash() != attempt.at("beforeHash"))
        {
            return false;
        }
        auto const reply = session.Dispatch(Connections[static_cast<std::size_t>(seat - 1)],
            "replay-" + std::to_string(session.Audit().size()), attempt.at("command"));
        if (reply.at("Accepted") != attempt.at("accepted") ||
            session.Match().ServerStateHash() != attempt.at("afterHash"))
        {
            return false;
        }
    }
    return session.Sequence() == record.at("commands") &&
        session.Match().ServerStateHash() == record.at("finalStateHash");
}

}
