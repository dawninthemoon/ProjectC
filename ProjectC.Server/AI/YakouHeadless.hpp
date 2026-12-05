#pragma once

#include "YakouAi.hpp"

#include <array>
#include <filesystem>
#include <string>

namespace ProjectC::AI
{
struct MatchSettings
{
    std::uint64_t GameSeed = 1;
    std::uint64_t AgentSeed = 1;
    int FirstPlayer = 1;
    int MaxTurns = 100;
    std::size_t MaxCommands = 1000;
    std::size_t DiagnosticDecisions = 0;
};

inline constexpr std::array TimingStages{
    "candidateGeneration", "agentRank", "probeCopy", "probeApply",
    "commandCopy", "commandApply", "sessionDispatch", "probeDecision", "fullDecision",
};

using Decks = std::array<std::vector<int>, 2>;

[[nodiscard]] Network::YakouPrototype LoadProfile(std::filesystem::path const& data, std::string const& profile);
[[nodiscard]] Decks ShuffledDecks(Network::YakouPrototype const& catalog,
                                std::array<std::string, 2> const& deckIds, std::uint64_t seed);

// The result contains server-private audit data. Only the local runner uses it.
[[nodiscard]] Json RunMatch(Network::YakouPrototype const& catalog, Decks const& decks,
                            MatchSettings const& settings, std::array<Agent*, 2> const& agents);
[[nodiscard]] bool VerifyRecordedMatch(Network::YakouPrototype const& catalog, Json const& record);
}
