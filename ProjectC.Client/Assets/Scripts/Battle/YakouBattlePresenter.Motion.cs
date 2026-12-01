using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Game.Utils;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using MotionPose = ProjectC.Client.BattleEffectsView.MotionPose;

namespace ProjectC.Client
{
    public sealed partial class YakouBattlePresenter
    {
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
            _chainResolution.Stop();
        }

        private CardWidget FindMotionCard(int id)
        {
            return id == 0 ? null : _hand.Widgets.Concat(_ownField.Widgets).Concat(_enemyField.Widgets)
                .FirstOrDefault(widget => widget.Card?.Id == id);
        }

        private Vector3 ZoneAnchor(bool own, string zone)
        {
            string name = (own ? "Own" : "Enemy") + zone + "TagImage";
            if (!this.Bind(name, out RectTransform tag))
            {
                throw new InvalidOperationException("Battle motion requires " + name);
            }
            return BattleEffectsView.Center(tag);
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

        private IEnumerator PlayChain(JArray resolution)
        {
            if (resolution == null || resolution.Any(link => (string)link["Result"] == "PendingSelection"))
            {
                yield break;
            }
            _chainResolution.Play(resolution);
            while (_chainResolution.gameObject.activeSelf)
            {
                yield return null;
            }
        }

        private IEnumerator HealthMotion(Vector3 position, int delta)
        {
            _screen.Effects.ImpactNumber(position, delta);
            yield return new WaitForSecondsRealtime(_screen.Effects.Settings.HealthNumberDuration);
        }

        private void PresentBattleMotion(JArray events, Dictionary<int, MotionPose> origins, Action completed = null)
        {
            var effects = _screen.Effects;
            var settings = effects.Settings;
            var clips = new List<IEnumerator>();
            var arrivals = new List<CardWidget>();
            var initialAmounts = new Dictionary<TMP_Text, int>();
            int ownDrawIndex = Math.Max(0, _hand.Widgets.Count -
                events.Count(entry => (string)entry["Type"] == "Draw" && (int)entry["Player"] == _session.Seat));
            int enemyDrawIndex = Math.Max(0, _enemyHand.Widgets.Count -
                events.Count(entry => (string)entry["Type"] == "Draw" && (int)entry["Player"] != _session.Seat));
            for (int index = 0; index < events.Count; ++index)
            {
                var entry = events[index];
                string type = (string)entry["Type"];
                if (type == "Chain")
                {
                    clips.Add(PlayChain(_state["ChainResolution"] as JArray));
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
                    {
                        int drawnSlot = own ? ownDrawIndex++ : enemyDrawIndex++;
                        if (card == null && drawnSlot < hand.Widgets.Count)
                        {
                            live = hand.Widgets[drawnSlot];
                        }
                        var destination = live != null ? effects.Pose(live) : handPose;
                        var source = new MotionPose(ZoneAnchor(own, "Deck"),
                            Quaternion.Euler(0, 0, settings.DrawRotation), destination.Scale * .48f, destination.Size);
                        clips.Add(effects.MoveCard(hand.CardPrefab, card, true, source, destination,
                            settings.DrawDuration, settings.DrawArcHeight * (own ? 1 : -1), false, live, draw: true));
                        arrivals.Add(live);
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
                        clips.Add(effects.MoveCard(_hand.CardPrefab, card, true, origin, fieldPose,
                            settings.SummonDuration, 42, false, live, summon: true, arrivalPrefab: field.CardPrefab));
                        arrivals.Add(live);
                        break;
                    }
                    case "Discard":
                        clips.Add(effects.MoveCard(_hand.CardPrefab, card, true, origin,
                            origin.Inset(.2f).At(ZoneAnchor(own, "Grave")), settings.DiscardDuration, 82, true, null));
                        break;
                    case "Necromancy":
                    {
                        var grave = handPose.Inset(.58f).At(ZoneAnchor(own, "Grave"));
                        clips.Add(effects.MoveCard(_hand.CardPrefab, card, true, grave,
                            grave.Inset(.30f).At(ZoneAnchor(own, "Exile")), settings.NecromancyDuration, 66, true, null));
                        break;
                    }
                    case "Devour":
                        clips.Add(effects.MoveCard(field.CardPrefab, card, false, fieldPose,
                            FieldPose(own, (int)entry["DestinationSlot"]).Inset(.13f),
                            settings.DevourDuration, 26, true, null));
                        break;
                    case "Manifest":
                        clips.Add(effects.Manifest(field.CardPrefab, Card(entry["PreviousCard"]), card,
                            fieldPose, live, settings.ManifestDuration));
                        arrivals.Add(live);
                        break;
                    case "Destroy":
                        clips.Add(effects.MoveCard(field.CardPrefab, card, false, fieldPose,
                            fieldPose.Inset(.18f).At(ZoneAnchor(own, "Grave")), settings.DestroyDuration, 55, true, null));
                        break;
                    case "Raid":
                    {
                        var blocker = Card(entry["Defender"]);
                        var blockerPose = blocker != null ? FieldPose(!own, (int)entry["DefenderSlot"]) : default;
                        var target = blocker != null ? blockerPose.Position : (bool)entry["Direct"]
                            ? LeaderAnchor(!own) : fieldPose.Position;
                        var impact = new List<(Vector3 Position, int Delta, int CardId)>();
                        while (index + 1 < events.Count && (string)events[index + 1]["Type"] == "Health")
                        {
                            var health = events[++index];
                            impact.Add((HealthAnchor(health), (int)health["Delta"], (int?)health["CardId"] ?? 0));
                        }
                        clips.Add(effects.Raid(field.CardPrefab, card, fieldPose, target, live,
                            (own ? _enemyField : _ownField).CardPrefab, blocker, blockerPose,
                            FindMotionCard(blocker?.Id ?? 0), (attackerPoint, defenderPoint) =>
                            {
                                foreach (var number in impact)
                                {
                                    Vector3 point = number.CardId == card.Id ? attackerPoint
                                        : number.CardId == blocker?.Id ? defenderPoint : number.Position;
                                    effects.ImpactNumber(point, number.Delta);
                                }
                            }));
                        break;
                    }
                    case "Spell":
                    case "Effect":
                    case "EffectTarget":
                    {
                        bool targetOnly = type == "EffectTarget";
                        var targets = ((JArray)entry["Targets"]).Select(target =>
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
                                targetOnly ? null : live, targets, settings.EffectHighlightDuration));
                        }
                        break;
                    }
                    case "Health":
                        clips.Add(HealthMotion(HealthAnchor(entry), (int)entry["Delta"]));
                        break;
                    case "Resource":
                    {
                        var label = MotionPlayer(own).ResourceAmount((string)entry["Resource"]);
                        if (label != null)
                        {
                            initialAmounts.TryAdd(label, (int)entry["Previous"]);
                            clips.Add(effects.HighlightResource(label, (int)entry["Value"]));
                        }
                        break;
                    }
                }
            }
            effects.PlayMotion(clips, arrivals, initialAmounts, completed);
        }
    }
}
