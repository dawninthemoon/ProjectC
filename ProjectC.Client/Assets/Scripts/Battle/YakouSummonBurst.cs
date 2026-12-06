using System;
using Game.Utils;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectC.Client
{
    public sealed class YakouSummonBurst : MonoBehaviour
    {
        private sealed class Timeline
        {
            public int TravelMs;
            public int EffectMs;
            public int[] FrameStartsMs;
            public int[] AtlasGrid;
            public float EffectSizeCardHeight;
        }

        private const int CoverDivisions = 8;
        private const string ResourcePath = "UI/BattleB/";
        private static Timeline _timeline;
        private RawImage _back;
        private RawImage _front;
        private YakouFieldFxGraphic _cover;
        private Vector2[] _quad;
        private int _currentFrame = -1;

        private static Timeline Spec => _timeline ??= JsonConvert.DeserializeObject<Timeline>(
            Resources.Load<TextAsset>(ResourcePath + "timeline").text);

        internal static float TravelTime => Spec.TravelMs * .001f;
        internal static float EnergyTime => Spec.EffectMs * .001f;

        internal void Initialize(RectTransform flightRoot, CardWidget live, BattleEffectsView.MotionPose pose)
        {
            if (!this.Bind("Back", out _back) || !this.Bind("Front", out _front) || !this.Bind("Cover", out _cover))
            {
                throw new InvalidOperationException("Normal summon requires three authored ink layers.");
            }

            _back.texture = Resources.Load<Texture2D>(ResourcePath + "back_atlas");
            _front.texture = Resources.Load<Texture2D>(ResourcePath + "front_atlas");
            _cover.UseTexture(Resources.Load<Texture2D>(ResourcePath + "cover_atlas"));
            _quad = new Vector2[4];
            var half = pose.Size * .5f;
            Vector2[] corners = pose.FieldQuad ?? new[]
            {
                new Vector2(-half.x, half.y), half, new Vector2(half.x, -half.y), -half,
            };
            for (int i = 0; i < 4; ++i)
            {
                Vector3 offset = Vector3.Scale(corners[i], pose.Scale);
                _quad[i] = flightRoot.InverseTransformPoint(pose.Position + pose.Rotation * offset);
            }

            Vector2 center = (_quad[0] + _quad[1] + _quad[2] + _quad[3]) * .25f;
            float height = ((_quad[0] + _quad[1] - _quad[2] - _quad[3]) * .5f).magnitude;
            Vector2 size = Vector2.one * (height * Spec.EffectSizeCardHeight);
            foreach (var layer in new[] { _back, _front })
            {
                layer.rectTransform.position = flightRoot.TransformPoint(center);
                layer.rectTransform.sizeDelta = size;
            }

            if (live != null)
            {
                // Put the back atlas directly below the real slot card, leaving the field card and its hit target intact.
                int liveOrder = live.transform.GetSiblingIndex();
                _back.transform.SetParent(live.transform.parent, true);
                _back.transform.SetSiblingIndex(liveOrder);
            }
        }

        internal void Sample(float seconds)
        {
            int ms = Mathf.FloorToInt(seconds * 1000);
            int frame = Array.BinarySearch(Spec.FrameStartsMs, ms);
            if (frame < 0)
            {
                frame = Mathf.Max(0, ~frame - 1);
            }
            if (frame == _currentFrame)
            {
                return;
            }
            _currentFrame = frame;
            int columns = Spec.AtlasGrid[0], rows = Spec.AtlasGrid[1];
            var uv = new Rect(frame % columns / (float)columns, 1 - (frame / columns + 1f) / rows,
                1f / columns, 1f / rows);
            _front.uvRect = _back.uvRect = uv;
            _cover.Clear();
            for (int y = 0; y < CoverDivisions; ++y)
            {
                for (int x = 0; x < CoverDivisions; ++x)
                {
                    float u = x / (float)CoverDivisions, v = y / (float)CoverDivisions;
                    float nextU = (x + 1f) / CoverDivisions, nextV = (y + 1f) / CoverDivisions;
                    Vector2 Point(float col, float row) => BattleFieldSurface.ProjectQuad(_quad, col, row);
                    Vector2 Texture(float col, float row) => new Vector2(uv.x + uv.width * col, uv.yMax - uv.height * row);
                    Vector2 a = Point(u, v), b = Point(nextU, v), c = Point(nextU, nextV), d = Point(u, nextV);
                    _cover.Triangle(a, b, c, Color.white, Texture(u, v), Texture(nextU, v), Texture(nextU, nextV));
                    _cover.Triangle(a, c, d, Color.white, Texture(u, v), Texture(nextU, nextV), Texture(u, nextV));
                }
            }
            _cover.Draw();
        }

        private void OnDisable()
        {
            if (_back != null)
            {
                _back.gameObject.SetActive(false);
            }
        }

        private void OnDestroy()
        {
            if (_back != null)
            {
                Destroy(_back.gameObject);
            }
        }
    }
}
