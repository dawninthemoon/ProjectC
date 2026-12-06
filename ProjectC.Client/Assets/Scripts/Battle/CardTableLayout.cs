using System.Collections.Generic;
using UnityEngine;

namespace ProjectC.Client
{
    public sealed class CardTableLayout : MonoBehaviour
    {
        private const float FieldSpacing = 71f;
        private const float HandTransitionDuration = .18f;
        internal const float FocusLift = 42f;
        private const float SlotSelectionClearance = 24f;
        public bool UseReducedSelectionLift { get; set; }
        private const float EdgePadding = 16f;
        private const float MinimumDuration = .01f;
        private const float DefaultHandRotation = 7f;
        private const float FullFanCardCount = 5f;
        public bool Hand, Compact;
        public bool OpponentHand;
        public BattleVisualSettings Settings;
        [SerializeField, Min(0)] private float _fieldSpacing = FieldSpacing;
        [System.Serializable]
        private sealed class FieldSlot
        {
            public Vector2 Center;
            public Vector2[] Corners;
        }

        [SerializeField] private FieldSlot[] _fieldSlots;
        [SerializeField] private bool _referenceFan;
        private const float FanAngle = 5.8f;
        private const float FanRadius = 1650f;
        private const float FanHalfSpan = 332f;
        private const float FanLift = 24f;
        private const float OpponentFanRadius = 900f;
        private const float OpponentHalfSpan = 204f;

        public bool UsesReferenceFan => _referenceFan;

        private List<CardWidget> _cards;
        private IReadOnlyList<int> _slotIndices;
        private int _slotCount;
        private readonly Dictionary<CardWidget, Motion> _motions = new Dictionary<CardWidget, Motion>();
        private readonly List<CardWidget> _retired = new List<CardWidget>();
        public float Spacing { get; private set; }
        public Vector2 CardSize => ((RectTransform)GetComponent<CardZoneView>().CardPrefab.transform).rect.size;

        // Keep the authored aspect ratio and all badges visible as a hand grows.
        // Flights and hover use the same uniform scale as the settled layout.
        public float CardScale
        {
            get
            {
                int count = _slotIndices != null ? _slotCount : _cards?.Count ?? 0;
                if (_referenceFan || (HasFieldProjection && count <= _fieldSlots.Length) || OpponentHand)
                {
                    return 1;
                }
                if (!Hand)
                {
                    if (count < 2)
                    {
                        return 1;
                    }
                    float availableFieldWidth = Mathf.Max(0, ((RectTransform)transform).rect.width - EdgePadding);
                    float desiredWidth = count * CardSize.x + (count - 1) * _fieldSpacing;
                    return Mathf.Min(1, availableFieldWidth / desiredWidth);
                }
                float maximum = Compact
                    ? Settings?.CompactHandScale ?? BattleVisualSettings.DefaultCompactHandScale
                    : Settings?.ExpandedHandScale ?? BattleVisualSettings.DefaultExpandedHandScale;
                if (count < 2)
                {
                    return maximum;
                }
                float available = Mathf.Max(0, ((RectTransform)transform).rect.width - EdgePadding);
                // Let spacing absorb additional cards before reducing their readable size.
                return Mathf.Min(maximum, available / CardSize.x);
            }
        }

        private sealed class Motion
        {
            public Vector2 From, Target;
            public Quaternion FromRotation, Rotation;
            public float Started, FromScale, Scale;
        }

        public void Arrange(List<CardWidget> widgets)
        {
            _cards = widgets;
            _slotIndices = null;
            _slotCount = 0;
            Apply(false);
        }

        public void ArrangeSlots(List<CardWidget> widgets, IReadOnlyList<int> slotIndices, int slotCount)
        {
            if (slotIndices == null || slotIndices.Count != widgets.Count || slotCount < 1)
            {
                throw new System.ArgumentException("Field slot positions must match the rendered cards.");
            }
            _cards = widgets;
            _slotIndices = slotIndices;
            _slotCount = slotCount;
            Apply(false);
        }

        public void Snap()
        {
            Apply(true);
        }

        public void GetSlot(int index, int count, out Vector2 position, out Quaternion rotation)
        {
            if (_referenceFan)
            {
                float radius = OpponentHand ? OpponentFanRadius : FanRadius;
                float maximumSpan = OpponentHand ? OpponentHalfSpan : FanHalfSpan;
                float span = Mathf.Min(maximumSpan,
                    Mathf.Max(0, (((RectTransform)transform).rect.width - CardSize.x - EdgePadding) * .5f));
                float maximumAngle = Mathf.Asin(Mathf.Clamp01(span / radius)) * Mathf.Rad2Deg;
                float mid = (count - 1) * .5f;
                float step = count > 1 ? Mathf.Min(FanAngle, maximumAngle / mid) : 0;
                float theta = (index - mid) * step;
                float radiansAtSlot = theta * Mathf.Deg2Rad;
                float rise = radius * (1 - Mathf.Cos(radiansAtSlot));
                position = new Vector2(radius * Mathf.Sin(radiansAtSlot), OpponentHand ? rise : -rise);
                rotation = Quaternion.Euler(0, 0, OpponentHand ? theta : -theta);
                return;
            }
            if (HasFieldProjection && count <= _fieldSlots.Length && index >= 0 && index < count)
            {
                position = _fieldSlots[FieldIndex(index, count)].Center;
                rotation = Quaternion.identity;
                return;
            }

            float angle = Hand
                ? (Settings?.HandRotation ?? DefaultHandRotation) * Mathf.Clamp01((count - 1) / (FullFanCardCount - 1))
                : 0;
            float radians = angle * Mathf.Deg2Rad;
            float width = (CardSize.x * Mathf.Cos(radians) + CardSize.y * Mathf.Sin(radians)) * CardScale;
            float preferred = OpponentHand ? CardSize.x * 1.02f : !Hand ? width + _fieldSpacing * CardScale : Compact
                ? Settings?.CompactHandSpacing ?? BattleVisualSettings.DefaultCompactHandSpacing
                : Settings?.ExpandedHandSpacing ?? BattleVisualSettings.DefaultExpandedHandSpacing;
            // Dense/narrow hands overlap progressively instead of crossing the available edges.
            float available = Mathf.Max(0, ((RectTransform)transform).rect.width - width - EdgePadding);
            Spacing = count < 2 ? 0 : Mathf.Min(preferred, available / (count - 1));
            float offset = index - (count - 1) * .5f;
            float ratio = count > 1 ? offset / ((count - 1) * .5f) : 0;
            position = new Vector2(offset * Spacing, Hand ? -ratio * ratio * (Settings?.HandCurve ?? 24f) : 0);
            rotation = Quaternion.Euler(0, 0, -ratio * angle);
        }

        private bool HasFieldProjection => _fieldSlots != null && _fieldSlots.Length > 0;

        private int FieldIndex(int index, int count) => (_fieldSlots.Length - count) / 2 + index;

        internal void ApplyFieldProjection(Component item, int index, int count)
        {
            if (item.TryGetComponent(out BattleFieldSurface surface))
            {
                surface.SetQuad(FieldProjection(index, count));
            }
        }

        internal Vector2[] FieldProjection(int index, int count)
        {
            return HasFieldProjection && count <= _fieldSlots.Length && index >= 0 && index < count
                ? _fieldSlots[FieldIndex(index, count)].Corners : null;
        }

        private float FocusPositionX(float x)
        {
            float limit = Mathf.Max(0, (((RectTransform)transform).rect.width
                - CardSize.x * CardScale * CardWidget.ExpandedHandFocusScale - EdgePadding) * .5f);
            return Mathf.Clamp(x, -limit, limit);
        }

        public void Place(CardWidget card, int index, int count)
        {
            if (_slotIndices != null && index >= 0 && index < _slotIndices.Count)
            {
                index = _slotIndices[index];
                count = _slotCount;
            }
            var rect = (RectTransform)card.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            rect.sizeDelta = CardSize;
            GetSlot(index, count, out var position, out var rotation);
            if (Hand && (card.IsHovered || (!Compact && card.IsSelected)))
            {
                ApplyFocus(ref position, ref rotation);
            }
            rect.anchoredPosition = position;
            rect.localRotation = rotation;
            rect.localScale = Vector3.one * CardScale;
            ApplyFieldProjection(card, index, count);
            _motions.Remove(card);
        }

        private void ApplyFocus(ref Vector2 position, ref Quaternion rotation)
        {
            if (_referenceFan)
            {
                position += (Vector2)(rotation * Vector3.up) * FanLift;
                return;
            }

            position.y = UseReducedSelectionLift ? FocusLift - SlotSelectionClearance : FocusLift;
            position.x = FocusPositionX(position.x);
            rotation = Quaternion.identity;
        }

        public void SetExpanded(bool expanded)
        {
            if (!Hand)
            {
                return;
            }
            Compact = !expanded;
        }

        private void LateUpdate()
        {
            Apply(false);
        }

        private void Apply(bool snap)
        {
            if (_cards == null)
            {
                return;
            }
            int count = _cards.Count;
            for (int i = 0; i < count; ++i)
            {
                var card = _cards[i];
                if (card == null || !card.gameObject.activeSelf || card.IsInFlight)
                {
                    continue;
                }
                card.ExpandedHand = Hand;
                var rect = (RectTransform)card.transform;
                rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
                rect.sizeDelta = CardSize;
                int positionIndex = _slotIndices != null ? _slotIndices[i] : i;
                int positionCount = _slotIndices != null ? _slotCount : count;
                GetSlot(positionIndex, positionCount, out var target, out var rotation);
                if (Hand && (card.IsHovered || (!Compact && card.IsSelected)))
                {
                    ApplyFocus(ref target, ref rotation);
                }
                ApplyFieldProjection(card, positionIndex, positionCount);
                if (snap)
                {
                    Place(card, i, count);
                    continue;
                }
                if (!_motions.TryGetValue(card, out var motion))
                {
                    motion = new Motion { Target = target, Rotation = rotation,
                        From = rect.anchoredPosition, FromRotation = rect.localRotation,
                        FromScale = rect.localScale.x, Scale = CardScale, Started = Time.unscaledTime };
                    _motions.Add(card, motion);
                }
                if (motion.Target != target || motion.Rotation != rotation || motion.Scale != CardScale)
                {
                    motion.From = rect.anchoredPosition;
                    motion.FromRotation = rect.localRotation;
                    motion.FromScale = rect.localScale.x;
                    motion.Scale = CardScale;
                    motion.Target = target;
                    motion.Rotation = rotation;
                    motion.Started = Time.unscaledTime;
                }
                float duration = Hand ? HandTransitionDuration : Settings?.LayoutMove ?? .22f;
                float progress = Mathf.Clamp01((Time.unscaledTime - motion.Started) / Mathf.Max(MinimumDuration, duration));
                float ease = Settings?.Ease(progress) ?? Mathf.SmoothStep(0, 1, progress);
                rect.anchoredPosition = Vector2.LerpUnclamped(motion.From, target, ease);
                rect.localRotation = Quaternion.SlerpUnclamped(motion.FromRotation, rotation, ease);
                rect.localScale = Vector3.one * Mathf.LerpUnclamped(motion.FromScale, motion.Scale, ease);
            }
            // Recycled widgets must not retain a previous card's motion.
            _retired.Clear();
            foreach (var card in _motions.Keys)
            {
                if (!_cards.Contains(card))
                {
                    _retired.Add(card);
                }
            }
            foreach (var card in _retired)
            {
                _motions.Remove(card);
            }
        }
    }
}
