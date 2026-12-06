#include "CardCatalog.hpp"
#include "YakouHeadless.hpp"
#include "YakouUtility.hpp"
#include "YakouBeam.hpp"
#include "YakouPrototype.hpp"

#include <algorithm>
#include <array>
#include <charconv>
#include <cmath>
#include <filesystem>
#include <fstream>
#include <iostream>
#include <map>
#include <numeric>
#include <random>
#include <stdexcept>
#include <string>
#include <string_view>

namespace
{
using namespace ProjectC::AI;

struct Options
{
    std::string Profile = "alpha01";
    std::array<std::string, 2> DeckIds;
    std::filesystem::path Data = ProjectC::Network::DefaultDataDirectory();
    std::filesystem::path Output;
    std::filesystem::path Replay;
    MatchSettings Match;
    BeamSettings Beam;
    std::array<std::string, 2> Agents{"random", "random"};
    std::size_t Explain = 0;
    std::size_t Games = 1;
};

template<typename T>
T Number(std::string_view value)
{
    T result{};
    auto const [end, error] = std::from_chars(value.data(), value.data() + value.size(), result);
    if (error != std::errc{} || end != value.data() + value.size())
    {
        throw std::invalid_argument("Invalid number: " + std::string(value));
    }
    return result;
}

Options Parse(int argc, char* argv[])
{
    Options options;
    for (int index = 1; index < argc; index += 2)
    {
        if (index + 1 >= argc)
        {
            throw std::invalid_argument("Missing option value");
        }
        std::string_view const flag = argv[index];
        std::string const value = argv[index + 1];
        if (flag == "--profile")
        {
            options.Profile = value;
        }
        else if (flag == "--deck1" || flag == "--deck2")
        {
            options.DeckIds[flag == "--deck1" ? 0 : 1] = value;
        }
        else if (flag == "--agent1" || flag == "--agent2")
        {
            if (value != "random" && value != "greedy" && value != "beam")
            {
                throw std::invalid_argument("Agent must be random, greedy or beam");
            }
            options.Agents[flag == "--agent1" ? 0 : 1] = value;
        }
        else if (flag == "--beam-width")
        {
            options.Beam.Width = Number<std::size_t>(value);
        }
        else if (flag == "--beam-depth")
        {
            options.Beam.Depth = Number<std::size_t>(value);
        }
        else if (flag == "--beam-nodes")
        {
            options.Beam.MaxExpanded = Number<std::size_t>(value);
        }
        else if (flag == "--beam-evaluations")
        {
            options.Beam.MaxEvaluations = Number<std::size_t>(value);
        }
        else if (flag == "--explain")
        {
            constexpr std::size_t MaxDiagnosticDecisions = 32;
            options.Explain = Number<std::size_t>(value);
            if (options.Explain > MaxDiagnosticDecisions)
            {
                throw std::invalid_argument("At most 32 decisions can be explained per seat and match");
            }
        }
        else if (flag == "--game-seed")
        {
            options.Match.GameSeed = Number<std::uint64_t>(value);
        }
        else if (flag == "--agent-seed")
        {
            options.Match.AgentSeed = Number<std::uint64_t>(value);
        }
        else if (flag == "--first-player")
        {
            options.Match.FirstPlayer = Number<int>(value);
        }
        else if (flag == "--games")
        {
            options.Games = Number<std::size_t>(value);
        }
        else if (flag == "--max-turns")
        {
            options.Match.MaxTurns = Number<int>(value);
        }
        else if (flag == "--max-commands")
        {
            options.Match.MaxCommands = Number<std::size_t>(value);
        }
        else if (flag == "--output")
        {
            options.Output = value;
        }
        else if (flag == "--replay")
        {
            options.Replay = value;
        }
        else if (flag == "--data")
        {
            options.Data = value;
        }
        else
        {
            throw std::invalid_argument("Unknown option: " + std::string(flag));
        }
    }
    if (!options.Replay.empty())
    {
        return options;
    }
    if (options.Output.empty() || options.Games == 0 ||
        (options.Match.FirstPlayer != 1 && options.Match.FirstPlayer != 2) ||
        options.Match.MaxTurns < 1 || options.Match.MaxCommands == 0)
    {
        throw std::invalid_argument("Output, positive limits and a valid first player are required");
    }
    for (auto& deck : options.DeckIds)
    {
        if (deck.empty())
        {
            deck = options.Profile == "alpha02" ? "Alpha02Onmyoryo" : "YakouAlphaGrave";
        }
    }
    options.Match.DiagnosticDecisions = options.Explain;
    return options;
}

void Write(std::filesystem::path const& path, Json const& data)
{
    std::ofstream file(path);
    file.exceptions(std::ios::badbit | std::ios::failbit);
    file << data.dump(2) << '\n';
    file.close();
}

bool Replay(Options const& options)
{
    std::ifstream file(options.Replay);
    if (!file)
    {
        throw std::invalid_argument("Cannot open match record");
    }
    auto const record = Json::parse(file);
    auto const catalog = LoadProfile(options.Data, record.at("profile").get<std::string>());
    bool const verified = VerifyRecordedMatch(catalog, record);
    std::cout << (verified ? "Replay verified" : "Replay mismatch") << '\n';
    return verified;
}

Json TimingSummary(std::vector<double>& samples)
{
    std::sort(samples.begin(), samples.end());
    auto const count = samples.size();
    auto const mean = count == 0 ? 0 : std::accumulate(samples.begin(), samples.end(), 0.) / count;
    auto const p95 = count == 0 ? 0 : samples[static_cast<std::size_t>(std::ceil(.95 * count)) - 1];
    return {{"count", count}, {"meanUs", mean}, {"p95Us", p95}};
}

bool Run(Options const& options)
{
    auto const catalog = LoadProfile(options.Data, options.Profile);
    auto decks = ShuffledDecks(catalog, options.DeckIds, options.Match.GameSeed);
    UtilityEvaluator const evaluator(catalog.Cards.at("Cards"));
    ForwardModel const model(catalog.Cards.at("Cards"));
    // A new directory prevents accidental overwrite of a previous reproduction.
    if (!std::filesystem::create_directory(options.Output))
    {
        throw std::invalid_argument("Output must be a new local directory");
    }
#ifndef _WIN32
    std::filesystem::permissions(options.Output, std::filesystem::perms::owner_all,
        std::filesystem::perm_options::replace);
#endif
    Json reasons = Json::object();
    Json winners = Json::object();
    Json actionCounts = Json::object();
    std::vector<double> decisionTimes;
    std::map<std::string, std::vector<double>> stageTimes;
    std::size_t finished = 0;
    std::size_t replays = 0;
    std::size_t probeRejections = 0;
    std::size_t commandRejections = 0;
    std::size_t commands = 0;
    double time = 0;
    double playTime = 0;
    for (std::size_t index = 0; index < options.Games; ++index)
    {
        auto settings = options.Match;
        settings.GameSeed += index;
        settings.AgentSeed += index;
        if (index != 0)
        {
            decks = ShuffledDecks(catalog, options.DeckIds, settings.GameSeed);
        }
        std::mt19937_64 seeds(settings.AgentSeed);
        RandomAgent first(seeds());
        RandomAgent second(seeds());
        GreedyAgent firstGreedy(evaluator, options.Explain);
        GreedyAgent secondGreedy(evaluator, options.Explain);
        BeamSearchAgent firstBeam(model, evaluator, options.Beam, options.Explain);
        BeamSearchAgent secondBeam(model, evaluator, options.Beam, options.Explain);
        auto select = [](std::string const& name, RandomAgent& random, GreedyAgent& greedy, BeamSearchAgent& beam) -> Agent*
        {
            if (name == "beam")
            {
                return &beam;
            }
            if (name == "greedy")
            {
                return &greedy;
            }
            return &random;
        };
        auto result = RunMatch(catalog, decks, settings,
            {select(options.Agents[0], first, firstGreedy, firstBeam),
             select(options.Agents[1], second, secondGreedy, secondBeam)});
        result["agents"] = options.Agents;
        if (std::ranges::find(options.Agents, "beam") != options.Agents.end())
        {
            result["beamStatistics"] = {firstBeam.Statistics(), secondBeam.Statistics()};
            result["beamSettings"] = {{"width", options.Beam.Width}, {"depth", options.Beam.Depth},
                {"maxExpanded", options.Beam.MaxExpanded}, {"maxEvaluations", options.Beam.MaxEvaluations}};
        }
        if (options.Explain > 0)
        {
            result["greedyRankDiagnostics"] = {firstGreedy.Diagnostics(), secondGreedy.Diagnostics()};
            result["beamRankDiagnostics"] = {firstBeam.Diagnostics(), secondBeam.Diagnostics()};
        }
        result["profile"] = options.Profile;
        result["deckIds"] = options.DeckIds;
        auto const reason = result.at("reason").get<std::string>();
        reasons[reason] = reasons.value(reason, 0) + 1;
        if (reason == "DeckExhausted" || reason == "WinnerDecided")
        {
            ++finished;
            auto const key = std::to_string(result.at("winner").get<int>());
            winners[key] = winners.value(key, 0) + 1;
        }
        replays += result.at("replayVerified").get<bool>() ? 1 : 0;
        probeRejections += result.at("probeRejections").get<std::size_t>();
        commandRejections += result.at("commandRejections").get<std::size_t>();
        commands += result.at("commands").get<std::size_t>();
        time += result.at("totalUs").get<double>();
        playTime += result.value("playUs", 0.);
        auto const samples = result.at("decisionUs").get<std::vector<double>>();
        decisionTimes.insert(decisionTimes.end(), samples.begin(), samples.end());
        for (auto stage : TimingStages)
        {
            auto const values = result.at("timingUs").at(stage).get<std::vector<double>>();
            auto& aggregate = stageTimes[stage];
            aggregate.insert(aggregate.end(), values.begin(), values.end());
        }
        for (auto const& attempt : result.at("commandLog"))
        {
            if (attempt.at("accepted") == true)
            {
                auto const type = attempt.at("command").at("Type").get<std::string>();
                actionCounts[type] = actionCounts.value(type, 0) + 1;
            }
        }
        Write(options.Output / ("match-" + std::to_string(index + 1) + ".json"), result);
    }

    Json timing = Json::object();
    for (auto& [stage, samples] : stageTimes)
    {
        timing[stage] = TimingSummary(samples);
    }
    auto const decisions = TimingSummary(decisionTimes);
    constexpr double MicrosecondsPerSecond = 1'000'000.;
    double const seconds = time / MicrosecondsPerSecond;
    Json const summary = {{"profile", options.Profile}, {"deckIds", options.DeckIds}, {"agents", options.Agents},
        {"gameSeed", options.Match.GameSeed}, {"agentSeed", options.Match.AgentSeed},
        {"firstPlayer", options.Match.FirstPlayer}, {"maxTurns", options.Match.MaxTurns},
        {"maxCommands", options.Match.MaxCommands}, {"games", options.Games}, {"finished", finished},
        {"reasons", reasons}, {"winners", winners}, {"verifiedReplays", replays},
        {"probeRejections", probeRejections}, {"commandRejections", commandRejections},
        {"commands", commands}, {"actionCounts", actionCounts}, {"decisionCount", decisions.at("count")},
        {"meanDecisionUs", decisions.at("meanUs")}, {"p95DecisionUs", decisions.at("p95Us")}, {"timing", timing}, {"matchAndReplaySeconds", seconds},
        {"matchSeconds", playTime / MicrosecondsPerSecond},
        {"matchesPerSecond", seconds > 0. ? options.Games / seconds : 0.}};
    Write(options.Output / "summary.json", summary);
    std::cout << summary.dump(2) << '\n';
    return finished == options.Games && replays == options.Games;
}
}

int main(int argc, char* argv[])
{
    try
    {
        if (argc == 2 && std::string_view(argv[1]) == "--help")
        {
            std::cout << "ProjectCYakouHeadless --profile alpha01|alpha02 --deck1 ID --deck2 ID\n"
                "  --agent1 random|greedy|beam --agent2 random|greedy|beam --explain N\n"
                "  --beam-width N --beam-depth N --beam-nodes N --beam-evaluations N\n"
                "  --game-seed N --agent-seed N --first-player 1|2 --games N\n"
                "  --max-turns N --max-commands N --data DIRECTORY --output NEW_DIRECTORY\n"
                "  --replay MATCH_JSON [--data DIRECTORY]\n";
            return 0;
        }
        auto const options = Parse(argc, argv);
        return (options.Replay.empty() ? Run(options) : Replay(options)) ? 0 : 2;
    }
    catch (std::exception const& error)
    {
        std::cerr << error.what() << '\n';
        return 1;
    }
}
