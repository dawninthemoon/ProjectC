using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Game.Utils;
using Newtonsoft.Json.Linq;
using UnityEngine;
using MotionPose = ProjectC.Client.BattleEffectsView.MotionPose;

namespace ProjectC.Client
{
    public sealed partial class YakouBattlePresenter
    {
        private readonly Dictionary<(int Player, int Card, string Stat), int> _pendingFieldChanges =
            new Dictionary<(int, int, string), int>();

        private static (int Player, int Card, string Stat) FieldChangeKey(JToken entry) =>
            ((int)entry["Player"], (int)entry["CardId"], (string)entry["Type"] == "Health" ? "Health" : (string)entry["Stat"]);

        private void QueueFieldChanges(JArray events)
        {
            foreach (var entry in events.Where(item => (string)item["Type"] is "Health" or "Stat"))
            {
                var key = FieldChangeKey(entry);
                _pendingFieldChanges.TryGetValue(key, out int amount);
                _pendingFieldChanges[key] = amount + (int)entry["Delta"];
            }
        }

        private void CommitFieldChange(JToken entry)
        {
            var key = FieldChangeKey(entry);
            _pendingFieldChanges.TryGetValue(key, out int pending);
            int remaining = pending - (int)entry["Delta"];
            if (remaining == 0)
            {
                _pendingFieldChanges.Remove(key);
            }
            else
            {
                _pendingFieldChanges[key] = remaining;
            }
            RenderFieldChanges();
        }

        private void RenderFieldChanges()
        {
            if (_state?["Players"] is not JArray players)
            {
                return;
            }
            foreach (var player in players)
            {
                int id = (int)player["PlayerId"];
                bool own = id == _session.Seat;
                int Pending(int instance, string name)
                {
                    _pendingFieldChanges.TryGetValue((id, instance, name), out int count);
                    return count;
                }
                MotionPlayer(own).Life.text = ((int)player["Life"] - Pending(0, "Health")).ToString();
                foreach (var widget in (own ? _ownField : _enemyField).Widgets)
                {
                    var card = widget.Card;
                    if (card != null)
                    {
                        widget.SetDisplayedStats(card.Attack - Pending(card.Id, "Attack"),
                            card.Hp - Pending(card.Id, "Health"),
                            card.YakouCountdown - Pending(card.Id, "AttackCounter"));
                    }
                }
            }
        }

        private Dictionary<int, MotionPose> CaptureMotionOrigins()
        {
            var result = new Dictionary<int, MotionPose>();
            foreach (var zone in new[] { _hand, _ownField, _enemyField })
            {
                foreach (var widget in zone.Widgets)
                {
                    if (widget.Card != null)
                    {
                        result[widget.Card.Id] = _screen.Effects.Pose(widget);
                    }
                }
            }
            return result;
        }

        private void StopBattleMotion()
        {
            _screen.Effects.StopMotion();
            _pendingFieldChanges.Clear();
            RenderFieldChanges();
            RenderZoneCounts(_state);
            _chainResolution.Stop();
            ClientAudio.StopBattleIfRunning();
        }

        private CardWidget FindMotionCard(int id)
        {
            return id == 0 ? null : _hand.Widgets.Concat(_ownField.Widgets).Concat(_enemyField.Widgets)
                .FirstOrDefault(widget => widget.Card?.Id == id);
        }

        private RectTransform ZoneRect(bool own, string zone)
        {
            string name = (own ? "Own" : "Enemy") + zone + "TagImage";
            if (!this.Bind(name, out RectTransform tag))
            {
                throw new InvalidOperationException("Battle motion requires " + name);
            }
            return tag;
        }

        private Vector3 ZoneAnchor(bool own, string zone) => BattleEffectsView.Center(ZoneRect(own, zone));

        private IEnumerator Formula(CardView card, JArray targets, MotionPose? source)
        {
            _chainResolution.ShowFieldEffect(card);
            ClientAudio.PlaySynchronized(SoundCue.Effect);
            var clip = YakouMotionProfile.Get("effect");
            var targetPoses = ChainTargetPoses(targets, card.Id);
            if (targetPoses.Length > 0 || source.HasValue)
            {
                yield return _screen.Effects.FieldEffect(source, targetPoses, clip.Duration);
            }
            else
            {
                yield return _screen.Effects.MotionWait(clip.Duration);
            }
        }

        private IEnumerator CloseFormula(bool hold)
        {
            if (hold)
            {
                yield return _screen.Effects.MotionWait(.42f);
            }
            _chainResolution.Stop();
        }

        private PlayerPanelView MotionPlayer(bool own) => own ? _ownPlayer : _enemyPlayer;

        private Vector3 LeaderAnchor(bool own) => BattleEffectsView.Center(
            MotionPlayer(own).Life.rectTransform);

        private Vector3 HealthAnchor(JToken entry)
        {
            bool own = (int)entry["Player"] == _session.Seat;
            int slot = (int)entry["Slot"];
            return slot < 0 ? LeaderAnchor(own) : FieldPose(own, slot).Position;
        }

        private MotionPose FieldPose(bool own, int slot)
        {
            return _screen.Effects.SlotPose(own ? _ownField : _enemyField, slot, YakouFieldSlotCount);
        }

        private IEnumerator BeginChain(JArray resolution, int alreadyPresented)
        {
            _chainResolution.BeginSteps(resolution, alreadyPresented, _session.Seat);
            yield break;
        }

        private IEnumerator EndChain(int current, string result, bool close)
        {
            _screen.Effects.CloseChainCard();
            _chainResolution.SetStepResult(current, result, false);
            if (close)
            {
                yield return _screen.Effects.MotionWait(.24f);
                _chainResolution.Stop();
            }
        }

        private IEnumerator PresentChainStep(int index, CardView source, string result,
            CardView negated, int targetIndex, (MotionPose Pose, bool Self)[] fieldTargets,
            MotionPose? sourcePose, MotionPose? targetPose)
        {
            _chainResolution.ShowStep(index, source, result != "Negated");
            var effects = _screen.Effects;
            if (negated != null && result == "Resolved")
            {
                yield return effects.FieldNegation(source, sourcePose, negated, targetPose, index + 1, targetIndex + 1);
                _chainResolution.SetStepResult(targetIndex, "Negated", false);
                yield break;
            }
            yield return effects.OpenChainCard(source, sourcePose, index + 1);
            if (result == "Resolved" && fieldTargets.Length > 0)
            {
                yield return effects.FieldEffect(sourcePose, fieldTargets, YakouMotionProfile.Get("chainLink").Commit);
            }
        }

        private IEnumerator PresentMill(bool own, IReadOnlyList<JToken> steps)
        {
            var deck = own ? _ownDeckCount : _enemyDeckCount;
            var grave = own ? _ownGraveCount : _enemyGraveCount;
            for (int index = 0; index < steps.Count; ++index)
            {
                // Older servers still provide one event per actual moved card.
                deck.text = ((int?)steps[index]["DeckCount"] ?? Math.Max(0, int.Parse(deck.text) - 1)).ToString();
                grave.text = ((int?)steps[index]["GraveCount"] ?? int.Parse(grave.text) + 1).ToString();
                yield return _screen.Effects.MillTick(grave, last: index == steps.Count - 1);
            }
        }

        private IEnumerator CommitZoneCounts(JObject snapshot)
        {
            RenderZoneCounts(snapshot);
            yield break;
        }

        private (MotionPose Pose, bool Self)[] ChainTargetPoses(JArray targets, int source)
        {
            return targets.Select(target => (
                FieldPose((int)target["Player"] == _session.Seat, (int)target["Slot"]),
                (int)target["Card"]["Id"] == source)).ToArray();
        }

        private MotionPose? PublicFieldOrigin(CardView card)
        {
            var widget = _ownField.Widgets.Concat(_enemyField.Widgets).FirstOrDefault(
                candidate => candidate.Card?.Id == card.Id);
            return widget != null ? _screen.Effects.Pose(widget) : null;
        }

        private void PresentBattleMotion(JArray events, Dictionary<int, MotionPose> origins, JObject before = null)
        {
            var effects = _screen.Effects;
            var clips = new List<IEnumerator>();
            var oldStack = before?["ResponseStack"] as JArray;
            var stack = _state["ResponseStack"] as JArray;
            var freshLinks = stack?.Skip(oldStack?.Count ?? 0).Select(link => (int)link["Card"]["Id"]).ToHashSet();
            int? oldPriority = (int?)before?["PriorityPlayerId"];
            int? priority = (int?)_state["PriorityPlayerId"];
            string phase = (string)_state["Phase"];
            string oldPhase = (string)before?["Phase"];
            if (before != null && (int)before["TurnNumber"] != (int)_state["TurnNumber"])
            {
                bool ourTurn = (int)_state["ActivePlayerId"] == _session.Seat;
                clips.Add(effects.CutIn(ourTurn ? "your_turn" : "enemy_turn", ourTurn, "turn"));
            }
            if (before != null && phase == "AssignBlockers" && oldPhase != phase)
            {
                clips.Add(effects.CutIn("raid", (int)_state["ActivePlayerId"] == _session.Seat, "raidIntro"));
            }
            if (oldPhase == "AssignBlockers" && phase == "RaidResponse")
            {
                clips.Add(effects.CutIn("defense", (int)_state["ActivePlayerId"] != _session.Seat, "defense"));
            }
            bool chainPresented = false;
            var resolution = _state["ChainResolution"] as JArray;
            int currentLink = -1;
            string currentResult = null;
            int currentSource = 0;
            bool chainOpen = false;
            bool formulaOpen = false;
            bool formulaHadResult = false;
            int HandArrivalCount(bool own) => events.Count(entry =>
                ((string)entry["Type"] == "Draw" || (string)entry["Type"] == "Salvage") &&
                ((int?)entry["Player"] == _session.Seat) == own);
            int ownHandArrival = Math.Max(0, _hand.Widgets.Count - HandArrivalCount(true));
            int enemyHandArrival = Math.Max(0, _enemyHand.Widgets.Count - HandArrivalCount(false));
            for (int index = 0; index < events.Count; ++index)
            {
                var entry = events[index];
                string type = (string)entry["Type"];
                bool effectResult = type is "Health" or "Stat" or "Resource" or "Protect" or "Mill" or "Salvage" or "Destroy" or "SpecialSummon";
                if (formulaOpen && !effectResult)
                {
                    clips.Add(CloseFormula(!formulaHadResult));
                    formulaOpen = false;
                }
                formulaHadResult |= formulaOpen && effectResult;
                if (type == "Chain")
                {
                    if (!chainPresented)
                    {
                        chainPresented = true;
                        var previous = before?["ChainResolution"] as JArray;
                        bool continuation = previous?.Last is JToken pending &&
                            (string)pending["Result"] == "PendingSelection" && resolution != null &&
                            previous.Select(link => (int)link["Card"]["Id"])
                                .SequenceEqual(resolution.Select(link => (int)link["Card"]["Id"]));
                        if (!continuation)
                        {
                            clips.Add(effects.CutIn("chain_resolution", (int?)resolution?.First?["Controller"] == _session.Seat, "chainIntro"));
                        }
                        if (resolution?.Count > 0)
                        {
                            chainOpen = true;
                            int alreadyPresented = continuation ? previous.Count - 1 : 0;
                            clips.Add(BeginChain(resolution, alreadyPresented));
                            if (!events.Any(item => (string)item["Type"] == "ChainStep"))
                            {
                                for (int order = alreadyPresented; order < resolution.Count; ++order)
                                {
                                    var link = resolution[order];
                                    int row = resolution.Count - order - 1;
                                    string result = (string)link["Result"];
                                    clips.Add(PresentChainStep(row, Card(link["Card"]),
                                        result, null, -1, Array.Empty<(MotionPose, bool)>(), null, null));
                                    clips.Add(EndChain(row, result, close: order == resolution.Count - 1));
                                }
                                chainOpen = false;
                            }
                        }
                    }
                    continue;
                }
                if (type == "ChainEnd")
                {
                    if (chainOpen)
                    {
                        clips.Add(EndChain(currentLink, currentResult, close: true));
                        chainOpen = false;
                        currentSource = 0;
                    }
                    continue;
                }
                if (type == "ChainStep")
                {
                    if (!chainOpen)
                    {
                        continue;
                    }
                    currentSource = (int)entry["SourceInstance"];
                    var link = resolution.FirstOrDefault(candidate => (int)candidate["Card"]["Id"] == currentSource);
                    if (link == null)
                    {
                        continue;
                    }
                    if (currentLink >= 0)
                    {
                        clips.Add(EndChain(currentLink, currentResult, close: false));
                    }
                    currentLink = resolution.Count - resolution.IndexOf(link) - 1;
                    currentResult = (string)link["Result"];
                    var source = Card(link["Card"]);
                    int negatedId = (int?)entry["NegatedTarget"] ?? 0;
                    var targetLink = resolution.FirstOrDefault(candidate => (int)candidate["Card"]["Id"] == negatedId);
                    var negated = targetLink != null ? Card(targetLink["Card"]) : null;
                    int targetIndex = targetLink != null ? resolution.Count - resolution.IndexOf(targetLink) - 1 : -1;
                    var targets = (JArray)entry["Targets"];
                    MotionPose? fieldOrigin = entry["SourceSlot"] != null
                        ? FieldPose((int)entry["Player"] == _session.Seat, (int)entry["SourceSlot"]) : null;
                    clips.Add(PresentChainStep(currentLink, source, currentResult, negated, targetIndex,
                        ChainTargetPoses(targets, source.Id), fieldOrigin,
                        negated != null ? PublicFieldOrigin(negated) : null));
                    continue;
                }
                bool own = (int)entry["Player"] == _session.Seat;
                var field = own ? _ownField : _enemyField;
                var hand = own ? _hand : _enemyHand;
                var card = Card(entry["Card"]);
                var live = FindMotionCard(card?.Id ?? 0);
                int slot = (int?)entry["Slot"] ?? -1;
                var fieldPose = slot >= 0 ? FieldPose(own, slot) : default;
                var handPose = effects.SlotPose(hand, Math.Max(0, hand.Widgets.Count - 1), Math.Max(1, hand.Widgets.Count));
                var origin = card != null && origins.TryGetValue(card.Id, out var old) ? old : handPose;
                switch (type)
                {
                    case "Draw":
                    case "Salvage":
                    {
                        bool draw = type == "Draw";
                        int arrivalIndex = own ? ownHandArrival++ : enemyHandArrival++;
                        if (card == null && arrivalIndex < hand.Widgets.Count)
                        {
                            live = hand.Widgets[arrivalIndex];
                        }
                        int indexInHand = live != null ? hand.Widgets.IndexOf(live) : -1;
                        var destination = indexInHand >= 0
                            ? effects.SlotPose(hand, indexInHand, hand.Widgets.Count) : handPose;
                        string cue = draw ? "draw" : "salvage";
                        var clip = YakouMotionProfile.Get(cue);
                        var source = new MotionPose(ZoneAnchor(own, draw ? "Deck" : "Grave"),
                            Quaternion.identity, destination.Scale * (draw ? .45f : .57f), destination.Size);
                        clips.Add(effects.MoveCard(hand.CardPrefab, card, true, source, destination,
                            clip.Duration, clip.Arc, false, live, draw: draw, cue: cue));
                        break;
                    }
                    case "Mill":
                    {
                        var steps = new List<JToken> { entry };
                        while (index + 1 < events.Count && (string)events[index + 1]["Type"] == "Mill" &&
                            (int)events[index + 1]["Player"] == (int)entry["Player"])
                        {
                            steps.Add(events[++index]);
                        }
                        clips.Add(PresentMill(own, steps));
                        break;
                    }
                    case "Summon":
                    case "SpecialSummon":
                    {
                        bool special = type == "SpecialSummon";
                        if (special)
                        {
                            origin = handPose.Inset(.45f).At(ZoneAnchor(own, "Grave"));
                        }
                        string cue = special ? "special" : "summon";
                        var clip = YakouMotionProfile.Get(cue);
                        clips.Add(effects.MoveCard(_hand.CardPrefab, card, true, origin, fieldPose,
                            clip.Duration, clip.Arc, false, live, summon: true, arrivalPrefab: field.CardPrefab, cue: cue));
                        break;
                    }
                    case "Discard":
                    {
                        var clip = YakouMotionProfile.Get("discard");
                        clips.Add(effects.MoveCard(_hand.CardPrefab, card, true, origin,
                            origin.Inset(clip.Scale).At(ZoneAnchor(own, "Grave")), clip.Duration, clip.Arc, true, null, cue: "discard"));
                        break;
                    }
                    case "Necromancy":
                    {
                        var clip = YakouMotionProfile.Get("necromancy");
                        var grave = handPose.Inset(.58f).At(ZoneAnchor(own, "Grave"));
                        clips.Add(effects.MoveCard(_hand.CardPrefab, card, true, grave,
                            grave.Inset(clip.Scale).At(ZoneAnchor(own, "Exile")), clip.Duration, clip.Arc, true, null, cue: "necromancy"));
                        break;
                    }
                    case "Devour":
                    {
                        var clip = YakouMotionProfile.Get("devour");
                        clips.Add(effects.MoveCard(field.CardPrefab, card, false, fieldPose,
                            FieldPose(own, (int)entry["DestinationSlot"]).Inset(clip.Scale),
                            clip.Duration, clip.Arc, true, null, cue: "devour"));
                        break;
                    }
                    case "Manifest":
                        clips.Add(effects.PrepareManifest(field.CardPrefab, Card(entry["PreviousCard"]), card, fieldPose, own));
                        break;
                    case "Destroy":
                    {
                        clips.Add(effects.FieldDestruction(field.CardPrefab, card, fieldPose, ZoneAnchor(own, "Grave")));
                        break;
                    }
                    case "Raid":
                    {
                        var blocker = Card(entry["Defender"]);
                        var blockerPose = blocker != null ? FieldPose(!own, (int)entry["DefenderSlot"]) : default;
                        var target = blocker != null ? blockerPose.Position : (bool)entry["Direct"]
                            ? LeaderAnchor(!own) : fieldPose.Position;
                        var impact = new List<(Vector3 Position, JToken Event)>();
                        while (index + 1 < events.Count && (string)events[index + 1]["Type"] == "Health")
                        {
                            var health = events[++index];
                            impact.Add((HealthAnchor(health), health));
                        }
                        clips.Add(effects.Raid(field.CardPrefab, card, fieldPose, target,
                            (own ? _enemyField : _ownField).CardPrefab, blocker, blockerPose, (attackerPoint, defenderPoint) =>
                            {
                                foreach (var number in impact)
                                {
                                    CommitFieldChange(number.Event);
                                    int instance = (int)number.Event["CardId"];
                                    Vector3 point = instance == card.Id ? attackerPoint
                                        : instance == blocker?.Id ? defenderPoint : number.Position;
                                    if (instance == 0)
                                    {
                                        effects.ShowArenaCue(point, .24f, BattleVfxCue.Arena.LifeLoss);
                                    }
                                    effects.ImpactNumber(point, (int)number.Event["Delta"]);
                                }
                            }));
                        break;
                    }
                    case "Spell":
                    case "Effect":
                    case "EffectTarget":
                    {
                        bool targetOnly = type == "EffectTarget";
                        if (chainOpen && targetOnly && card?.Id == currentSource)
                        {
                            break;
                        }
                        bool activated = !targetOnly && card != null && freshLinks != null && freshLinks.Remove(card.Id);
                        bool response = activated && (phase == "RaidResponse" || (stack?.Count ?? 0) > 1);
                        string cue = response ? "response" : type == "Spell" && (activated || stack == null) && !chainPresented
                            ? "spell" : "effect";
                        var targetEntries = (JArray)entry["Targets"];
                        if (cue == "effect")
                        {
                            var targetsOnField = ChainTargetPoses(targetEntries, card?.Id ?? 0);
                            MotionPose? fieldSource = entry["SourceSlot"] != null
                                ? FieldPose(own, (int)entry["SourceSlot"]) : null;
                            if (!chainOpen && card != null && type == "Effect")
                            {
                                clips.Add(Formula(card, targetEntries, fieldSource));
                                formulaOpen = true;
                                formulaHadResult = false;
                            }
                            else if (targetsOnField.Length > 0 || fieldSource.HasValue)
                            {
                                clips.Add(effects.FieldEffect(fieldSource, targetsOnField, YakouMotionProfile.Get("effect").Duration));
                            }
                            break;
                        }
                        var targets = targetEntries.Select(target =>
                        {
                            bool friendly = (int)target["Player"] == _session.Seat;
                            var view = Card(target["Card"]);
                            return (FindMotionCard(view.Id), (friendly ? _ownField : _enemyField).CardPrefab,
                                view, FieldPose(friendly, (int)target["Slot"]));
                        }).ToArray();
                        if (!targetOnly || targets.Length > 0)
                        {
                            var focus = handPose.Inset(.72f).At(Vector3.Lerp(LeaderAnchor(true), LeaderAnchor(false), .5f));
                            clips.Add(effects.Highlight(_hand.CardPrefab, targetOnly ? null : card, focus,
                                targetOnly ? null : live, targets, cue, own));
                        }
                        break;
                    }
                    case "Health":
                        clips.Add(effects.FieldHealth(HealthAnchor(entry), (int)entry["Delta"], () => CommitFieldChange(entry)));
                        break;
                    case "Protect":
                        clips.Add(effects.Ward(fieldPose.Position, (bool?)entry["Contact"] == true));
                        break;
                    case "Stat":
                        clips.Add(effects.FieldStat(fieldPose.Position, (int)entry["Delta"], () => CommitFieldChange(entry)));
                        break;
                    case "Resource":
                    {
                        var label = MotionPlayer(own).ResourceAmount((string)entry["Resource"]);
                        if (label != null)
                        {
                            clips.Add(effects.FieldResource(label, (int)entry["Value"] - (int)entry["Previous"]));
                        }
                        break;
                    }
                }
            }
            if (chainOpen)
            {
                clips.Add(EndChain(currentLink, currentResult, close: true));
            }
            if (formulaOpen)
            {
                clips.Add(CloseFormula(!formulaHadResult));
            }
            bool responseWindow = phase == "RaidResponse" || phase == "SpellResponse";
            bool priorityChanged = before != null && (oldPriority != priority || oldPhase != phase);
            if (responseWindow && priorityChanged && oldPhase == phase &&
                events.Count == 0 && JToken.DeepEquals(oldStack, stack))
            {
                clips.Add(effects.PulseLabel(_screen.PhaseLabel, "pass"));
            }
            if (responseWindow && priorityChanged && priority == _session.Seat &&
                _state["ResponseOptions"] is JArray options && options.Count > 0)
            {
                clips.Add(effects.CutIn("response", true, "priority"));
            }
            clips.Add(CommitZoneCounts(_state));
            effects.PlayMotion(clips);
        }
    }
}
