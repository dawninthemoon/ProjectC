using Game.Utils;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectC.Client
{
    // A normalized, stateless visual cue. The existing presentation queue owns time.
    public sealed class BattleVfxCue : MonoBehaviour
    {
        private const int SparkCount = 8;
        private RawImage _core;
        private RawImage _ring;
        private RawImage _flash;
        private readonly RawImage[] _sparks = new RawImage[SparkCount];
        private static readonly Color Spirit = new Color(.28f, 1f, .84f);
        private static readonly Color Gold = new Color(1f, .79f, .39f);

        public void Initialize()
        {
            if (_core != null)
            {
                return;
            }
            if (!this.Bind("Core", out _core) || !this.Bind("Ring", out _ring) || !this.Bind("Flash", out _flash))
            {
                throw new System.InvalidOperationException("Summon VFX requires Core, Ring and Flash RawImages.");
            }
            for (int i = 0; i < SparkCount; ++i)
            {
                if (!this.Bind("Spark" + i, out _sparks[i]))
                {
                    throw new System.InvalidOperationException("Summon VFX is missing Spark" + i);
                }
            }
        }

        public void Sample(Vector3 center, float progress)
        {
            Initialize();
            transform.position = center;
            progress = Mathf.Clamp01(progress);
            _core.rectTransform.anchoredPosition = _flash.rectTransform.anchoredPosition = Vector2.zero;
            _core.rectTransform.localRotation = Quaternion.identity;
            _core.rectTransform.localScale = Vector3.one;
            float gather = Mathf.Clamp01(progress / .4f);
            float burst = Mathf.InverseLerp(.4f, .9f, progress);
            float ring = Mathf.InverseLerp(.18f, .9f, progress);
            Paint(_ring, Spirit, Mathf.Sin(ring * Mathf.PI) * .65f, Mathf.Lerp(35, 320, 1 - (1 - ring) * (1 - ring)));
            _ring.rectTransform.localScale = new Vector3(1, .65f, 1);
            _ring.rectTransform.anchoredPosition = new Vector2(0, -45);
            Paint(_core, Color.Lerp(Spirit, Gold, gather), progress < .4f ? gather * .75f : (1 - burst) * .9f,
                progress < .4f ? Mathf.Lerp(15, 100, gather) : Mathf.Lerp(100, 270, burst));
            float flash = Mathf.InverseLerp(.38f, .76f, progress);
            Paint(_flash, Gold, Mathf.Sin(flash * Mathf.PI) * .85f, Mathf.Lerp(100, 340, flash));
            _flash.rectTransform.localRotation = Quaternion.Euler(0, 0, progress * 35);
            for (int i = 0; i < SparkCount; ++i)
            {
                float angle = (i * Mathf.PI * 2 / SparkCount) + progress * .35f;
                float radius = progress < .4f ? Mathf.Lerp(150, 12, gather * gather) : Mathf.Lerp(12, 165, burst);
                var spark = _sparks[i];
                spark.rectTransform.anchoredPosition = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle) * .75f) * radius;
                Paint(spark, Color.Lerp(Spirit, Gold, gather), progress < .4f ? Mathf.Sin(gather * Mathf.PI * .5f) : (1 - burst) * .7f,
                    progress < .4f ? Mathf.Lerp(6, 14, gather) : Mathf.Lerp(14, 3, burst));
            }
        }

        internal enum Arena
        {
            Landing,
            Manifest,
            Impact,
            Destruction,
            LifeLoss,
            Recovery,
        }

        internal void SampleArena(Vector3 center, float t, Arena kind)
        {
            Initialize();
            transform.position = center;
            var (ink, ringSize, flashStrength, sparks) = kind switch
            {
                Arena.Landing => (new Color(.68f, .78f, 1f), 203f, .28f, 0),
                Arena.Manifest => (new Color(.61f, .82f, 1f), 310f, .54f, 6),
                Arena.Impact => (new Color(.95f, .94f, .78f), 280f, .62f, 4),
                Arena.Destruction => (new Color(.66f, .74f, .85f), 225f, .33f, 6),
                Arena.LifeLoss => (new Color(1f, .45f, .43f), 140f, .19f, 0),
                _ => (new Color(.48f, 1f, .70f), 145f, .20f, 0),
            };
            float falloff = 1 - t;
            float expansion = YakouMotionProfile.OutCubic(t);
            _ring.rectTransform.localScale = new Vector3(1, .63f, 1);
            _ring.rectTransform.anchoredPosition = kind == Arena.Landing ? new Vector2(0, -65) : Vector2.zero;
            Paint(_ring, ink, falloff * .66f, Mathf.Lerp(ringSize * .52f, ringSize, expansion));
            _core.rectTransform.anchoredPosition = _ring.rectTransform.anchoredPosition;
            _core.rectTransform.localScale = Vector3.one;
            _core.rectTransform.localRotation = Quaternion.identity;
            Paint(_core, ink, flashStrength * falloff * falloff * .75f, ringSize * .73f);
            _flash.rectTransform.localRotation = Quaternion.Euler(0, 0, 20 * t);
            _flash.rectTransform.anchoredPosition = _ring.rectTransform.anchoredPosition;
            Paint(_flash, ink, flashStrength * falloff * falloff, ringSize * .88f);
            for (int i = 0; i < SparkCount; ++i)
            {
                float angle = i * (Mathf.PI * 2 / SparkCount) + .35f;
                float radius = ringSize * Mathf.Lerp(.20f, .63f, expansion) * (i % 2 == 0 ? 1 : .8f);
                var spark = _sparks[i];
                spark.rectTransform.anchoredPosition = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle) * .71f) * radius;
                Paint(spark, ink, i < sparks ? falloff * .63f : 0, Mathf.Lerp(11, 3, t));
            }
        }

        internal void SampleLink(Vector3 center, Vector2 direction, float t, bool attack)
        {
            Initialize();
            transform.position = center;
            _ring.color = _flash.color = Color.clear;
            foreach (var spark in _sparks)
            {
                spark.color = Color.clear;
            }
            _core.rectTransform.anchoredPosition = Vector2.zero;
            _core.rectTransform.localScale = Vector3.one;
            _core.rectTransform.localRotation = Quaternion.Euler(0, 0,
                Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg);
            _core.rectTransform.sizeDelta = new Vector2(direction.magnitude, attack ? 18 : 9);
            _core.color = new Color(.62f, .80f, 1f, Mathf.Sin(Mathf.PI * t) * (attack ? .50f : .25f));
        }

        private static void Paint(RawImage image, Color color, float alpha, float size)
        {
            color.a = Mathf.Clamp01(alpha);
            image.color = color;
            image.rectTransform.sizeDelta = Vector2.one * size;
        }
    }
}
