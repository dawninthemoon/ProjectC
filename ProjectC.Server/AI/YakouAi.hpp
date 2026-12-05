#pragma once

#include "Protocol.hpp"

#include <cstddef>
#include <cstdint>
#include <random>
#include <span>
#include <vector>

namespace ProjectC::Network
{
struct YakouPrototype;
}

namespace ProjectC::AI
{
using Network::Json;

// Value copied from exactly one seat's authorized viewer projection.
struct PlayerObservation
{
    int Seat;
    Json State;
};

class LegalActionProvider
{
public:
    explicit LegalActionProvider(Network::YakouPrototype const& catalog);

    // Bounded proposals from observable state. The runner validates the
    // preference order using the authoritative gateway, outside the agent.
    [[nodiscard]] std::vector<Json> Propose(PlayerObservation const& observation) const;

private:
    std::vector<int> freeMainSpells_;
};

class Agent
{
public:
    virtual ~Agent() = default;
    [[nodiscard]] virtual bool UsesPlanningObservation() const { return false; }

    [[nodiscard]] virtual std::vector<std::size_t> Rank(
        PlayerObservation const& observation, std::span<Json const> proposals) = 0;
};

class RandomAgent final : public Agent
{
public:
    explicit RandomAgent(std::uint64_t seed) : random_(seed) {}

    [[nodiscard]] std::vector<std::size_t> Rank(
        PlayerObservation const& observation, std::span<Json const> proposals) override;

private:
    std::mt19937_64 random_;
};
}
