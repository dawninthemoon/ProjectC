using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace ProjectC.Client
{
    public sealed partial class BattleEffectsView
    {
        private readonly List<GameObject> _motionVisuals = new List<GameObject>();
        private readonly Dictionary<CanvasGroup, (float Alpha, bool Raycasts)> _coveredCards = new Dictionary<CanvasGroup, (float, bool)>();
        private readonly Dictionary<Transform, Vector3> _scaledLabels = new Dictionary<Transform, Vector3>();
        private readonly Dictionary<TMP_Text, string> _authoritativeAmounts = new Dictionary<TMP_Text, string>();
        private Coroutine _motion;
        internal bool MotionPlaying { get; private set; }

        internal readonly struct MotionPose
        {
            public readonly Vector3 Position;
            public readonly Quaternion Rotation;
            public readonly Vector3 Scale;
            public readonly Vector2 Size;

            public MotionPose(Vector3 position, Quaternion rotation, Vector3 scale, Vector2 size)
            {
                Position = position;
                Rotation = rotation;
                Scale = scale;
                Size = size;
            }

            public MotionPose Inset(float scale)
            {
                return new MotionPose(Position, Rotation, Scale * scale, Size);
            }

            public MotionPose At(Vector3 position)
            {
                return new MotionPose(position, Rotation, Scale, Size);
            }
        }

        internal MotionPose Pose(CardWidget widget)
        {
            BindReferences();
            return new MotionPose(widget.WorldCenter, widget.transform.rotation,
                OverlayScale(widget.transform), ((RectTransform)widget.transform).rect.size);
        }

        internal MotionPose SlotPose(CardZoneView zone, int slot, int count)
        {
            BindReferences();
            zone.Layout.GetSlot(slot, count, out var point, out var rotation);
            return new MotionPose(zone.Content.TransformPoint(zone.Content.rect.center + point),
                zone.Content.rotation * rotation, OverlayScale(zone.Content) * zone.Layout.CardScale,
                zone.Layout.CardSize);
        }

        internal static Vector3 Center(RectTransform rect) => rect.TransformPoint(rect.rect.center);

        private Vector3 OverlayScale(Transform target)
        {
            return new Vector3(target.lossyScale.x / _flightRoot.lossyScale.x,
                target.lossyScale.y / _flightRoot.lossyScale.y, 1);
        }

        internal void PlayMotion(IEnumerable<IEnumerator> clips, IEnumerable<CardWidget> arrivals,
            Dictionary<TMP_Text, int> initialAmounts, Action completed)
        {
            StopMotion();
            if (isActiveAndEnabled)
            {
                foreach (var arrival in arrivals)
                {
                    Cover(arrival);
                }
                foreach (var entry in initialAmounts)
                {
                    _authoritativeAmounts.Add(entry.Key, entry.Key.text);
                    entry.Key.text = entry.Value.ToString();
                }
                MotionPlaying = true;
                var play = StartCoroutine(PlayClips(clips, completed));
                _motion = MotionPlaying ? play : null;
            }
        }

        private IEnumerator PlayClips(IEnumerable<IEnumerator> clips, Action completed)
        {
            foreach (var clip in clips)
            {
                yield return clip;
            }
            RestoreResourceAmounts();
            MotionPlaying = false;
            _motion = null;
            completed?.Invoke();
        }

        internal void StopMotion()
        {
            if (_motion != null)
            {
                StopCoroutine(_motion);
                _motion = null;
            }
            foreach (var visual in _motionVisuals)
            {
                if (visual != null)
                {
                    visual.SetActive(false);
                    Destroy(visual);
                }
            }
            _motionVisuals.Clear();
            foreach (var cover in _coveredCards)
            {
                if (cover.Key != null)
                {
                    cover.Key.alpha = cover.Value.Alpha;
                    cover.Key.blocksRaycasts = cover.Value.Raycasts;
                }
            }
            _coveredCards.Clear();
            foreach (var label in _scaledLabels)
            {
                if (label.Key != null)
                {
                    label.Key.localScale = label.Value;
                }
            }
            _scaledLabels.Clear();
            RestoreResourceAmounts();
            if (MotionPlaying)
            {
                ActiveDraws = ActiveSummons = 0;
            }
            MotionPlaying = false;
        }

        private void RestoreResourceAmounts()
        {
            foreach (var entry in _authoritativeAmounts)
            {
                if (entry.Key != null)
                {
                    entry.Key.text = entry.Value;
                }
            }
            _authoritativeAmounts.Clear();
        }

        private CardWidget MotionCard(CardWidget prefab, CardView card, bool hand)
        {
            var ghost = Instantiate(prefab, _flightRoot);
            _motionVisuals.Add(ghost.gameObject);
            ghost.Bind(card, card == null, false, false, hand);
            ghost.SetInFlight(true);
            ghost.SetActionPermissions(false, false, false);
            return ghost;
        }

        private void RemoveMotionVisual(GameObject visual)
        {
            visual.SetActive(false);
            _motionVisuals.Remove(visual);
            Destroy(visual);
        }

        private void Cover(CardWidget widget)
        {
            if (widget != null && widget.TryGetComponent<CanvasGroup>(out var group) &&
                !_coveredCards.ContainsKey(group))
            {
                _coveredCards.Add(group, (group.alpha, group.blocksRaycasts));
                group.alpha = 0;
                group.blocksRaycasts = false;
            }
        }

        private void Uncover(CardWidget widget)
        {
            if (widget != null && widget.TryGetComponent<CanvasGroup>(out var group) &&
                _coveredCards.Remove(group, out var visibility))
            {
                group.alpha = visibility.Alpha;
                group.blocksRaycasts = visibility.Raycasts;
            }
        }

        internal void RestoreMotionCover()
        {
            foreach (var cover in _coveredCards)
            {
                if (cover.Key != null)
                {
                    cover.Key.alpha = 0;
                    cover.Key.blocksRaycasts = false;
                }
            }
        }

        private float Ease(float t) => Settings != null ? Settings.Ease(t) : Mathf.SmoothStep(0, 1, t);

        private static Vector3 ArcPosition(Vector3 start, Vector3 end, float progress, Vector3 controlOffset)
        {
            return Vector3.Lerp(start, end, progress) + controlOffset * (2 * progress * (1 - progress));
        }

        private void Sample(CardWidget ghost, MotionPose from, MotionPose to, float t, float arc, float alpha)
        {
            var rect = (RectTransform)ghost.transform;
            rect.position = ArcPosition(from.Position, to.Position, t,
                _flightRoot.TransformVector(Vector3.up * (2 * arc)));
            rect.rotation = Quaternion.Slerp(from.Rotation, to.Rotation, t);
            rect.localScale = Vector3.Lerp(from.Scale, to.Scale, t);
            rect.sizeDelta = Vector2.Lerp(from.Size, to.Size, t);
            ghost.GetComponent<CanvasGroup>().alpha = alpha;
        }

        internal IEnumerator MoveCard(CardWidget prefab, CardView card, bool hand, MotionPose from,
            MotionPose to, float duration, float arc, bool fade, CardWidget final, bool draw = false, bool summon = false,
            CardWidget arrivalPrefab = null)
        {
            if (draw)
            {
                ++ActiveDraws;
                ++DrawsPresented;
                ClientAudio.Play(SoundCue.Draw);
            }
            if (summon)
            {
                ++ActiveSummons;
                ++SummonsPresented;
            }
            Cover(final);
            bool revealDraw = draw && card != null;
            var ghost = MotionCard(prefab, revealDraw ? null : card, hand);
            CardWidget arrival = null;
            for (float elapsed = 0; elapsed < duration; elapsed += Time.unscaledDeltaTime)
            {
                float t = Ease(elapsed / duration);
                float blend = revealDraw ? Mathf.InverseLerp(.36f, .60f, t)
                    : arrivalPrefab != null ? Mathf.InverseLerp(.67f, .89f, t) : 0;
                if (blend > 0 && arrival == null)
                {
                    arrival = MotionCard(arrivalPrefab ?? prefab, card, revealDraw);
                }
                float settle = summon ? 1 + Mathf.Sin(Mathf.PI * Mathf.InverseLerp(.75f, 1, t)) * .04f : 1;
                if (draw)
                {
                    settle += (Settings.DrawScale - 1) * Mathf.Sin(Mathf.PI * t);
                }
                var settling = to.Inset(settle);
                Sample(ghost, from, settling, t, arc, fade ? 1 - t : 1 - blend);
                if (arrival != null)
                {
                    Sample(arrival, from, settling, t, arc, blend);
                }
                yield return null;
            }
            if (arrival != null)
            {
                RemoveMotionVisual(arrival.gameObject);
            }
            RemoveMotionVisual(ghost.gameObject);
            Uncover(final);
            if (draw)
            {
                --ActiveDraws;
            }
            if (summon)
            {
                --ActiveSummons;
            }
        }

        internal IEnumerator Manifest(CardWidget prefab, CardView before, CardView after,
            MotionPose pose, CardWidget final, float duration)
        {
            Cover(final);
            var original = MotionCard(prefab, before, false);
            var form = MotionCard(prefab, after, false);
            for (float elapsed = 0; elapsed < duration; elapsed += Time.unscaledDeltaTime)
            {
                float t = elapsed / duration;
                float exit = Ease(Mathf.InverseLerp(0, .50f, t));
                float enter = Ease(Mathf.InverseLerp(.38f, 1, t));
                Sample(original, pose, pose.Inset(.75f), exit, 0, 1 - exit);
                Sample(form, pose.Inset(.75f), pose, enter, 0, enter);
                yield return null;
            }
            RemoveMotionVisual(original.gameObject);
            RemoveMotionVisual(form.gameObject);
            Uncover(final);
        }

        internal IEnumerator Raid(CardWidget attackerPrefab, CardView attacker, MotionPose source,
            Vector3 target, CardWidget attackerLive, CardWidget defenderPrefab, CardView defender,
            MotionPose defenderPose, CardWidget defenderLive, Action<Vector3, Vector3> impact)
        {
            Cover(attackerLive);
            Cover(defenderLive);
            var striker = MotionCard(attackerPrefab, attacker, false);
            var blocker = defender != null ? MotionCard(defenderPrefab, defender, false) : null;
            var direction = (target - source.Position).normalized;
            var unit = _flightRoot.lossyScale.y;
            var windup = source.At(source.Position - direction * (34f * unit)).Inset(.96f);
            float separation = Vector3.Distance(source.Position, target);
            float cardContactDistance = (source.Size.y * source.Scale.y + defenderPose.Size.y * defenderPose.Scale.y)
                * unit * .38f;
            float approach = Mathf.Max(0, separation - cardContactDistance);
            var strike = source.At(source.Position + direction * (blocker != null ? approach * .62f : separation * .84f))
                .Inset(1.04f);
            var block = defenderPose.At(target - direction * (approach * .38f));
            var recoil = defenderPose.At(target + direction * (24f * unit));
            if (blocker != null)
            {
                Sample(blocker, defenderPose, defenderPose, 0, 0, 1);
            }
            yield return SampleRaid(Settings.RaidWindupDuration, striker, source, windup, null, defenderPose, defenderPose);
            yield return SampleRaid(Settings.RaidAdvanceDuration, striker, windup, strike, blocker, defenderPose, block);
            impact?.Invoke(strike.Position, block.Position);
            yield return SampleRaid(Settings.RaidReturnDuration * .38f, striker, strike,
                strike.At(strike.Position - direction * (62f * unit)), blocker, block, recoil);
            yield return SampleRaid(Settings.RaidReturnDuration * .62f, striker,
                strike.At(strike.Position - direction * (62f * unit)), source, blocker, recoil, defenderPose);
            RemoveMotionVisual(striker.gameObject);
            if (blocker != null)
            {
                RemoveMotionVisual(blocker.gameObject);
            }
            Uncover(attackerLive);
            Uncover(defenderLive);
        }

        private IEnumerator SampleRaid(float duration, CardWidget striker, MotionPose from, MotionPose to,
            CardWidget blocker, MotionPose blockFrom, MotionPose blockTo)
        {
            for (float elapsed = 0; elapsed < duration; elapsed += Time.unscaledDeltaTime)
            {
                float progress = Ease(elapsed / duration);
                Sample(striker, from, to, progress, 0, 1);
                if (blocker != null)
                {
                    Sample(blocker, blockFrom, blockTo, progress, 0, 1);
                }
                yield return null;
            }
        }

        internal IEnumerator Highlight(CardWidget prefab, CardView card, MotionPose pose, CardWidget source,
            IEnumerable<(CardWidget Live, CardWidget Prefab, CardView Card, MotionPose Pose)> targets, float duration)
        {
            var targetVisuals = new List<(CardWidget Ghost, MotionPose Pose)>();
            foreach (var target in targets)
            {
                if (target.Live != null)
                {
                    target.Live.Pulse();
                }
                else
                {
                    targetVisuals.Add((MotionCard(target.Prefab, target.Card, false), target.Pose));
                }
            }
            if (source != null)
            {
                source.Pulse();
            }
            CardWidget ghost = source == null && card != null ? MotionCard(prefab, card, true) : null;
            for (float elapsed = 0; elapsed < duration; elapsed += Time.unscaledDeltaTime)
            {
                float envelope = Mathf.Sin(elapsed / duration * Mathf.PI);
                if (ghost != null)
                {
                    Sample(ghost, pose.Inset(.92f), pose, envelope, 0, Mathf.Min(1, envelope * 1.8f));
                }
                foreach (var target in targetVisuals)
                {
                    Sample(target.Ghost, target.Pose, target.Pose.Inset(1.04f), envelope, 0,
                        Mathf.Min(.8f, envelope * 1.4f));
                }
                yield return null;
            }
            if (ghost != null)
            {
                RemoveMotionVisual(ghost.gameObject);
            }
            foreach (var target in targetVisuals)
            {
                RemoveMotionVisual(target.Ghost.gameObject);
            }
        }

        private GameObject CreateNumberPopup(Vector3 position, string label, Color color)
        {
            var popup = Instantiate(_numberPopupPrefab, _flightRoot);
            popup.transform.position = position;
            var text = popup.GetComponentInChildren<TMP_Text>();
            text.text = label;
            text.color = color;
            return popup;
        }

        internal void ImpactNumber(Vector3 position, int delta)
        {
            if (_numberPopupPrefab != null && delta != 0)
            {
                StartCoroutine(FloatNumber(position, delta));
            }
        }

        private IEnumerator FloatNumber(Vector3 position, int delta)
        {
            Color color = delta > 0 ? new Color(.35f, 1, .65f) : new Color(.95f, .25f, .28f);
            var popup = CreateNumberPopup(position, delta > 0 ? "+" + delta : "−" + -delta, color);
            _motionVisuals.Add(popup);
            var text = popup.GetComponentInChildren<TMP_Text>();
            for (float elapsed = 0; elapsed < Settings.HealthNumberDuration; elapsed += Time.unscaledDeltaTime)
            {
                float t = elapsed / Settings.HealthNumberDuration;
                popup.transform.position = position + _flightRoot.TransformVector(Vector3.up * (42 * Ease(t)));
                color.a = 1 - Mathf.InverseLerp(.55f, 1, t);
                text.color = color;
                yield return null;
                if (popup == null || !popup.activeSelf)
                {
                    yield break;
                }
            }
            RemoveMotionVisual(popup);
        }

        internal IEnumerator HighlightResource(TMP_Text amount, int value)
        {
            if (amount == null)
            {
                yield break;
            }
            amount.text = value.ToString();
            var target = amount.transform;
            var original = target.localScale;
            _scaledLabels.Add(target, original);
            for (float elapsed = 0; elapsed < Settings.CrestHighlightDuration; elapsed += Time.unscaledDeltaTime)
            {
                target.localScale = original * (1 + .18f * Mathf.Sin(Mathf.PI * elapsed / Settings.CrestHighlightDuration));
                yield return null;
            }
            target.localScale = original;
            _scaledLabels.Remove(target);
        }
    }
}
