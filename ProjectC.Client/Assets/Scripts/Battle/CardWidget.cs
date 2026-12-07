using System;
using Game.Utils;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Serialization;
using UnityEngine.UI;

namespace ProjectC.Client
{
    public enum TargetHint
    {
        None,
        Unavailable,
        Available,
        Focused,
        Hostile,
    }

    public sealed class CardWidget
        : MonoBehaviour,
            IPointerDownHandler,
            IPointerEnterHandler,
            IPointerExitHandler,
            IPointerClickHandler,
            IBeginDragHandler,
            IDragHandler,
            IEndDragHandler
    {
        [SerializeField] private bool _referenceFieldFace;
        [SerializeField] private Sprite _referenceOutline;
        internal bool ReferenceHandLayout { get; set; }
        internal const float ExpandedHandFocusScale = 1.1f;
        private const float FieldHoverScale = 1.035f;
        public RectTransform Face;
        [FormerlySerializedAs("Frame")]
        public Image FrameImage;
        [FormerlySerializedAs("Art")]
        public Image ArtworkImage;
        [SerializeField] private FieldCardCropProfile _fieldCropProfile;
        [SerializeField] private Sprite _spellFrame;
        private Image _cardFrame;
        private Sprite _monsterFrame, _defaultGlow;
        private TMP_Text _attack;
        private TMP_Text _health;
        private TMP_Text _cost;
        private Image _frameGlow;
        private Color _glowColor;
        private bool _attackAllowed;
        private bool _activationAllowed;
        private bool _playAllowed;
        private bool _hasActionPermissions;
        private bool _dimmed;
        private bool _motionOwnsVisual;
        private Vector2 _facePosition;
        private Vector3 _faceScale;
        public TMP_Text Title;
        public CardView Card
        {
            get; private set;
        }
        public bool Hidden
        {
            get; private set;
        }
        public bool InHand
        {
            get; private set;
        }
        public bool OwnedByLocalPlayer
        {
            get; private set;
        }
        public bool IsSelected
        {
            get; private set;
        }
        public bool IsHovered
        {
            get; private set;
        }
        public bool IsInFlight
        {
            get; private set;
        }
        public bool ExpandedHand
        {
            get; set;
        }
        public Action SortRequested;
        public Vector3 WorldCenter => Face.TransformPoint(Face.rect.center);
        public Action<CardWidget> Clicked,
            Hovered;
        public Action HoverLeft;
        public Action<CardWidget, PointerEventData> DragStarted,
            DragMoved,
            DragEnded;
        CanvasGroup opacity;
        bool bound,
            dragging,
            pointerDragged;
        float pulse;
        TargetHint hint;

        void Awake()
        {
            BindReferences();
        }

        void BindReferences()
        {
            if (bound)
            {
                return;
            }
            if (!this.Bind("FrameImage", out Face))
            {
                throw new InvalidOperationException("Card prefab requires FrameImage");
            }
            FrameImage = Face.GetComponent<Image>();
            Face.Bind("FrameGlowImage", out _frameGlow);
            if (_spellFrame != null)
            {
                if (!Face.Bind("CardFrameImage", out _cardFrame) || _frameGlow == null)
                {
                    throw new InvalidOperationException("Spell frames require the existing card frame and selection glow.");
                }
                _monsterFrame = _cardFrame.sprite;
                _defaultGlow = _frameGlow.sprite;
            }
            if (FrameImage == null || !Face.Bind("ArtworkImage", out ArtworkImage))
            {
                throw new InvalidOperationException("Card prefab requires frame, artwork and name components.");
            }
            // CardBack intentionally has no face text, keeping private card data out of its hierarchy.
            Face.Bind("NameText", out Title);
            Face.Bind("AttackBadgeText", out _attack);
            Face.Bind("HealthBadgeText", out _health);
            Face.Bind("CostBadgeText", out _cost);
            BattleText.StyleHeading(Title);
            BattleText.StyleValue(_attack);
            BattleText.StyleValue(_health);
            BattleText.StyleValue(_cost);
            if (ArtworkImage is not AspectFillImage)
            {
                throw new InvalidOperationException("Card prefab ArtworkImage requires AspectFillImage.");
            }
            _facePosition = Face.anchoredPosition;
            _faceScale = Face.localScale;
            opacity = GetComponent<CanvasGroup>();
            bound = true;
        }

        public void Bind(CardView card, bool hidden, bool chosen, bool target, bool hand, bool ownedByLocalPlayer = false)
        {
            BindReferences();
            Card = hidden ? null : card;
            Hidden = hidden;
            InHand = hand;
            OwnedByLocalPlayer = ownedByLocalPlayer || hand;
            IsSelected = chosen;
            if (!hand)
            {
                CardSelectionMark.Set(this, false);
            }
            hint = target ? TargetHint.Available : TargetHint.None;
            if (!hidden && Title == null)
            {
                throw new InvalidOperationException("Visible card prefab requires NameText.");
            }
            if (Title != null)
            {
                Title.text = hidden ? "" : CardPresentation.Name(card);
            }
            bool visible = card != null && !hidden;
            bool hasStats = visible && card.CardType != 1 && (!ReferenceHandLayout || card.Yakou);
            if (_cardFrame != null)
            {
                bool spell = visible && card.CardType == 1;
                _cardFrame.sprite = spell ? _spellFrame : _monsterFrame;
                _frameGlow.sprite = _referenceOutline != null ? _referenceOutline : spell ? _spellFrame : _defaultGlow;
            }
            if (hasStats && (_attack == null || _health == null))
            {
                throw new InvalidOperationException("Face card prefab requires AttackBadge and HealthBadge text components.");
            }
            if (_attack != null && _health != null)
            {
                _attack.transform.parent.gameObject.SetActive(hasStats);
                _health.transform.parent.gameObject.SetActive(hasStats);
                _attack.text = hasStats ? card.Attack.ToString() : "";
                _health.text = hasStats ? card.Hp.ToString() : "";
            }
            if (_cost != null)
            {
                var costs = visible ? CardPresentation.LibraryFor(card).Find(card.DefinitionId)?.ActivationYokaiCosts : null;
                bool catalogMatches = ClientApp.Instance == null || string.IsNullOrEmpty(ClientApp.Instance.Network.CatalogProblem);
                bool showCountdown = visible && card.Yakou && card.CardType != 1 && card.YakouCountdown >= 0;
                bool showCost = visible && hand && !card.Yakou && catalogMatches && costs != null && costs.Length > 0;
                _cost.gameObject.SetActive(showCost || showCountdown);
                _cost.transform.parent.gameObject.SetActive(showCost || showCountdown);
                _cost.text = showCountdown ? card.YakouCountdown.ToString() : showCost ? string.Join("/", costs) : "";
            }
            // Hidden cards never resolve an artwork resource from a definition ID.
            if (visible && card.Yakou)
            {
                CardArtProvider.ApplyYakou(ArtworkImage, card.DefinitionId);
            }
            else
            {
                CardArtProvider.Apply(ArtworkImage, visible ? card.DefinitionId : 0);
            }
            if (ArtworkImage is AspectFillImage aspectFill)
            {
                if (visible && !hand && _fieldCropProfile != null)
                {
                    _fieldCropProfile.Resolve(card.DefinitionId, out float zoom, out Vector2 offset);
                    aspectFill.SetCrop(zoom, offset);
                }
                else
                {
                    aspectFill.SetCrop(1f, Vector2.zero);
                }
            }
            ArtworkImage.gameObject.SetActive(!hidden);
            if (Title != null)
            {
                Title.gameObject.SetActive(!hidden && card?.Yakou != true && !ReferenceHandLayout
                    && (hand || card?.Yakou == true || _fieldCropProfile == null));
            }
            RenderStatus();
        }

        internal void SetDisplayedStats(int attack, int health, int countdown)
        {
            if (_attack != null && _attack.transform.parent.gameObject.activeSelf)
            {
                _attack.text = attack.ToString();
                _health.text = health.ToString();
            }
            if (_cost != null && _cost.isActiveAndEnabled && countdown >= 0)
            {
                _cost.text = countdown.ToString();
            }
        }

        public void SetActionPermissions(bool attackAllowed, bool activationAllowed, bool playAllowed = false)
        {
            if (_hasActionPermissions && _attackAllowed == attackAllowed
                && _activationAllowed == activationAllowed && _playAllowed == playAllowed)
            {
                return;
            }
            _attackAllowed = attackAllowed;
            _activationAllowed = activationAllowed;
            _playAllowed = playAllowed;
            _hasActionPermissions = true;
            RenderStatus();
        }

        public void SetHint(TargetHint value)
        {
            hint = value;
            RenderStatus();
        }

        public void SetSelected(bool value)
        {
            bool changed = IsSelected != value;
            IsSelected = value;
            RenderStatus();
            if (changed)
            {
                SortRequested?.Invoke();
            }
        }

        public void Dim(bool value)
        {
            _dimmed = value;
            UpdateVisibility();
        }

        internal void SetMotionVisualOwned(bool value)
        {
            _motionOwnsVisual = value;
            UpdateVisibility();
        }

        private void UpdateVisibility()
        {
            if (opacity != null)
            {
                opacity.alpha = _motionOwnsVisual ? 0 : _dimmed ? .28f : 1f;
            }
        }

        public void Pulse()
        {
            pulse = 1;
        }

        void RenderStatus()
        {
            if (!bound)
            {
                return;
            }
            // Server availability and current client input permissions must both allow an action.
            bool hasActivation = Card?.Activations != null
                && Array.Exists(Card.Activations, action => action.CanActivate);
            bool usable = !Hidden && OwnedByLocalPlayer && Card != null
                // Standalone prefab previews retain server DTO availability. Live hands receive explicit coordinator permissions.
                && (InHand ? (!_hasActionPermissions || _playAllowed) && Card.CanSummon
                    || (!_hasActionPermissions || _activationAllowed) && hasActivation
                    : _attackAllowed && Card.CanAttack || _activationAllowed && hasActivation);
            Color stateColor =
                hint == TargetHint.Focused ? new Color(1, .97f, .73f)
                : hint == TargetHint.Available ? new Color(.34f, .75f, 1f)
                : IsSelected ? new Color(1f, .75f, .22f)
                : hint == TargetHint.Unavailable ? new Color(.22f, .25f, .29f)
                : IsHovered ? (usable ? new Color(.25f, 1f, .92f) : new Color(.88f, .9f, .94f))
                : usable ? new Color(.15f, .91f, .86f)
                : new Color(.28f, .36f, .43f);
            if (Card?.Yakou == true)
            {
                stateColor = IsSelected || hint == TargetHint.Focused ? new Color(1, .72f, .36f)
                    : hint == TargetHint.Hostile ? new Color(1, .43f, .34f)
                    : IsHovered ? new Color(1, .96f, .84f)
                    : new Color(.96f, .83f, .62f);
            }
            if (_frameGlow != null)
            {
                _glowColor = stateColor;
                bool emphasized = !Hidden && !IsInFlight && (hint != TargetHint.Unavailable || IsSelected);
                _glowColor.a = !emphasized ? 0 : hint == TargetHint.Focused ? 1
                    : IsSelected ? 1 : hint == TargetHint.Hostile ? .88f : hint == TargetHint.Available ? .98f
                    : IsHovered ? (usable ? 1 : .55f) : usable ? .9f : 0;
                ApplyFrameGlow();
            }
        }

        private void ApplyFrameGlow()
        {
            if (_frameGlow == null)
            {
                return;
            }
            var color = _glowColor;
            if (!Hidden && !IsInFlight && pulse > color.a)
            {
                color = new Color(1f, .82f, .38f, pulse);
            }
            _frameGlow.color = color;
        }

        void Update()
        {
            if (!bound || IsInFlight || (dragging && !InHand))
            {
                return;
            }
            if (_referenceFieldFace)
            {
                if (pulse > 0)
                {
                    pulse = Mathf.MoveTowards(pulse, 0, Time.unscaledDeltaTime * 3);
                    ApplyFrameGlow();
                }
                return;
            }
            float lift = ReferenceHandLayout ? 0
                : IsHovered && !dragging ? (InHand ? (ExpandedHand || IsSelected ? 12 : 0) : 8)
                : IsSelected ? 12
                : 0;
            Face.anchoredPosition = Vector2.Lerp(
                Face.anchoredPosition,
                _facePosition + new Vector2(0, lift),
                1 - Mathf.Exp(-Time.unscaledDeltaTime * 22)
            );
            if (pulse > 0)
            {
                pulse = Mathf.MoveTowards(pulse, 0, Time.unscaledDeltaTime * 3);
                ApplyFrameGlow();
            }
            // Scale the face relative to its layout slot. An absolute display scale
            // would shrink a focused card whenever the expanded hand grows larger.
            float focusScale = InHand ? (ExpandedHand ? ExpandedHandFocusScale : 1) : FieldHoverScale;
            bool focused = !dragging && (IsHovered || (InHand && ExpandedHand && IsSelected));
            float scale = (focused ? focusScale : 1) + pulse * .08f;
            Face.localScale = Vector3.Lerp(
                Face.localScale,
                _faceScale * scale,
                1 - Mathf.Exp(-Time.unscaledDeltaTime * 22)
            );
        }

        public void OnPointerDown(PointerEventData e)
        {
            pointerDragged = false;
        }

        public void OnPointerEnter(PointerEventData e)
        {
            if (IsInFlight || Hidden || Card == null)
            {
                return;
            }
            if (!IsHovered)
            {
                if (InHand)
                {
                    transform.SetAsLastSibling();
                }
            }
            IsHovered = true;
            RenderStatus();
            Hovered?.Invoke(this);
        }

        public void OnPointerExit(PointerEventData e)
        {
            IsHovered = false;
            RenderStatus();
            if (InHand && !dragging)
            {
                SortRequested?.Invoke();
            }
            HoverLeft?.Invoke();
        }

        public void OnPointerClick(PointerEventData e)
        {
            if (
                !IsInFlight
                && !Hidden
                && Card != null
                && !pointerDragged
                && (e == null || e.button == PointerEventData.InputButton.Left)
            )
            {
                Clicked?.Invoke(this);
            }
            pointerDragged = false;
        }

        public void OnBeginDrag(PointerEventData e)
        {
            if (IsInFlight || Hidden || Card == null || e.button != PointerEventData.InputButton.Left)
            {
                return;
            }
            pointerDragged = dragging = true;
            IsHovered = false;
            RenderStatus();
            HoverLeft?.Invoke();
            DragStarted?.Invoke(this, e);
            dragging = pointerDragged = true;
        }

        public void OnDrag(PointerEventData e)
        {
            if (dragging)
            {
                DragMoved?.Invoke(this, e);
            }
        }

        public void OnEndDrag(PointerEventData e)
        {
            if (dragging)
            {
                dragging = false;
                DragEnded?.Invoke(this, e);
            }
        }

        public void ResetPointer()
        {
            IsHovered = dragging = pointerDragged = false;
            RenderStatus();
            Dim(false);
            SortRequested?.Invoke();
        }

        public void SetInFlight(bool value)
        {
            IsInFlight = value;
            ResetPointer();
            Face.anchoredPosition = _facePosition;
            Face.localScale = _faceScale;
            if (opacity != null)
            {
                opacity.blocksRaycasts = opacity.interactable = !value;
            }
            RenderStatus();
        }

        void OnDisable()
        {
            // Unity forbids sibling changes while a parent hierarchy is being disabled.
            IsHovered = dragging = pointerDragged = false;
            _hasActionPermissions = false;
            _attackAllowed = _activationAllowed = _playAllowed = false;
            _glowColor = Color.clear;
            pulse = 0;
            ApplyFrameGlow();
            Dim(false);
        }
    }
}
