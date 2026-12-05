#include "YakouBeam.hpp"

#include <algorithm>
#include <chrono>
#include <numeric>
#include <set>
#include <stdexcept>
#include <utility>

namespace ProjectC::AI
{
namespace
{
struct SearchNode
{
    ForwardPosition Position;
    std::size_t First;
    int Score;
    Json Trace;
};

Json TraceStep(Json const& action, int value, ForwardPosition const& position)
{
    auto const& player = position.View.State.at("Players").at(position.View.Seat - 1);
    Json slots = Json::array();
    for (auto const& unit : player.at("FieldSlots"))
    {
        slots.push_back(unit.is_null() ? Json(nullptr) : Json{{"id", unit.at("Id")}, {"definition", unit.at("DefinitionId")},
            {"attack", unit.at("Attack")}, {"hp", unit.at("Hp")}, {"countdown", unit.at("AttackCounter")}});
    }
    return {{"action", action}, {"value", value}, {"ownField", std::move(slots)},
            {"hand", player.at("HandCount")}, {"graveyard", player.at("Graveyard").size()}, {"ki", player.at("Ki")},
            {"normalSummons", player.at("NormalSummonsUsed")}, {"manifestations", player.at("ManifestationsUsed")}};
}

void KeepBest(std::vector<SearchNode>& nodes, std::size_t width)
{
    std::stable_sort(nodes.begin(), nodes.end(), [](SearchNode const& a, SearchNode const& b)
    {
        return a.Score > b.Score;
    });
    if (nodes.size() > width)
    {
        nodes.erase(nodes.begin() + width, nodes.end());
    }
}
}

BeamSearchAgent::BeamSearchAgent(ForwardModel const& model, UtilityEvaluator const& evaluator,
                                 BeamSettings settings, std::size_t diagnosticLimit)
    : _model(model), _evaluator(evaluator), _settings(settings), _diagnosticLimit(diagnosticLimit)
{
    constexpr std::size_t MaximumWidth = 64;
    constexpr std::size_t MaximumDepth = 16;
    constexpr std::size_t MaximumBudget = 4096;
    if (settings.Width == 0 || settings.Width > MaximumWidth ||
        settings.Depth == 0 || settings.Depth > MaximumDepth ||
        settings.MaxEvaluations > MaximumBudget || settings.MaxExpanded > MaximumBudget)
    {
        throw std::invalid_argument("Beam limits are outside the supported range");
    }
    _depths.resize(settings.Depth + 1);
}

std::vector<std::size_t> BeamSearchAgent::Rank(PlayerObservation const& view, std::span<Json const> proposals)
{
    _last = {};
    bool const explain = _diagnostics.size() < _diagnosticLimit;
    if (proposals.empty())
    {
        return {};
    }
    if (proposals.size() == 1 && !explain)
    {
        return {0};
    }
    using Clock = std::chrono::steady_clock;
    auto const began = explain ? Clock::now() : Clock::time_point{};
    auto const estimates = _evaluator.EstimateActions(view, proposals);
    std::vector<int> scores;
    scores.reserve(estimates.size());
    for (auto const& estimate : estimates)
    {
        scores.push_back(estimate.Total());
    }
    std::vector<std::size_t> order(scores.size());
    std::iota(order.begin(), order.end(), std::size_t{0});
    auto sortOrder = [&]
    {
        std::stable_sort(order.begin(), order.end(), [&](std::size_t a, std::size_t b)
        {
            return scores[a] > scores[b];
        });
    };
    sortOrder();
    auto const rankedGreedy = explain ? Clock::now() : Clock::time_point{};
    std::size_t const greedyFirst = order.front();
    std::vector<Json> promoted;
    if (explain)
    {
        promoted.resize(order.size());
    }
    Json bestTrace = Json::array();
    int bestTraceScore = 0;
    SearchBoundary stop = SearchBoundary::Open;
    if (proposals.size() > 1 && _settings.Depth > 1 && _settings.MaxEvaluations > 0 && _settings.MaxExpanded > 0 &&
        view.State.at("Phase") == "Main" && view.State.at("PriorityPlayerId") == 0)
    {
        auto const root = _model.Root(view);
        stop = root.Boundary;
        if (stop == SearchBoundary::Open)
        {
            int const base = _evaluator.Evaluate(root.View).Total();
            std::vector<SearchNode> frontier;
            std::set<std::string> placements;
            auto transition = [&](ForwardPosition const& parent, Json const& action)
            {
                ++_last.Evaluated;
                auto node = _model.Apply(parent, action);
                ++_boundaries[static_cast<std::size_t>(node.Boundary)];
                return node;
            };
            for (auto const index : order)
            {
                auto const& proposal = proposals[index];
                auto const& type = proposal.at("Type").get_ref<std::string const&>();
                if (type != "Summon" && type != "Manifest" && type != "ChooseEffect")
                {
                    continue;
                }
                // Only one representative for otherwise identical placements
                // competes for frontier width. Root fallback still ranks all.
                std::string placement;
                if (type == "Summon")
                {
                    auto key = proposal;
                    key.erase("Slot");
                    placement = key.dump();
                    if (placements.contains(placement))
                    {
                        continue;
                    }
                }
                if (_last.Evaluated >= _settings.MaxEvaluations)
                {
                    _last.ExhaustedBudget = true;
                    break;
                }
                auto next = transition(root, proposal);
                if (next.Boundary != SearchBoundary::Invalid && !placement.empty())
                {
                    placements.insert(std::move(placement));
                }
                if (next.Boundary != SearchBoundary::Open)
                {
                    continue;
                }
                _last.ReachedDepth = 1;
                int const score = _evaluator.Evaluate(next.View).Total() - base;
                Json trace;
                if (explain)
                {
                    trace = Json::array({TraceStep(proposal, score, next)});
                }
                frontier.push_back({std::move(next), index, score, std::move(trace)});
            }
            KeepBest(frontier, _settings.Width);
            for (std::size_t depth = 2; depth <= _settings.Depth && !frontier.empty(); ++depth)
            {
                std::vector<SearchNode> children;
                for (auto const& node : frontier)
                {
                    if (_last.Expanded == _settings.MaxExpanded || _last.Evaluated == _settings.MaxEvaluations)
                    {
                        _last.ExhaustedBudget = true;
                        break;
                    }
                    ++_last.Expanded;
                    auto const remaining = _settings.MaxEvaluations - _last.Evaluated;
                    auto const candidates = _model.Candidates(node.Position, remaining + 1);
                    if (candidates.size() > remaining)
                    {
                        _last.ExhaustedBudget = true;
                    }
                    for (std::size_t i = 0; i < std::min(candidates.size(), remaining); ++i)
                    {
                        auto next = transition(node.Position, candidates[i]);
                        if (next.Boundary != SearchBoundary::Open)
                        {
                            continue;
                        }
                        _last.ReachedDepth = depth;
                        int const score = _evaluator.Evaluate(next.View).Total() - base;
                        Json trace;
                        if (explain)
                        {
                            trace = node.Trace;
                            trace.push_back(TraceStep(candidates[i], score, next));
                            if (bestTrace.empty() || score > bestTraceScore)
                            {
                                bestTrace = trace;
                                bestTraceScore = score;
                            }
                        }
                        if (score > scores[node.First])
                        {
                            scores[node.First] = score;
                            _last.GreedyFallback = false;
                            if (explain)
                            {
                                promoted[node.First] = trace;
                            }
                        }
                        children.push_back({std::move(next), node.First, score, std::move(trace)});
                    }
                }
                KeepBest(children, _settings.Width);
                frontier = std::move(children);
            }
        }
    }

    std::iota(order.begin(), order.end(), std::size_t{0});
    sortOrder();
    _last.ChangedFirst = order.front() != greedyFirst;
    ++_decisions;
    _evaluated += _last.Evaluated;
    _expanded += _last.Expanded;
    _budget += _last.ExhaustedBudget;
    _fallback += _last.GreedyFallback;
    _changed += _last.ChangedFirst;
    ++_depths[_last.ReachedDepth];
    if (explain)
    {
        auto const time = [](Clock::duration duration) { return std::chrono::duration<double, std::micro>(duration).count(); };
        _diagnostics.push_back({{"turn", view.State.at("TurnNumber")}, {"phase", view.State.at("Phase")},
            {"pairedGreedyUs", time(rankedGreedy - began)}, {"totalRankUs", time(Clock::now() - began)},
            {"greedyFirst", proposals[greedyFirst]}, {"greedyValue", estimates[greedyFirst].Total()},
            {"rankedFirst", proposals[order.front()]}, {"rankedValue", scores[order.front()]},
            {"expanded", _last.Expanded}, {"evaluated", _last.Evaluated}, {"depth", _last.ReachedDepth},
            {"budget", _last.ExhaustedBudget}, {"fallback", _last.GreedyFallback}, {"rootBoundary", BoundaryName(stop)},
            {"selectedModeledPath", std::move(promoted[order.front()])}, {"bestModeledPath", std::move(bestTrace)}});
    }
    return order;
}

Json BeamSearchAgent::Statistics() const
{
    Json boundaries = Json::object();
    for (std::size_t i = 0; i < _boundaries.size(); ++i)
    {
        boundaries[BoundaryName(static_cast<SearchBoundary>(i))] = _boundaries[i];
    }
    return {{"decisions", _decisions}, {"evaluated", _evaluated}, {"expanded", _expanded},
            {"budget", _budget}, {"fallback", _fallback}, {"changedFirst", _changed},
            {"depths", _depths}, {"boundaries", std::move(boundaries)}};
}
}
