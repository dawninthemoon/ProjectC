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
        private readonly Dictionary<CardWidget, (int? Instance, CardWidget HiddenSlot, bool Waiting)> _cardVisuals =
            new Dictionary<CardWidget, (int?, CardWidget, bool)>();
        private readonly HashSet<CardWidget> _suppressedCards = new HashSet<CardWidget>();
        private Func<int, CardWidget> _findLiveCard;
        private readonly Dictionary<TMP_Text, Color> _highlightedCounters = new Dictionary<TMP_Text, Color>();
        private readonly Dictionary<Transform, Vector3> _scaledLabels = new Dictionary<Transform, Vector3>();
        private readonly Queue<IEnumerator> _queuedMotion = new Queue<IEnumerator>();
        private readonly HashSet<BattleVfxCue> _playingArenaCues = new HashSet<BattleVfxCue>();
        private int _arenaGeneration;
        private Coroutine _motion;
        private YakouSlimTurnView _slimTurn;
        private Coroutine _bannerPlayback;
        private const int NormalQueueSize = 3;
        private const float MaximumCatchUp = 2.5f;
        internal bool MotionPlaying { get; private set; }
        internal float MotionDelta => Time.unscaledDeltaTime * Mathf.Clamp(
            1 + (_queuedMotion.Count - NormalQueueSize) * .15f, 1, MaximumCatchUp);

        internal readonly struct MotionPose
        {
            public readonly Vector3 Position;
            public readonly Quaternion Rotation;
            public readonly Vector3 Scale;
            public readonly Vector2 Size;
            public readonly Vector2[] FieldQuad;

            public MotionPose(Vector3 position, Quaternion rotation, Vector3 scale, Vector2 size, Vector2[] fieldQuad = null)
            {
                Position = position;
                Rotation = rotation;
                Scale = scale;
                Size = size;
                FieldQuad = fieldQuad;
            }

            public MotionPose Inset(float scale)
            {
                return new MotionPose(Position, Rotation, Scale * scale, Size, FieldQuad);
            }

            public MotionPose At(Vector3 position)
            {
                return new MotionPose(position, Rotation, Scale, Size, FieldQuad);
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
                zone.Layout.CardSize, zone.Layout.FieldProjection(slot, count));
        }

        internal static Vector3 Center(RectTransform rect) => rect.TransformPoint(rect.rect.center);

        private Vector3 OverlayScale(Transform target)
        {
            return new Vector3(target.lossyScale.x / _flightRoot.lossyScale.x,
                target.lossyScale.y / _flightRoot.lossyScale.y, 1);
        }

        internal void PlayMotion(IEnumerable<IEnumerator> clips)
        {
            if (!isActiveAndEnabled)
            {
                return;
            }
            foreach (var clip in clips)
            {
                _queuedMotion.Enqueue(clip);
            }
            if (!MotionPlaying && _queuedMotion.Count > 0)
            {
                MotionPlaying = true;
                _motion = StartCoroutine(PlayClips());
            }
        }

        private IEnumerator PlayClips()
        {
            // Start on the next frame so cancellation always owns the coroutine handle.
            yield return null;
            while (_queuedMotion.Count > 0)
            {
                yield return _queuedMotion.Dequeue();
            }
            MotionPlaying = false;
            _motion = null;
        }

        private void StartBanner(string title, bool own)
        {
            StopBanner();
            _bannerPlayback = StartCoroutine(PlayBanner(title, own));
        }

        private IEnumerator PlayBanner(string title, bool own)
        {
            // Capture the rendered board before the overlay can appear in the captured frame.
            if (!Application.isBatchMode)
            {
                yield return new WaitForEndOfFrame();
            }
            else
            {
                yield return null;
            }
            if (_slimTurn == null)
            {
                var prefab = Resources.Load<GameObject>("UI/YakouSlimTurn");
                _slimTurn = Instantiate(prefab, transform).GetComponent<YakouSlimTurnView>();
            }
            _slimTurn.transform.SetAsLastSibling();
            _slimTurn.Show(title, own);
            for (float elapsed = 0; elapsed < YakouSlimTurnView.Duration; elapsed += Time.unscaledDeltaTime)
            {
                _slimTurn.Sample(elapsed);
                yield return null;
            }
            _slimTurn.Hide();
            _bannerPlayback = null;
        }

        private void StopBanner()
        {
            if (_bannerPlayback != null)
            {
                StopCoroutine(_bannerPlayback);
                _bannerPlayback = null;
            }
            if (_slimTurn != null)
            {
                _slimTurn.Hide();
            }
        }

        internal IEnumerator CutIn(string title, bool own, string cue)
        {
            if (cue is "turn" or "chainIntro")
            {
                ClientAudio.PlaySynchronized(cue == "turn" ? SoundCue.TurnStart : SoundCue.ChainStart);
            }
            StartBanner(title, own);
            while (_bannerPlayback != null)
            {
                yield return null;
            }
        }

        internal IEnumerator MotionWait(float duration)
        {
            for (float elapsed = 0; elapsed < duration; elapsed += MotionDelta)
            {
                yield return null;
            }
        }

        internal void StopMotion()
        {
            if (_motion != null)
            {
                StopCoroutine(_motion);
                _motion = null;
            }
            ++_arenaGeneration;
            foreach (var cue in _playingArenaCues)
            {
                _vfx.Release(cue);
            }
            _playingArenaCues.Clear();
            foreach (var visual in _motionVisuals)
            {
                if (visual != null)
                {
                    visual.SetActive(false);
                    Destroy(visual);
                }
            }
            _motionVisuals.Clear();
            _cardVisuals.Clear();
            SyncMotionCards();
            foreach (var label in _scaledLabels)
            {
                if (label.Key != null)
                {
                    label.Key.localScale = label.Value;
                }
            }
            _scaledLabels.Clear();
            foreach (var counter in _highlightedCounters)
            {
                if (counter.Key != null)
                {
                    counter.Key.color = counter.Value;
                }
            }
            _highlightedCounters.Clear();
            _chainCard = null;
            _queuedMotion.Clear();
            StopBanner();
            if (MotionPlaying)
            {
                ActiveDraws = ActiveSummons = 0;
            }
            MotionPlaying = false;
        }

        internal void ShowArenaCue(Vector3 position, float duration, BattleVfxCue.Arena kind)
        {
            PlayArenaCue(duration, (cue, t) => cue.SampleArena(position, t, kind));
        }

        private void ShowArenaLink(Vector3 from, Vector3 to, float duration, bool attack)
        {
            if (_vfx != null && (to - from).sqrMagnitude > .01f)
            {
                var direction = (Vector2)_vfx.transform.InverseTransformVector(to - from);
                PlayArenaCue(duration, (cue, t) => cue.SampleLink((from + to) * .5f, direction, t, attack));
            }
        }

        private void PlayArenaCue(float duration, Action<BattleVfxCue, float> sample)
        {
            var cue = _vfx?.AcquireSummon();
            if (cue != null)
            {
                _playingArenaCues.Add(cue);
                StartCoroutine(SampleArenaCue(cue, duration, sample, _arenaGeneration));
            }
        }

        private IEnumerator SampleArenaCue(BattleVfxCue cue, float duration, Action<BattleVfxCue, float> sample,
            int generation)
        {
            for (float elapsed = 0; elapsed < duration; elapsed += MotionDelta)
            {
                if (generation != _arenaGeneration)
                {
                    yield break;
                }
                sample(cue, elapsed / duration);
                yield return null;
            }
            if (generation == _arenaGeneration)
            {
                _playingArenaCues.Remove(cue);
                _vfx.Release(cue);
            }
        }

        private CardWidget MotionCard(CardWidget prefab, CardView card, bool hand,
            int? instance = null, CardWidget hiddenSlot = null, bool waiting = false)
        {
            var ghost = Instantiate(prefab, _flightRoot);
            _motionVisuals.Add(ghost.gameObject);
            ghost.Bind(card, card == null, false, false, hand);
            ghost.SetInFlight(true);
            var group = ghost.GetComponent<CanvasGroup>();
            group.blocksRaycasts = group.interactable = false;
            ghost.SetActionPermissions(false, false, false);
            int? identity = instance ?? card?.Id;
            if (identity.HasValue || hiddenSlot != null)
            {
                _cardVisuals.Add(ghost, (identity, hiddenSlot, waiting));
                SyncMotionCards();
            }
            return ghost;
        }

        private void RemoveMotionVisual(GameObject visual)
        {
            visual.SetActive(false);
            _motionVisuals.Remove(visual);
            if (visual.TryGetComponent<CardWidget>(out var card) && _cardVisuals.Remove(card))
            {
                SyncMotionCards();
            }
            Destroy(visual);
        }

        internal void BindMotionCards(Func<int, CardWidget> findLiveCard)
        {
            _findLiveCard = findLiveCard;
            SyncMotionCards();
        }

        private void SyncMotionCards()
        {
            if (_cardVisuals.Count == 0 && _suppressedCards.Count == 0)
            {
                return;
            }
            var activeInstances = new HashSet<int>();
            var nextSuppressed = new HashSet<CardWidget>();
            foreach (var visual in _cardVisuals.Values)
            {
                if (!visual.Waiting && visual.Instance is int id)
                {
                    activeInstances.Add(id);
                }
            }
            foreach (var entry in _cardVisuals)
            {
                var visual = entry.Value;
                var live = visual.Instance is int id ? _findLiveCard?.Invoke(id) : visual.HiddenSlot;
                bool waitingVisible = visual.Instance is int pending && live != null && !activeInstances.Contains(pending);
                if (visual.Waiting)
                {
                    entry.Key.gameObject.SetActive(waitingVisible);
                }
                if (live != null && (!visual.Waiting || waitingVisible) &&
                    (visual.Instance.HasValue || live.Hidden))
                {
                    nextSuppressed.Add(live);
                }
            }
            // Resolve live widgets again after every render. A pooled widget can now represent a
            // different instance, while the original instance may have moved to another zone.
            foreach (var widget in _suppressedCards)
            {
                if (widget != null && !nextSuppressed.Contains(widget))
                {
                    widget.SetMotionVisualOwned(false);
                }
            }
            _suppressedCards.Clear();
            foreach (var widget in nextSuppressed)
            {
                widget.SetMotionVisualOwned(true);
                _suppressedCards.Add(widget);
            }
        }

        private float Ease(float t) => Settings != null ? Settings.Ease(t) : Mathf.SmoothStep(0, 1, t);

        private static Vector3 ArcPosition(Vector3 start, Vector3 end, float progress, Vector3 controlOffset)
        {
            return Vector3.Lerp(start, end, progress) + controlOffset * (2 * progress * (1 - progress));
        }

        private void Sample(CardWidget ghost, MotionPose from, MotionPose to, float t, float arc, float alpha,
            float roll = 0)
        {
            var rect = (RectTransform)ghost.transform;
            rect.position = ArcPosition(from.Position, to.Position, t,
                _flightRoot.TransformVector(Vector3.up * (2 * arc)));
            rect.rotation = Quaternion.Slerp(from.Rotation, to.Rotation, t) * Quaternion.Euler(0, 0, roll);
            rect.localScale = Vector3.Lerp(from.Scale, to.Scale, t);
            rect.sizeDelta = Vector2.Lerp(from.Size, to.Size, t);
            ghost.GetComponent<CanvasGroup>().alpha = alpha;
        }

        private IEnumerator NormalSummon(CardWidget fieldPrefab, CardView card, MotionPose from,
            MotionPose to, float arc)
        {
            float travelTime = YakouSummonBurst.TravelTime;
            const float MaximumTravelStep = .04f;
            ++ActiveSummons;
            ++SummonsPresented;
            var incoming = MotionCard(fieldPrefab, card, false);
            if (incoming.TryGetComponent<BattleFieldSurface>(out var surface))
            {
                surface.SetQuad(to.FieldQuad);
            }
            // A short flight uses a smaller arc so its apex cannot carry the card past the slot.
            float travelDistance = Vector2.Distance(_flightRoot.InverseTransformPoint(from.Position),
                _flightRoot.InverseTransformPoint(to.Position));
            arc = Mathf.Min(arc, travelDistance * .18f);
            // Keep the incoming card legible if a slow frame would skip most of the flight.
            for (float elapsed = 0; elapsed < travelTime; elapsed += Mathf.Min(MotionDelta, MaximumTravelStep))
            {
                float remaining = 1 - elapsed / travelTime;
                float progress = 1 - remaining * remaining;
                Sample(incoming, from, to, progress, arc, 1);
                yield return null;
            }

            // The final pose is sampled before releasing the live slot's rendering claim.
            // Both operations occur before the frame is rendered.
            Sample(incoming, to, to, 1, 0, 1);
            RemoveMotionVisual(incoming.gameObject);
            var live = card != null ? _findLiveCard?.Invoke(card.Id) : null;
            ClientAudio.PlaySynchronized(SoundCue.Summon);

            var prefab = Resources.Load<YakouSummonBurst>("UI/BattleB/NormalSummonBurst");
            if (prefab == null)
            {
                --ActiveSummons;
                Debug.LogError("Missing normal summon VFX prefab.", this);
                yield break;
            }
            var effect = Instantiate(prefab, _flightRoot);
            _motionVisuals.Add(effect.gameObject);
            effect.Initialize(_flightRoot, live, to);
            for (float elapsed = 0; elapsed < YakouSummonBurst.EnergyTime; elapsed += MotionDelta)
            {
                effect.Sample(elapsed);
                yield return null;
            }
            RemoveMotionVisual(effect.gameObject);
            --ActiveSummons;
        }

        internal IEnumerator MoveCard(CardWidget prefab, CardView card, bool hand, MotionPose from,
            MotionPose to, float duration, float arc, bool fade, CardWidget final, bool draw = false, bool summon = false,
            CardWidget arrivalPrefab = null, string cue = null)
        {
            if (summon && cue == "summon" && arrivalPrefab != null)
            {
                yield return NormalSummon(arrivalPrefab, card, from, to, arc);
                yield break;
            }

            const float SummonReveal = .58f;
            const float SummonSettle = .93f;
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
                // The slot effect is created first so the incoming card always renders in front of it.
                PlayFieldShot(cue == "special" ? FieldShot.SpecialSummon : FieldShot.Summon,
                    to.Position, to.Position, duration, SummonReveal);
            }
            else if (!draw && cue is "salvage" or "discard" or "necromancy" or "devour")
            {
                ClientAudio.PlaySynchronized(SoundCue.Move);
            }
            bool revealDraw = draw && card != null;
            var ghost = MotionCard(prefab, revealDraw ? null : card, hand, card?.Id,
                card == null ? final : null);
            if (cue == "destroy" && ghost.TryGetComponent<BattleFieldSurface>(out var surface))
            {
                surface.SetQuad(from.FieldQuad);
            }
            var clip = cue == null ? default : YakouMotionProfile.Get(cue);
            bool changedFace = false;
            bool accented = false;
            for (float elapsed = 0; elapsed < duration; elapsed += MotionDelta)
            {
                float progress = elapsed / duration;
                float t = cue == null ? Ease(progress) : clip.Ease(progress);
                if (!accented && summon && progress >= SummonReveal)
                {
                    accented = true;
                    ClientAudio.PlaySynchronized(cue == "special" ? SoundCue.SpecialSummon : SoundCue.Summon);
                }
                if (!accented && cue == "destroy" && elapsed >= duration * .17f)
                {
                    accented = true;
                    ShowArenaCue(from.Position, duration * .54f, BattleVfxCue.Arena.Destruction);
                }
                float blend = revealDraw ? Mathf.InverseLerp(.36f, .60f, t)
                    : summon && progress >= SummonReveal ? 1 : 0;
                if (!changedFace && blend >= .5f)
                {
                    changedFace = true;
                    if (arrivalPrefab == null)
                    {
                        ghost.Bind(card, false, false, false, hand);
                    }
                    else
                    {
                        var incoming = ghost;
                        ghost = MotionCard(arrivalPrefab, card, false);
                        if (ghost.TryGetComponent<BattleFieldSurface>(out var arrivalSurface))
                        {
                            arrivalSurface.SetQuad(to.FieldQuad);
                        }
                        RemoveMotionVisual(incoming.gameObject);
                    }
                }
                if (summon && changedFace)
                {
                    float reveal = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(SummonReveal, SummonSettle, progress));
                    var landing = to.Inset(Mathf.Lerp(clip.Scale, 1, reveal));
                    Sample(ghost, landing, landing, 0, 0, Mathf.Lerp(.22f, 1, reveal));
                }
                else
                {
                    float opacity = fade ? 1 - Mathf.InverseLerp(.73f, 1, progress) : 1;
                    if (summon)
                    {
                        opacity *= Mathf.Lerp(1, .22f, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.30f, SummonReveal, progress)));
                    }
                    float roll = clip.Rotation * Mathf.Sin(Mathf.PI * t);
                    Sample(ghost, from, to, t, arc, opacity, roll);
                }
                yield return null;
            }
            RemoveMotionVisual(ghost.gameObject);
            if (draw)
            {
                --ActiveDraws;
            }
            if (summon)
            {
                --ActiveSummons;
            }
        }

        internal IEnumerator PrepareManifest(CardWidget prefab, CardView before, CardView after, MotionPose pose, bool own)
        {
            // Keep the old form at the slot while earlier server events in the same batch play.
            var visual = MotionCard(prefab, before, false, after.Id, waiting: true);
            Sample(visual, pose, pose, 0, 0, 1);
            return Manifest(visual, after, pose, own);
        }

        private IEnumerator Manifest(CardWidget visual, CardView after, MotionPose pose, bool own)
        {
            _cardVisuals[visual] = (after.Id, null, false);
            visual.gameObject.SetActive(true);
            SyncMotionCards();
            var clip = YakouMotionProfile.Get("manifest");
            StartBanner("manifest", own);
            const float formSwap = .64f;
            PlayFieldShot(FieldShot.Manifest, pose.Position, pose.Position, clip.Duration, formSwap);
            bool changedForm = false;
            for (float elapsed = 0; elapsed < clip.Duration; elapsed += MotionDelta)
            {
                float t = elapsed / clip.Duration;
                if (t >= formSwap)
                {
                    if (!changedForm)
                    {
                        changedForm = true;
                        ClientAudio.PlaySynchronized(SoundCue.Transform);
                        visual.Bind(after, false, false, false, false);
                    }
                    float enter = Mathf.InverseLerp(formSwap, 1, t);
                    Sample(visual, pose.Inset(.8f * clip.Scale), pose, enter, 0, 1);
                }
                else
                {
                    Sample(visual, pose, pose.Inset(.72f), Mathf.InverseLerp(0, formSwap, t), 0, 1);
                }
                yield return null;
            }
            RemoveMotionVisual(visual.gameObject);
        }

        internal IEnumerator Raid(CardWidget attackerPrefab, CardView attacker, MotionPose source,
            Vector3 target, CardWidget defenderPrefab, CardView defender,
            MotionPose defenderPose, Action<Vector3, Vector3> impact)
        {
            var striker = MotionCard(attackerPrefab, attacker, false);
            var blocker = defender != null ? MotionCard(defenderPrefab, defender, false) : null;
            if (blocker != null && blocker.TryGetComponent<BattleFieldSurface>(out var surface))
            {
                // The slot tilt is a projected mesh, so copying the RectTransform rotation alone flattens it.
                surface.SetQuad(defenderPose.FieldQuad);
            }
            var clip = YakouMotionProfile.Get(blocker != null ? "impact" : "direct");
            float direction = Mathf.Sign(target.y - source.Position.y);
            Vector3 wind = source.Position + _flightRoot.TransformVector(Vector3.down * (direction * clip.Arc));
            Vector3 contact = Vector3.Lerp(source.Position, target, blocker == null ? .91f : .8f);
            bool hit = false;
            bool charged = false;
            for (float elapsed = 0; elapsed < clip.Duration; elapsed += MotionDelta)
            {
                float t = elapsed / clip.Duration;
                float windup = Mathf.InverseLerp(0, .31f, t);
                float advance = Mathf.InverseLerp(clip.Duration * .31f, clip.Commit, elapsed);
                float back = Mathf.InverseLerp(clip.Commit + clip.Freeze, clip.Duration, elapsed);
                Vector3 point = windup < 1
                    ? Vector3.Lerp(source.Position, wind, YakouMotionProfile.OutCubic(windup))
                    : advance < 1 ? Vector3.Lerp(wind, contact, advance * advance * advance)
                    : Vector3.Lerp(contact, source.Position, YakouMotionProfile.OutCubic(back));
                if (!charged && windup >= 1)
                {
                    charged = true;
                    ClientAudio.PlaySynchronized(SoundCue.Attack);
                    PlayFieldShot(FieldShot.Swing, wind, contact, clip.Commit - clip.Duration * .31f);
                }
                if (!hit && elapsed >= clip.Commit)
                {
                    hit = true;
                    PlayFieldShot(FieldShot.Clash, wind, contact, .33f);
                    ClientAudio.PlaySynchronized(blocker == null ? SoundCue.Damage : SoundCue.Hit);
                    impact?.Invoke(contact, target);
                }
                var attacking = source.At(point).Inset(1 + (clip.Scale - 1) * Mathf.Sin(Mathf.PI * t));
                Sample(striker, attacking, attacking, 0, 0, 1, clip.Rotation * Mathf.Sin(Mathf.PI * t));
                if (blocker != null)
                {
                    float recoil = Mathf.InverseLerp(.52f, .92f, t);
                    float x = Mathf.Sin(recoil * Mathf.PI * 6) * clip.Shake * (1 - recoil);
                    float y = Mathf.Sin(Mathf.PI * Mathf.InverseLerp(.52f, .89f, t)) * 12 * direction;
                    var defending = defenderPose.At(target + _flightRoot.TransformVector(new Vector3(x, y, 0)));
                    Sample(blocker, defending, defending, 0, 0, 1);
                }
                yield return null;
            }
            if (!hit)
            {
                impact?.Invoke(contact, target);
            }
            RemoveMotionVisual(striker.gameObject);
            if (blocker != null)
            {
                RemoveMotionVisual(blocker.gameObject);
            }
        }

        internal IEnumerator Highlight(CardWidget prefab, CardView card, MotionPose pose, CardWidget source,
            IEnumerable<(CardWidget Live, CardWidget Prefab, CardView Card, MotionPose Pose)> targets, string cue, bool own)
        {
            var clip = YakouMotionProfile.Get(cue);
            float duration = clip.Duration;
            if (clip.CutIn > 0)
            {
                StartBanner("response", own);
            }
            ClientAudio.PlaySynchronized(cue == "response" ? SoundCue.Response : SoundCue.CardUse);
            if (card != null)
            {
                PlayStamp(FieldStamp.Seal, source != null ? source.WorldCenter : pose.Position,
                    .42f, new Vector2(185, 185), WardBlue, 12);
            }
            var targetVisuals = new List<(CardWidget Ghost, MotionPose Pose)>();
            var visualized = new HashSet<int>();
            if (card != null)
            {
                visualized.Add(card.Id);
            }
            foreach (var target in targets)
            {
                if (!visualized.Add(target.Card.Id))
                {
                    continue;
                }
                if (source != null || card != null)
                {
                    Vector3 sourcePosition = source != null ? source.WorldCenter : pose.Position;
                    ShowArenaLink(sourcePosition, target.Pose.Position, clip.Duration * .73f, attack: false);
                }
                if (target.Live?.Card?.Id == target.Card.Id && target.Live.gameObject.activeSelf)
                {
                    target.Live.Pulse();
                }
                else
                {
                    targetVisuals.Add((MotionCard(target.Prefab, target.Card, false), target.Pose));
                }
            }
            if (source?.Card?.Id != card?.Id || source != null && !source.gameObject.activeSelf)
            {
                source = null;
            }
            if (source != null)
            {
                source.Pulse();
            }
            CardWidget ghost = source == null && card != null ? MotionCard(prefab, card, true) : null;
            for (float elapsed = 0; elapsed < duration; elapsed += MotionDelta)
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
            text.raycastTarget = false;
            text.text = label;
            text.color = color;
            return popup;
        }

        internal void ImpactNumber(Vector3 position, int delta, float? duration = null)
        {
            if (_numberPopupPrefab != null && delta != 0)
            {
                StartCoroutine(FloatNumber(position, delta, duration));
            }
        }

        internal void ShowImpact(Vector3 position, float duration)
        {
            StartCoroutine(ImpactSlash(position, duration));
        }

        private IEnumerator ImpactSlash(Vector3 position, float duration)
        {
            var prefab = Resources.Load<GameObject>("UI/YakouMotionImpact");
            if (prefab == null)
            {
                yield break;
            }
            var effect = Instantiate(prefab, _flightRoot);
            effect.transform.position = position;
            _motionVisuals.Add(effect);
            var group = effect.GetComponent<CanvasGroup>();
            for (float elapsed = 0; elapsed < duration; elapsed += MotionDelta)
            {
                group.alpha = .74f * Mathf.Pow(1 - elapsed / duration, 2);
                yield return null;
                if (effect == null || !effect.activeSelf)
                {
                    yield break;
                }
            }
            RemoveMotionVisual(effect);
        }

        private IEnumerator FloatNumber(Vector3 position, int delta, float? duration)
        {
            Color color = delta > 0 ? new Color32(185, 241, 196, 255) : new Color32(255, 245, 231, 255);
            var popup = CreateNumberPopup(position, delta > 0 ? "+" + delta : "−" + -delta, color);
            _motionVisuals.Add(popup);
            // This prefab also serves GameCore. Yakou owns its animation and ink placement.
            if (popup.TryGetComponent<Animator>(out var animator))
            {
                animator.enabled = false;
            }
            var text = popup.GetComponentInChildren<TMP_Text>();
            var rect = text.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one * .5f;
            rect.anchoredPosition = new Vector2(0, 25.5f);
            rect.sizeDelta = new Vector2(154, 83);
            text.alignment = TextAlignmentOptions.Center;
            text.enableAutoSizing = false;
            text.fontSize = 69;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.fontStyle |= FontStyles.Bold | FontStyles.Italic;
            text.outlineColor = new Color32(19, 21, 26, 255);
            text.outlineWidth = .08f;
            text.UpdateMeshPadding();
            var clip = YakouMotionProfile.Get(delta < 0 ? "damage" : "heal");
            float lifetime = duration ?? clip.Duration;
            for (float elapsed = 0; elapsed < lifetime; elapsed += MotionDelta)
            {
                float t = elapsed / lifetime;
                float eased = clip.Ease(t);
                popup.transform.position = position + _flightRoot.TransformVector(Vector3.up * (clip.Arc * eased));
                rect.localScale = Vector3.one * Mathf.Lerp(1.24f, 1, eased);
                color.a = 1 - Mathf.InverseLerp(.72f, 1, t);
                text.color = color;
                yield return null;
                if (popup == null || !popup.activeSelf)
                {
                    yield break;
                }
            }
            RemoveMotionVisual(popup);
        }

        internal IEnumerator MillTick(TMP_Text grave, bool last)
        {
            const float Interval = .160f;
            const float LastPulse = .220f;
            float duration = last ? LastPulse : Interval;
            var target = grave.transform;
            var scale = target.localScale;
            var color = grave.color;
            _scaledLabels.Add(target, scale);
            _highlightedCounters.Add(grave, color);
            ClientAudio.PlaySynchronized(SoundCue.MillTick);
            for (float elapsed = 0; elapsed < duration; elapsed += Time.unscaledDeltaTime)
            {
                float peak = 1 - elapsed / duration;
                peak *= peak;
                target.localScale = scale * (1 + .12f * peak);
                grave.color = Color.Lerp(color, new Color32(255, 224, 0, 255), peak);
                yield return null;
            }
            target.localScale = scale;
            grave.color = color;
            _scaledLabels.Remove(target);
            _highlightedCounters.Remove(grave);
        }

        internal IEnumerator HighlightResource(TMP_Text amount) => PulseLabel(amount, "resource");

        internal IEnumerator PulseLabel(TMP_Text amount, string cue)
        {
            if (amount == null)
            {
                yield break;
            }

            var target = amount.transform;
            var original = target.localScale;
            _scaledLabels.Add(target, original);
            var clip = YakouMotionProfile.Get(cue);
            float peak = cue == "pass" ? 1.06f : clip.Scale;
            for (float elapsed = 0; elapsed < clip.Duration; elapsed += MotionDelta)
            {
                target.localScale = original * (1 + (peak - 1) * Mathf.Sin(Mathf.PI * elapsed / clip.Duration));
                yield return null;
            }
            target.localScale = original;
            _scaledLabels.Remove(target);
        }
    }
}
