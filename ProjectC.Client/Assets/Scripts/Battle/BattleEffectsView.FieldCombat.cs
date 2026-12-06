using System.Collections;
using UnityEngine;

namespace ProjectC.Client
{
    public sealed partial class BattleEffectsView
    {
        private enum FieldShot
        {
            Summon, SpecialSummon, Manifest, Swing, Clash, Effect, Damage, Heal, Shatter, Ward, StatUp, StatDown,
        }

        private enum CombatTexture
        {
            Vortex, Crescent, Shockfront, Smoke, Spark, Silks, Fissure, SummonGate,
        }

        private const int CombatTextureColumns = 4;
        private const int CombatTextureRows = 2;
        private const float GoldenAngle = 137.50776f;
        private static readonly Color Ice = new Color(.34f, .71f, 1);
        private static readonly Color ElectricBlue = new Color(.28f, .45f, 1);
        private static readonly Color Lilac = new Color(.66f, .51f, 1);
        private static readonly Color Amber = new Color(1, .63f, .21f);
        private static readonly Color Hot = new Color(1, .23f, .17f);
        private static readonly Color Mint = new Color(.42f, 1, .73f);
        private static readonly Color Ash = new Color(.29f, .21f, .36f);
        private static readonly Color WhiteGold = new Color(1, .96f, .79f);
        private Texture2D _fieldCombatAtlas;

        private void PlayFieldShot(FieldShot shot, Vector3 from, Vector3 to, float duration, float contact = 0)
        {
            if (duration > 0)
            {
                StartCoroutine(AnimateFieldShot(shot, from, to, duration, contact, _arenaGeneration));
            }
        }

        private IEnumerator AnimateFieldShot(FieldShot shot, Vector3 from, Vector3 to, float duration,
            float contact, int generation)
        {
            _fieldCombatAtlas ??= Resources.Load<Texture2D>("UI/YakouFieldCombat");
            if (_fieldCombatAtlas == null)
            {
                Debug.LogError("Missing Yakou field combat atlas.", this);
                yield break;
            }
            var layer = OpenFieldVisual("YakouFieldTrace").GetComponent<YakouFieldFxGraphic>();
            layer.UseTexture(_fieldCombatAtlas);
            if (shot is FieldShot.Summon or FieldShot.SpecialSummon)
            {
                layer.gameObject.name = "SummonFieldVfx";
            }
            Vector2 start = _flightRoot.InverseTransformPoint(from);
            Vector2 end = _flightRoot.InverseTransformPoint(to);
            for (float elapsed = 0; elapsed < duration; elapsed += MotionDelta)
            {
                if (generation != _arenaGeneration)
                {
                    yield break;
                }
                layer.Clear();
                PaintFieldShot(layer, shot, start, end, elapsed / duration, contact);
                layer.Draw();
                yield return null;
            }
            if (generation == _arenaGeneration)
            {
                RemoveMotionVisual(layer.gameObject);
            }
        }

        private static void PaintFieldShot(YakouFieldFxGraphic layer, FieldShot shot, Vector2 from, Vector2 at,
            float t, float contact)
        {
            float heading = Mathf.Atan2(at.y - from.y, at.x - from.x) * Mathf.Rad2Deg;
            switch (shot)
            {
                case FieldShot.Swing:
                    PaintSwing(layer, from, at, heading, t);
                    break;
                case FieldShot.Clash:
                    PaintHit(layer, at, heading, t, Amber, WhiteGold, 1.15f);
                    break;
                case FieldShot.Damage:
                    PaintHit(layer, at, -22, t, Hot, WhiteGold, .88f);
                    break;
                case FieldShot.Manifest:
                    PaintManifest(layer, at, t, contact);
                    break;
                case FieldShot.Summon:
                case FieldShot.SpecialSummon:
                    PaintArrival(layer, at, t, contact, shot == FieldShot.SpecialSummon);
                    break;
                case FieldShot.Shatter:
                    PaintShatter(layer, at, t);
                    break;
                case FieldShot.Effect:
                    PaintEffect(layer, from, at, heading, t);
                    break;
                default:
                    PaintAura(layer, at, t, shot);
                    break;
            }
        }

        private static void PaintManifest(YakouFieldFxGraphic layer, Vector2 at, float t, float contact)
        {
            float fold = Rise(0, contact, t);
            float charge = Envelope(0, .22f, contact - .05f, contact + .08f, t);
            float burst = Mathf.InverseLerp(contact, 1, t);
            var core = at + Vector2.down * 15;
            Texture(layer, CombatTexture.Smoke, core + new Vector2(-42, -20), new Vector2(328, 251), -23, ElectricBlue, .59f * charge);
            Texture(layer, CombatTexture.Vortex, core, Vector2.one * (410 - 143 * fold), -46 - 154 * fold, ElectricBlue, .88f * charge);
            Texture(layer, CombatTexture.Vortex, core, Vector2.one * (330 - 136 * fold), 62 - 189 * fold, Ice, .91f * charge);
            Texture(layer, CombatTexture.Silks, core, new Vector2(160, 350) * (.86f + .14f * fold), -14, Lilac, .51f * charge);
            for (int i = 0; i < 15; ++i)
            {
                float angle = i * GoldenAngle - fold * 165;
                Vector2 axis = Direction(angle);
                Vector2 p = core + Vector2.Scale(axis, new Vector2(138, 123)) * (1 - .78f * fold);
                Texture(layer, CombatTexture.Spark, p, new Vector2(24 + i % 4 * 9, 7), angle + 63,
                    i % 4 == 0 ? WhiteGold : Ice, charge * (.58f + .13f * (i % 3)));
            }
            if (t >= contact)
            {
                PaintHit(layer, core, 68, burst, ElectricBlue, Color.white, 1.28f);
                Texture(layer, CombatTexture.Silks, core + Vector2.up * 48 * burst, new Vector2(220, 335), 7,
                    Lilac, .7f * (1 - Rise(0, 1, burst)));
            }
        }

        private static void PaintArrival(YakouFieldFxGraphic layer, Vector2 at, float t, float reveal, bool special)
        {
            float open = Rise(.04f, reveal, t);
            float release = Rise(reveal, 1, t);
            float visibility = Envelope(.02f, .30f, reveal, 1, t);
            float core = Envelope(.10f, reveal - .10f, reveal, .78f, t);
            Color energy = special ? ElectricBlue : Amber;
            Color light = special ? new Color(.74f, .90f, 1) : WhiteGold;
            float diameter = Mathf.Lerp(45, special ? 342 : 297, open) + 56 * release;
            float angle = 34 + open * 39 + release * 22;

            Texture(layer, CombatTexture.Smoke, at, Vector2.one * (diameter * 1.12f), -angle,
                energy, visibility * .62f);
            Texture(layer, CombatTexture.SummonGate, at, new Vector2(diameter, diameter * .94f),
                angle, energy, visibility);
            Texture(layer, special ? CombatTexture.Vortex : CombatTexture.SummonGate, at,
                Vector2.one * (diameter * .85f), -angle, light, visibility * .94f);
            Texture(layer, CombatTexture.Shockfront, at, Vector2.one * (124 + 97 * open), angle,
                light, core);
            Texture(layer, CombatTexture.Shockfront, at, Vector2.one * (160 + 107 * release), -angle,
                Color.white, (1 - release) * Mathf.InverseLerp(reveal - .07f, reveal, t) * .85f);

            for (int i = 0; i < 17; ++i)
            {
                float delay = i % 4 * .035f;
                float life = Mathf.InverseLerp(reveal - .12f + delay, 1, t);
                float a = i * GoldenAngle + 19;
                float r = (.31f + .28f * Rise(0, 1, life)) * diameter * (.88f + i % 3 * .08f);
                var point = at + Direction(a) * r + Vector2.up * (27 * life);
                float fade = Envelope(0, .15f, .35f, 1, life);
                Texture(layer, CombatTexture.Spark, point, new Vector2(18 + i % 4 * 11, 6 + i % 3 * 2),
                    a - 8, i % 3 == 0 ? Color.white : light, fade * .94f);
            }
        }

        private static void PaintSwing(YakouFieldFxGraphic layer, Vector2 from, Vector2 at, float heading, float t)
        {
            float travel = Rise(0, 1, t);
            Vector2 aim = Direction(heading);
            var normal = Vector2.Perpendicular(aim);
            Vector2 point = Vector2.LerpUnclamped(from, at, travel) + normal * (33 * Mathf.Sin(travel * Mathf.PI));
            float intensity = Envelope(0, .22f, .86f, 1, t);
            Texture(layer, CombatTexture.Crescent, point - aim * 34, new Vector2(245, 133), heading - 27, ElectricBlue, intensity);
            Texture(layer, CombatTexture.Crescent, point - aim * 14 - normal * 12, new Vector2(207, 95),
                heading - 20, Color.white, intensity * .86f);
        }

        private static void PaintHit(YakouFieldFxGraphic layer, Vector2 at, float heading, float t,
            Color body, Color core, float scale)
        {
            float expand = Rise(0, .69f, t);
            float pulse = Envelope(0, .07f, .17f, .63f, t);
            Vector2 axis = Direction(heading);
            Texture(layer, CombatTexture.Smoke, at - axis * (32 + 16 * expand),
                new Vector2(250, 172) * (scale * (.58f + .53f * expand)), heading - 28, body, .66f * pulse);
            Texture(layer, CombatTexture.Shockfront, at,
                new Vector2(264, 210) * (scale * (.38f + .77f * expand)), heading + 22, body, .95f * pulse);
            Texture(layer, CombatTexture.Crescent, at + axis * (14 + 35 * expand),
                new Vector2(240, 112) * (scale * (.68f + .45f * expand)), heading - 34, core,
                .89f * (1 - Rise(.15f, .61f, t)));
            Texture(layer, CombatTexture.Shockfront, at, new Vector2(147, 127) * scale, heading - 11,
                core, .92f * (1 - Rise(0, .23f, t)));
            Sparks(layer, at, t, 19, 165 * scale, body, core, heading, 155, false);
        }

        private static void PaintShatter(YakouFieldFxGraphic layer, Vector2 at, float t)
        {
            float open = Rise(0, .87f, t);
            float haze = Envelope(0, .20f, .37f, 1, t);
            Texture(layer, CombatTexture.Smoke, at + new Vector2(-32, -12 - open * 29),
                new Vector2(219, 213) * (.72f + open * .49f), -17, Ash, .73f * haze);
            Texture(layer, CombatTexture.Smoke, at + new Vector2(33, 12 + open * 16),
                new Vector2(207, 180) * (.65f + open * .44f), 21, Lilac, .55f * haze);
            Texture(layer, CombatTexture.Fissure, at, new Vector2(168, 183) * (.80f + open * .31f),
                -26, Ice, .89f * (1 - Rise(0, .42f, t)));
            Sparks(layer, at, t, 18, 159, Lilac, WhiteGold, -54, 170, false);
        }

        private static void PaintEffect(YakouFieldFxGraphic layer, Vector2 from, Vector2 at, float heading, float t)
        {
            bool transfer = (at - from).sqrMagnitude > 49;
            float fly = Rise(.11f, .58f, t);
            float impact = Mathf.InverseLerp(transfer ? .51f : .19f, 1, t);
            if (transfer)
            {
                Vector2 normal = Vector2.Perpendicular(Direction(heading));
                for (int i = 0; i < 3; ++i)
                {
                    float follow = Mathf.Clamp01(fly - i * .10f);
                    var point = Vector2.Lerp(from, at, follow) + normal * ((28 + 9 * i) * Mathf.Sin(follow * Mathf.PI));
                    Texture(layer, CombatTexture.Crescent, point, new Vector2(118 - i * 13, 59 - i * 6),
                        heading - i * 9, i == 0 ? Ice : Lilac, Envelope(.06f, .21f, .48f, .68f, t));
                }
            }
            float flare = transfer && t < .51f ? 0 : Envelope(0, .11f, .29f, 1, impact);
            Texture(layer, CombatTexture.Vortex, at, Vector2.one * (134 + 61 * impact), -32 + impact * 56, Lilac, .78f * flare);
            Texture(layer, CombatTexture.Silks, at + Vector2.up * (25 * impact), new Vector2(120, 184), 15, Ice, .76f * flare);
            Sparks(layer, at, impact, 8, 92, Lilac, Color.white, 90, 145, true);
        }

        private static void PaintAura(YakouFieldFxGraphic layer, Vector2 at, float t, FieldShot shot)
        {
            float travel = Rise(0, 1, t);
            float tintAlpha = Envelope(0, .17f, .48f, 1, t);
            if (shot == FieldShot.Ward)
            {
                Texture(layer, CombatTexture.Vortex, at, new Vector2(239, 201) * (.66f + travel * .42f), -51, Ice, .94f * tintAlpha);
                Texture(layer, CombatTexture.Shockfront, at, new Vector2(183, 149), 16, Color.white, .65f * (1 - Rise(0, .43f, t)));
                return;
            }
            Color tint = shot == FieldShot.Heal ? Mint : shot == FieldShot.StatUp ? Amber : Lilac;
            float direction = shot == FieldShot.StatDown ? -1 : 1;
            Vector2 fall = at + Vector2.up * ((81 * travel - 23) * direction);
            Texture(layer, CombatTexture.Smoke, fall, new Vector2(151, 149), -18, tint, .48f * tintAlpha);
            Texture(layer, CombatTexture.Silks, fall, new Vector2(132, 184), shot == FieldShot.StatDown ? 163 : 13,
                tint, .93f * tintAlpha);
            Texture(layer, CombatTexture.Silks, fall + Vector2.left * 33, new Vector2(103, 151), -25,
                Color.white, .49f * tintAlpha);
            Sparks(layer, at + Vector2.down * 30 * direction, t, 13, 112, tint, WhiteGold, 90 * direction, 65, true);
        }

        private static void Sparks(YakouFieldFxGraphic layer, Vector2 origin, float t, int count, float distance,
            Color tint, Color core, float heading, float spread, bool rising)
        {
            for (int i = 0; i < count; ++i)
            {
                float local = Mathf.InverseLerp((i % 5) * .037f, .77f + (i % 5) * .045f, t);
                float fade = Envelope(0, .09f, .33f, 1, local);
                if (fade <= 0)
                {
                    continue;
                }
                float angle = heading + ((i * GoldenAngle % 360) / 180 - 1) * spread;
                var aim = Direction(angle);
                var point = origin + aim * (Rise(0, 1, local) * distance * (.37f + (i % 7) * .10f));
                point.y += (rising ? 34 : -31) * local * local;
                var dimensions = new Vector2((16 + i % 5 * 7) * (1 - local * .51f), (4 + i % 4 * 2) * (1 - local * .4f));
                Texture(layer, CombatTexture.Spark, point, dimensions, angle, i % 4 == 0 ? core : tint, fade);
            }
        }

        private static void Texture(YakouFieldFxGraphic layer, CombatTexture texture, Vector2 position,
            Vector2 size, float angle, Color color, float alpha)
        {
            if (alpha > .006f)
            {
                layer.Stamp((int)texture, position, size, angle, Opacity(color, alpha),
                    CombatTextureColumns, CombatTextureRows);
            }
        }

        private static float Envelope(float start, float attack, float decay, float end, float value) =>
            Rise(start, attack, value) * (1 - Rise(decay, end, value));

        private static float Rise(float from, float to, float value) =>
            Mathf.SmoothStep(0, 1, Mathf.InverseLerp(from, to, value));

        private static Vector2 Direction(float degrees)
        {
            float radians = degrees * Mathf.Deg2Rad;
            return new Vector2(Mathf.Cos(radians), Mathf.Sin(radians));
        }
    }
}
