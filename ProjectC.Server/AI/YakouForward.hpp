#pragma once

#include "YakouAi.hpp"

#include <map>

namespace ProjectC::AI
{
enum class SearchBoundary
{
    Open,
    OtherDecision,
    HiddenInformation,
    Unsupported,
    Invalid,
    Finished
};

[[nodiscard]] char const* BoundaryName(SearchBoundary boundary);

struct ProjectedTrigger
{
    int Source = 0;
    Json const* Card = nullptr;
    Json const* Effect = nullptr;
    std::vector<int> Paid;
    int Related = 0;
};

struct ForwardPosition
{
    PlayerObservation View;
    std::vector<ProjectedTrigger> Triggers;
    SearchBoundary Boundary = SearchBoundary::Open;
    bool RootSelection = false;
};

// Copies only a seat-authorized view. Catalog references contain authored
// definitions. The position has no authority or source of randomness.
class ForwardModel
{
public:
    explicit ForwardModel(Json const& publicCards);
    [[nodiscard]] ForwardPosition Root(PlayerObservation const& view) const;
    [[nodiscard]] ForwardPosition Apply(ForwardPosition const& parent, Json const& action) const;
    [[nodiscard]] std::vector<Json> Candidates(ForwardPosition const& node, std::size_t limit) const;

private:
    [[nodiscard]] Json const* Definition(int id) const;
    void Enqueue(ForwardPosition& node, Json const& card, int instance, char const* event,
                 std::vector<int> const& paid = {}, int related = 0) const;
    void AdvanceEffects(ForwardPosition& node) const;
    bool Summon(ForwardPosition& node, Json const& action) const;
    bool Manifest(ForwardPosition& node, Json const& action) const;
    [[nodiscard]] std::vector<Json> Summons(ForwardPosition const& node, std::size_t limit) const;
    [[nodiscard]] std::vector<Json> Manifestations(ForwardPosition const& node) const;
    [[nodiscard]] bool ManifestAllowed(Json const& owner, Json const& unit, Json const& form,
                                       bool& waiver) const;
    [[nodiscard]] std::vector<int> Targets(ForwardPosition const& node, ProjectedTrigger const& trigger,
                                           Json const& action) const;
    bool Resolve(ForwardPosition& node, ProjectedTrigger const& trigger,
                 Json const& action, int target) const;

    std::map<int, Json> _definitions;
};
}
