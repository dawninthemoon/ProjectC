using System;
using System.Collections;
using System.Collections.Generic;
using Game.Utils;
using TMPro;
using UnityEngine;
using UnityEngine.Sprites;

namespace ProjectC.Client
{
    public sealed partial class BattleEffectsView
    {
        private static readonly Color ChainGold = new Color(1, .83f, .25f);
        private static readonly Color ChainRed = new Color(1, .23f, .34f);
        private const float NegationContact = .53f;

        private GameObject OpenFieldVisual(string name)
        {
            var resource = Resources.Load<GameObject>("UI/" + name);
            if (resource == null)
            {
                throw new InvalidOperationException("Missing field presentation prefab " + name);
            }
            var visual = Instantiate(resource, _flightRoot);
            _motionVisuals.Add(visual);
            return visual;
        }

        private static Color Opacity(Color color, float alpha)
        {
            color.a = alpha;
            return color;
        }

        private enum FieldStamp
        {
            Seal, Paper, Cancel, Collision, Blade, Ribbons, Fracture, Gate, Stat, Ward, Trail, Zone,
        }

        private enum ActionBook
        {
            Summon, Manifest, Negation, Collision, Destroy,
        }

        private Texture2D _actionAtlas;
        private const int ActionBookFrames = 8;
        private const int ActionBookCount = 5;

        private YakouFieldFxGraphic OpenActionBook()
        {
            var layer = OpenFieldVisual("YakouFieldTrace").GetComponent<YakouFieldFxGraphic>();
            _actionAtlas ??= Resources.Load<Texture2D>("UI/YakouActionFlipbooks");
            layer.UseTexture(_actionAtlas);
            return layer;
        }

        private static void Flipbook(YakouFieldFxGraphic layer, ActionBook action, Vector2 center,
            Vector2 size, float rotation, Color tint, float progress)
        {
            if (progress < 0 || progress >= 1)
            {
                return;
            }
            float sample = progress * ActionBookFrames;
            int index = Mathf.Min((int)sample, ActionBookFrames - 1);
            float blend = index + 1 < ActionBookFrames ? sample - index : 0;
            int tile = (int)action * ActionBookFrames + index;
            layer.Stamp(tile, center, size, rotation, Opacity(tint, tint.a * (1 - blend)), ActionBookFrames, ActionBookCount);
            if (blend > 0)
            {
                layer.Stamp(tile + 1, center, size, rotation, Opacity(tint, tint.a * blend), ActionBookFrames, ActionBookCount);
            }
        }

        private void PlayActionBook(ActionBook action, Vector3 worldPoint, float duration, Vector2 size, Color color, float angle = 0)
        {
            StartCoroutine(SampleActionBook(action, worldPoint, duration, size, color, angle, _arenaGeneration));
        }

        private IEnumerator SampleActionBook(ActionBook action, Vector3 worldPoint, float duration,
            Vector2 size, Color color, float angle, int generation)
        {
            var layer = OpenActionBook();
            Vector2 center = _flightRoot.InverseTransformPoint(worldPoint);
            for (float elapsed = 0; elapsed < duration; elapsed += MotionDelta)
            {
                if (generation != _arenaGeneration)
                {
                    yield break;
                }
                layer.Clear();
                Flipbook(layer, action, center, size, angle, color, elapsed / duration);
                layer.Draw();
                yield return null;
            }
            if (generation == _arenaGeneration)
            {
                RemoveMotionVisual(layer.gameObject);
            }
        }

        private Texture2D _fieldAtlas;
        private static readonly Color WardBlue = new Color(.43f, .86f, 1);

        private YakouFieldFxGraphic OpenAtlas()
        {
            var paint = OpenFieldVisual("YakouFieldTrace").GetComponent<YakouFieldFxGraphic>();
            _fieldAtlas ??= Resources.Load<Texture2D>("UI/YakouFieldVfx");
            paint.UseTexture(_fieldAtlas);
            return paint;
        }

        private void Stamp(YakouFieldFxGraphic paint, FieldStamp kind, Vector3 world, Vector2 size, float rotation, Color tint)
        {
            paint.Stamp((int)kind, _flightRoot.InverseTransformPoint(world), size, rotation, tint);
        }

        private void PlayStamp(FieldStamp kind, Vector3 point, float duration, Vector2 size, Color tint, float rotation = 0)
        {
            StartCoroutine(StampBurst(kind, point, duration, size, tint, rotation, _arenaGeneration));
        }

        private IEnumerator StampBurst(FieldStamp kind, Vector3 point, float duration, Vector2 size, Color tint, float rotation, int generation)
        {
            var paint = OpenAtlas();
            for (float elapsed = 0; elapsed < duration; elapsed += MotionDelta)
            {
                if (generation != _arenaGeneration)
                {
                    yield break;
                }
                float t = elapsed / duration;
                paint.Clear();
                Stamp(paint, kind, point, size * (.75f + .50f * YakouMotionProfile.OutCubic(t)), rotation,
                    Opacity(tint, Mathf.Min(1, t * 14 + .30f) * (1 - Mathf.SmoothStep(0, 1, t))));
                paint.Draw();
                yield return null;
            }
            if (generation == _arenaGeneration)
            {
                RemoveMotionVisual(paint.gameObject);
            }
        }

        internal IEnumerator Ward(Vector3 point, bool contact)
        {
            ClientAudio.PlaySynchronized(SoundCue.Ward);
            PlayFieldShot(FieldShot.Ward, point, point, contact ? .52f : .40f);
            yield return MotionWait(.4f);
        }

        internal IEnumerator FieldEffect(MotionPose? source, (MotionPose Pose, bool Self)[] targets, float duration)
        {
            if (source.HasValue && Array.TrueForAll(targets, target => !target.Self))
            {
                PlayFieldShot(FieldShot.Effect, source.Value.Position, source.Value.Position, duration);
            }
            foreach (var target in targets)
            {
                PlayFieldShot(FieldShot.Effect, source?.Position ?? target.Pose.Position, target.Pose.Position, duration);
            }
            yield return MotionWait(duration);
        }

        private GameObject _chainCard;

        internal IEnumerator OpenChainCard(CardView source, MotionPose? sourcePose, int index)
        {
            if (sourcePose.HasValue)
            {
                yield break;
            }
            _chainCard = OpenFieldVisual("YakouFieldNegation");
            _chainCard.Bind("SourceTile", out CanvasGroup tile);
            _chainCard.Bind("TargetTile", out CanvasGroup target);
            _chainCard.Bind("NegationPopup", out CanvasGroup popup);
            target.gameObject.SetActive(false);
            popup.gameObject.SetActive(false);
            BindNegationTile(tile, source, index, true);
            const float EntryTime = .18f;
            for (float elapsed = 0; elapsed < EntryTime; elapsed += MotionDelta)
            {
                float progress = YakouMotionProfile.OutCubic(elapsed / EntryTime);
                PlaceTile(tile, new Vector2(960, -480 - 24 * (1 - progress)), 1, progress, 0);
                yield return null;
            }
            PlaceTile(tile, new Vector2(960, -480), 1, 1, 0);
        }

        internal void CloseChainCard()
        {
            if (_chainCard != null)
            {
                RemoveMotionVisual(_chainCard);
                _chainCard = null;
            }
        }

        internal IEnumerator FieldResource(TMP_Text label, int delta)
        {
            if (delta != 0)
            {
                var clip = YakouMotionProfile.Get("resource");
                ClientAudio.PlaySynchronized(SoundCue.Resource);
                ImpactNumber(Center(label.rectTransform) + _flightRoot.TransformVector(new Vector3(13, 26)),
                    delta, clip.Duration);
            }
            yield return HighlightResource(label);
        }

        internal IEnumerator FieldStat(Vector3 position, int delta, Action commit = null)
        {
            var clip = YakouMotionProfile.Get("effect");
            float tail = clip.Duration - clip.Commit;
            yield return MotionWait(clip.Commit);
            commit?.Invoke();
            ClientAudio.PlaySynchronized(delta > 0 ? SoundCue.StatUp : SoundCue.StatDown);
            PlayFieldShot(delta > 0 ? FieldShot.StatUp : FieldShot.StatDown, position, position, tail);
            ImpactNumber(position + _flightRoot.TransformVector(new Vector3(40, 94)), delta, tail);
            yield return MotionWait(tail);
        }

        internal IEnumerator FieldHealth(Vector3 position, int delta, Action commit = null)
        {
            var clip = YakouMotionProfile.Get(delta < 0 ? "damage" : "heal");
            yield return MotionWait(clip.Commit);
            float tail = clip.Duration - clip.Commit;
            commit?.Invoke();
            ClientAudio.PlaySynchronized(delta < 0 ? SoundCue.Damage : SoundCue.Heal);
            PlayFieldShot(delta < 0 ? FieldShot.Damage : FieldShot.Heal, position, position, tail);
            ImpactNumber(position + _flightRoot.TransformVector(new Vector3(38, 58)), delta, tail);
            yield return MotionWait(tail);
        }

        internal IEnumerator FieldDestruction(CardWidget prefab, CardView card, MotionPose pose, Vector3 grave)
        {
            const float Split = .40f;
            var clip = YakouMotionProfile.Get("destroy");
            var trace = OpenFieldVisual("YakouFieldTrace").GetComponent<YakouFieldFxGraphic>();
            var fragments = OpenFieldVisual("YakouFieldTrace").GetComponent<YakouFieldFxGraphic>();
            var ghost = MotionCard(prefab, card, false);
            if (ghost.TryGetComponent<BattleFieldSurface>(out var surface))
            {
                surface.SetQuad(pose.FieldQuad);
            }
            Sprite artwork = ghost.ArtworkImage.sprite;
            if (artwork != null)
            {
                fragments.UseTexture(artwork.texture);
            }
            Vector4 spriteUv = artwork != null ? DataUtility.GetOuterUV(artwork) : Vector4.zero;
            Vector2 center = _flightRoot.InverseTransformPoint(pose.Position);
            Vector2 destination = _flightRoot.InverseTransformPoint(grave);
            var halfSize = Vector2.Scale(pose.Size, pose.Scale) * .5f;
            var corners = new[] { new Vector2(-1, -1), Vector2.down, new Vector2(1, -1), Vector2.right,
                new Vector2(1, 1), Vector2.up, new Vector2(-1, 1), Vector2.left };
            Vector2 Uv(Vector2 point) => new Vector2(Mathf.Lerp(spriteUv.x, spriteUv.z, (point.x + 1) * .5f),
                Mathf.Lerp(spriteUv.y, spriteUv.w, (point.y + 1) * .5f));
            for (float elapsed = 0; elapsed < clip.Duration; elapsed += MotionDelta)
            {
                float t = elapsed / clip.Duration;
                trace.Clear();
                if (t < Split)
                {
                    var scale = pose.Inset(1 - .035f * Mathf.InverseLerp(.16f, Split, t));
                    Sample(ghost, scale, scale, 0, 0, 1);
                    float crack = Mathf.InverseLerp(.2f, Split, t);
                    trace.Line(center - halfSize * crack, center + halfSize * crack, 2, 2,
                        Opacity(Color.white, crack));
                }
                else
                {
                    if (ghost.gameObject.activeSelf)
                    {
                        // Keep the card ownership claim until its visible fragments finish.
                        ClientAudio.PlaySynchronized(SoundCue.Destroy);
                        PlayFieldShot(FieldShot.Shatter, pose.Position, pose.Position, clip.Duration - elapsed);
                        ghost.gameObject.SetActive(false);
                    }
                    if (artwork != null)
                    {
                        fragments.Clear();
                        float split = Mathf.InverseLerp(Split, .94f, t);
                        fragments.Dissolve(Mathf.SmoothStep(0, 1, split));
                        for (int index = 0; index < corners.Length; ++index)
                        {
                            Vector2 a = corners[index];
                            Vector2 b = corners[(index + 1) % corners.Length];
                            Vector2 radial = Vector2.Scale(a + b, halfSize) / 3;
                            Vector2 offset = radial * .7f * split + Vector2.down * (45 * split * split);
                            var twist = Quaternion.Euler(0, 0, ((index * 13) % 25 - 12) * split);
                            fragments.Triangle(center + offset,
                                center + offset + (Vector2)(twist * Vector2.Scale(a, halfSize)),
                                center + offset + (Vector2)(twist * Vector2.Scale(b, halfSize)),
                                Opacity(Color.white, 1 - YakouMotionProfile.OutCubic(split)), Uv(Vector2.zero), Uv(a), Uv(b));
                        }
                        fragments.Draw();
                    }
                }
                float gravePulse = Mathf.InverseLerp(.66f, 1, t);
                trace.Ring(destination, 33 + gravePulse * 45, 3,
                    Opacity(ChainGold, Mathf.Sin(gravePulse * Mathf.PI)), .42f);
                trace.Draw();
                yield return null;
            }
            RemoveMotionVisual(ghost.gameObject);
            RemoveMotionVisual(fragments.gameObject);
            RemoveMotionVisual(trace.gameObject);
        }

        internal IEnumerator FieldNegation(CardView source, MotionPose? sourcePose, CardView target,
            MotionPose? targetPose, int sourceLink, int targetLink)
        {
            var clip = YakouMotionProfile.Get("fieldNegation");
            var overlay = OpenFieldVisual("YakouFieldNegation");
            var paint = OpenAtlas();
            if (!overlay.Bind("Trace", out YakouFieldFxGraphic trace) ||
                !overlay.Bind("SourceTile", out CanvasGroup sourceTile) ||
                !overlay.Bind("TargetTile", out CanvasGroup targetTile) ||
                !overlay.Bind("NegationLabel", out TMP_Text popup) ||
                !overlay.Bind("NegationPopup", out CanvasGroup popupGroup))
            {
                throw new InvalidOperationException("Field negation prefab is incomplete.");
            }
            BindNegationTile(sourceTile, source, sourceLink, !sourcePose.HasValue);
            var targetBadge = BindNegationTile(targetTile, target, targetLink, !targetPose.HasValue);
            overlay.Bind("Stage", out YakouFieldFxGraphic stage);
            popup.text = CardPresentation.Library.Localization.Language switch
            {
                "english" => "NEGATED",
                "japanese" => "無効",
                _ => "무효",
            };
            Vector2 DefaultPoint(float x) => new Vector2(x, -480);
            Vector2 a = sourcePose.HasValue ? (Vector2)_flightRoot.InverseTransformPoint(sourcePose.Value.Position) : DefaultPoint(750);
            Vector2 b = targetPose.HasValue ? (Vector2)_flightRoot.InverseTransformPoint(targetPose.Value.Position) : DefaultPoint(1170);
            bool contacted = false;
            for (float elapsed = 0; elapsed < clip.Duration; elapsed += MotionDelta)
            {
                float t = elapsed / clip.Duration;
                float entry = YakouMotionProfile.OutCubic(Mathf.InverseLerp(0, .20f, t));
                float alpha = entry * (1 - Mathf.InverseLerp(.84f, 1, t));
                float hit = Mathf.InverseLerp(NegationContact, 1, t);
                float kick = Mathf.Sin(hit * 19) * Mathf.Exp(-hit * 7) * 22;
                if (stage != null)
                {
                    stage.Clear();
                    stage.Halo((a + b) * .5f, 440, new Color(.035f, .044f, .073f, .76f * alpha));
                    stage.Draw();
                }
                var from = sourcePose.HasValue ? a : a + (1 - entry) * new Vector2(-36, -12);
                var to = targetPose.HasValue ? b : b + (1 - entry) * new Vector2(36, 12) + Vector2.right * kick;
                PlaceTile(sourceTile, from, Mathf.Lerp(.9f, 1, entry), alpha, 0);
                PlaceTile(targetTile, to, Mathf.Lerp(.9f, 1, entry) * (1 - .07f * Mathf.InverseLerp(.54f, .8f, t)),
                    alpha * (1 - .48f * Mathf.InverseLerp(.60f, .83f, t)), kick * -.18f);
                trace.Clear();
                float charge = Mathf.InverseLerp(.12f, NegationContact, t);
                trace.Ring(from, 30 + 82 * charge, 4, Opacity(ChainGold, alpha * Mathf.Sin(charge * Mathf.PI) * .8f));
                float bolt = Mathf.InverseLerp(.25f, .64f, t);
                var tip = Vector2.Lerp(from, to, Mathf.InverseLerp(0, .72f, bolt));
                var tail = Vector2.Lerp(from, to, Mathf.InverseLerp(.46f, 1, bolt));
                float beam = alpha * Mathf.Sin(Mathf.PI * bolt);
                trace.Line(tail, tip, 2, 25, Opacity(ChainGold, beam));
                trace.Line(Vector2.Lerp(tail, tip, .25f), tip, 1, 9, Opacity(Color.white, beam));
                if (!contacted && t >= NegationContact)
                {
                    contacted = true;
                    ClientAudio.PlaySynchronized(SoundCue.Negate);
                    PlayActionBook(ActionBook.Negation, _flightRoot.TransformPoint(to), .46f,
                        new Vector2(318, 311), ChainRed);
                    if (targetBadge != null)
                    {
                        targetBadge.SetActive(false);
                    }
                }
                paint.Clear();
                float fade = alpha * (1 - Mathf.InverseLerp(.83f, 1, t));
                float cross = YakouMotionProfile.OutCubic(Mathf.InverseLerp(NegationContact, .62f, t));
                if (contacted)
                {
                    float flash = 1 - Mathf.InverseLerp(NegationContact, .65f, t);
                    paint.Stamp((int)FieldStamp.Collision, to, new Vector2(288, 263), 13,
                        Opacity(Color.white, flash * .60f));
                    trace.Halo(to, 205, Opacity(ChainRed, .72f * flash));
                    trace.Halo(to, 105, Opacity(Color.white, .95f * flash));
                    float shock = Mathf.InverseLerp(NegationContact, .95f, t);
                    trace.Ring(to, 30 + shock * 144, 5 * (1 - shock), Opacity(ChainRed, fade * (1 - shock)));
                    for (int sign = -1; sign <= 1; sign += 2)
                    {
                        Vector2 axis = cross * new Vector2(66, 79 * sign);
                        trace.Line(to - axis, to + axis, 19, 19, Opacity(ChainRed, fade));
                        trace.Line(to - axis, to + axis, 6, 6, Opacity(Color.white, fade));
                    }
                    for (int index = 0; index < 24; ++index)
                    {
                        float angle = index * 2.39996f;
                        var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                        Vector2 p = to + direction * shock * (76 + index % 9 * 13);
                        trace.Triangle(p, p - direction * 18, p + Vector2.Perpendicular(direction) * 6,
                            Opacity(index % 3 == 0 ? Color.white : ChainRed, fade * (1 - shock)));
                    }
                }
                trace.Draw();
                float pop = Mathf.InverseLerp(NegationContact, .60f, t);
                ((RectTransform)popupGroup.transform).anchoredPosition = to + Vector2.up * (157 + 12 * pop);
                popupGroup.alpha = pop * fade;
                paint.Draw();
                yield return null;
            }
            RemoveMotionVisual(paint.gameObject);
            RemoveMotionVisual(overlay);
        }

        private static GameObject BindNegationTile(CanvasGroup tile, CardView card, int link, bool visible)
        {
            tile.gameObject.SetActive(visible);
            if (visible && tile.gameObject.Bind("Art", out AspectFillImage art) &&
                tile.gameObject.Bind("CardName", out TMP_Text name) &&
                tile.gameObject.Bind("LinkName", out TMP_Text number))
            {
                CardArtProvider.ApplyYakou(art, card.DefinitionId);
                name.text = CardPresentation.Name(card);
                number.text = "LINK " + link;
                return number.transform.parent.gameObject;
            }
            return null;
        }

        private static void PlaceTile(CanvasGroup group, Vector2 point, float scale, float alpha, float roll)
        {
            var rect = (RectTransform)group.transform;
            rect.anchoredPosition = point;
            rect.localScale = Vector3.one * scale;
            rect.localRotation = Quaternion.Euler(0, 0, roll);
            group.alpha = alpha;
        }
    }
}
