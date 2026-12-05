#pragma once

#include "YakouForward.hpp"
#include "YakouUtility.hpp"

#include <array>

namespace ProjectC::AI
{
struct BeamSettings
{
    std::size_t Width = 8;
    std::size_t Depth = 3;
    std::size_t MaxExpanded = 24;
    std::size_t MaxEvaluations = 80;
};

struct BeamDecision
{
    std::size_t Expanded = 0;
    std::size_t Evaluated = 0;
    std::size_t ReachedDepth = 0;
    bool ExhaustedBudget = false;
    bool GreedyFallback = true;
    bool ChangedFirst = false;
};

class BeamSearchAgent final : public Agent
{
public:
    BeamSearchAgent(ForwardModel const& model, UtilityEvaluator const& evaluator,
                    BeamSettings settings = {}, std::size_t diagnosticLimit = 0);

    [[nodiscard]] bool UsesPlanningObservation() const override { return _settings.Depth > 1; }
    [[nodiscard]] std::vector<std::size_t> Rank(
        PlayerObservation const& observation, std::span<Json const> proposals) override;
    [[nodiscard]] Json Statistics() const;
    [[nodiscard]] Json const& Diagnostics() const { return _diagnostics; }
    [[nodiscard]] BeamDecision const& LastDecision() const { return _last; }

private:
    ForwardModel const& _model;
    UtilityEvaluator const& _evaluator;
    BeamSettings _settings;
    std::size_t _diagnosticLimit;
    BeamDecision _last;
    std::size_t _decisions = 0;
    std::size_t _evaluated = 0;
    std::size_t _expanded = 0;
    std::size_t _budget = 0;
    std::size_t _fallback = 0;
    std::size_t _changed = 0;
    std::vector<std::size_t> _depths;
    std::array<std::size_t, 6> _boundaries{};
    Json _diagnostics = Json::array();
};
}
