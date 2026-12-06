using System;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace ProjectC.Client
{
    internal static class YakouMotionProfile
    {
        private const float MillisecondsPerSecond = 1000f;
        private static JObject _clips;

        internal static Clip Get(string id)
        {
            _clips ??= JObject.Parse(Resources.Load<TextAsset>("UI/YakouMotionV2").text);
            return new Clip(_clips[id] ?? throw new ArgumentException("Unknown Yakou motion: " + id));
        }

        internal readonly struct Clip
        {
            internal readonly float Duration, CutIn, Arc, Rotation, Scale, Freeze, Shake, Commit;
            private readonly string _easing;

            internal Clip(JToken data)
            {
                Duration = (float)data["durationMs"] / MillisecondsPerSecond;
                CutIn = (float)data["cutInMs"] / MillisecondsPerSecond;
                Arc = (float)data["transform"]["y"];
                Rotation = (float)data["transform"]["rotationDeg"];
                Scale = (float)data["transform"]["scale"];
                Freeze = (float)data["hitStopMs"] / MillisecondsPerSecond;
                Shake = (float)data["localShakePx"];
                Commit = (float)data["stateCommitMs"] / MillisecondsPerSecond;
                _easing = (string)data["easing"];
            }

            internal float Ease(float value)
            {
                float t = Mathf.Clamp01(value);
                return _easing switch
                {
                    "linear" => t,
                    "inCubic" => t * t * t,
                    "inOutCubic" => t < .5f ? 4 * t * t * t : 1 - Mathf.Pow(-2 * t + 2, 3) / 2,
                    _ => OutCubic(t),
                };
            }
        }

        internal static float OutCubic(float t) => 1 - Mathf.Pow(1 - Mathf.Clamp01(t), 3);
    }
}
