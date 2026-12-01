using UnityEngine;

namespace ProjectC.Client
{
    [CreateAssetMenu(menuName = "Project C/Battle visual settings")]
    public sealed class BattleVisualSettings : ScriptableObject
    {
        public float HoverDelay = .2f,
            LayoutMove = .22f,
            Rollback = .22f;
        public float TurnFadeIn = .2f,
            TurnHold = .7f,
            TurnFadeOut = .3f;
        public float DrawDuration = .65f,
            PopupDuration = 1.35f,
            DrawerDuration = .25f,
            SettleDuration = .35f;

        [Header("Draw and hand presentation")]
        [SerializeField, Min(.01f)] private float _drawInterval = .16f;
        [SerializeField, Min(0)] private float _drawArcHeight = 120f;
        [SerializeField, Min(.01f)] private float _drawScale = 1.08f;
        [SerializeField] private float _drawRotation = -16f;
        [SerializeField, Min(.01f)] private float _handRepositionDuration = .28f;
        // Retain the old serialized field for asset compatibility; layout now uses mode-specific center spacing.
        [SerializeField, HideInInspector] private float _handSpacing = 22f;
        [SerializeField, Min(0)] private float _handCurve = 24f;
        [SerializeField, Min(0)] private float _handRotation = 7f;
        [SerializeField] private AnimationCurve _animationEase = AnimationCurve.EaseInOut(0, 0, 1, 1);

        public const float DefaultCompactHandScale = .513f;
        public const float DefaultExpandedHandScale = 1.161f;
        public const float DefaultCompactHandSpacing = 133.95f;
        public const float DefaultExpandedHandSpacing = 249.9375f;
        [Header("Hand layout (center spacing in canvas units)")]
        [SerializeField, Min(.01f)] private float _compactHandScale = DefaultCompactHandScale;
        [SerializeField, Min(.01f)] private float _expandedHandScale = DefaultExpandedHandScale;
        [SerializeField, Min(0)] private float _compactHandSpacing = DefaultCompactHandSpacing;
        [SerializeField, Min(0)] private float _expandedHandSpacing = DefaultExpandedHandSpacing;
        public float CompactHandScale => _compactHandScale;
        public float ExpandedHandScale => _expandedHandScale;
        public float CompactHandSpacing => _compactHandSpacing;
        public float ExpandedHandSpacing => _expandedHandSpacing;

        [Header("Summon presentation")]
        [SerializeField, Range(.5f, .8f)] private float _summonDuration = .66f;
        public float SummonDuration => _summonDuration;

        [Header("Yakou battle motion")]
        [Min(.01f)] public float DiscardDuration = .46f;
        [Min(.01f)] public float NecromancyDuration = .57f;
        [Min(.01f)] public float DevourDuration = .38f;
        [Min(.01f)] public float ManifestDuration = .60f;
        [Min(.01f)] public float RaidWindupDuration = .20f;
        [Min(.01f)] public float RaidAdvanceDuration = .27f;
        [Min(.01f)] public float RaidReturnDuration = .35f;
        [Min(.01f)] public float EffectHighlightDuration = .32f;
        [Min(.01f)] public float HealthNumberDuration = .56f;
        [Min(.01f)] public float DestroyDuration = .48f;
        [Min(.01f)] public float CrestHighlightDuration = .24f;

        public float DrawInterval => _drawInterval;
        public float DrawArcHeight => _drawArcHeight;
        public float DrawScale => _drawScale;
        public float DrawRotation => _drawRotation;
        public float HandRepositionDuration => _handRepositionDuration;
        public float HandSpacing => _handSpacing;
        public float HandCurve => _handCurve;
        public float HandRotation => _handRotation;

        public float Ease(float progress)
        {
            progress = Mathf.Clamp01(progress);
            if (progress == 0 || progress == 1)
            {
                return progress;
            }
            return Mathf.Clamp01(_animationEase?.Evaluate(progress) ?? Mathf.SmoothStep(0, 1, progress));
        }
    }
}
