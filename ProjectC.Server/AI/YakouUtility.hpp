#pragma once

#include "YakouAi.hpp"

#include <map>

namespace ProjectC::AI
{
struct UtilityWeights
{
    int Life = 45;
    int Presence = 24;
    int Attack = 10;
    int Health = 6;
    int Readiness = 4;
    int ExtraBlock = 7;
    int Hand = 20;
    int Resource = 11;
    int Graveyard = 4;
    int DrawShortage = 140;
    int Terminal = 10000;
};

struct UtilityScore
{
    int Life = 0;
    int Field = 0;
    int Readiness = 0;
    int Hand = 0;
    int Resources = 0;
    int Graveyard = 0;
    int DeckSafety = 0;
    int Context = 0;

    [[nodiscard]] int Total() const;
};

// Public catalog definitions and one authorized observation are the only inputs
// to this heuristic. Its projected values cannot approve or execute a command.
class UtilityEvaluator
{
public:
    explicit UtilityEvaluator(Json const& publicCards, UtilityWeights weights = {});

    [[nodiscard]] UtilityScore Evaluate(PlayerObservation const& observation) const;
    [[nodiscard]] std::vector<UtilityScore> EstimateActions(
        PlayerObservation const& observation, std::span<Json const> proposals) const;

private:
    std::map<int, Json> _definitions;
    UtilityWeights _weights;
};

class GreedyAgent final : public Agent
{
public:
    explicit GreedyAgent(UtilityEvaluator const& evaluator, std::size_t diagnosticLimit = 0);
    [[nodiscard]] std::vector<std::size_t> Rank(
        PlayerObservation const& observation, std::span<Json const> proposals) override;
    [[nodiscard]] Json const& Diagnostics() const { return _diagnostics; }

private:
    UtilityEvaluator const& _evaluator;
    std::size_t _diagnosticLimit;
    Json _diagnostics = Json::array();
};
}
