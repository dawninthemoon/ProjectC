using Game.Utils;
using System.Linq;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace ProjectC.Client
{
    public sealed class CardDetailView : MonoBehaviour, IPointerClickHandler
    {
        // Local prefab units. At its authored scale the cap is about 240 px on the 1080p canvas.
        private const float MaximumPanelHeight = 414f;
        public TMP_Text Title,
            Stats,
            Rules,
            Forms;
        private AspectFillImage _artwork;
        private TMP_Text _type;
        private TMP_Text _artPlaceholder;
        private TMP_Text _attackBadge, _healthBadge;
        private GameObject _statsGroup;
        private RectTransform _viewport, _content, _inset;
        private TMP_Text _effectTag;
        private string _detailLanguage;
        private Vector2 _bodyPosition;
        private const float EffectTagClearance = 45f;
        private const float SpellStatsClearance = 61f;
        private RectTransform _divider;
        private Vector2 _dividerPosition;
        private float _panelHeight, _viewportHeight, _insetHeight, _scrollbarHeight;
        private ScrollRect _scroll;
        bool bound;
        int _shownCardId, _shownDefinitionId;
        KeywordInfo _keyword;

        private CardView _inspection, _effectCard;
        private KeywordInfo _inspectionKeyword;
        private float _inspectionScroll;
        private bool _effectVisible;

        public void Show(CardView card)
        {
            if (_inspection?.Id != card?.Id || _inspection?.DefinitionId != card?.DefinitionId)
            {
                _inspectionKeyword = null;
                _inspectionScroll = 1;
            }
            _inspection = card;
            if (!_effectVisible)
            {
                Render(card);
            }
        }

        internal void ShowEffect(CardView card, bool visible)
        {
            _effectCard = card;
            SetEffectVisible(visible);
        }

        internal void SetEffectVisible(bool visible)
        {
            visible &= _effectCard != null;
            if (visible && !_effectVisible)
            {
                _inspectionKeyword = _keyword;
                _inspectionScroll = _scroll != null ? _scroll.verticalNormalizedPosition : 1;
            }
            bool changed = _effectVisible != visible;
            _effectVisible = visible;
            if (!visible && !changed)
            {
                return;
            }
            Render(visible ? _effectCard : _inspection);
            if (!visible && _inspection != null)
            {
                _keyword = _inspectionKeyword;
                Render(_inspection);
                if (_scroll != null)
                {
                    _scroll.verticalNormalizedPosition = _inspectionScroll;
                }
            }
        }

        internal void ClearEffect()
        {
            SetEffectVisible(false);
            _effectCard = null;
        }

        private void Render(CardView card)
        {
            if (!bound)
            {
                this.Bind("NameText", out Title);
                this.Bind("StatsText", out Stats);
                this.Bind("RulesText", out Rules);
                this.Bind("FormsText", out Forms);
                if (!this.Bind("ArtworkImage", out _artwork) || !this.Bind("CardTypeText", out _type))
                {
                    throw new System.InvalidOperationException("Card inspector requires artwork, placeholder and type.");
                }
                this.Bind("ArtPlaceholderText", out _artPlaceholder);
                if (!this.Bind("InspectorStats", out RectTransform statsGroup)
                    || !statsGroup.Bind("AttackBadgeText", out _attackBadge)
                    || !statsGroup.Bind("HealthBadgeText", out _healthBadge))
                {
                    throw new System.InvalidOperationException("Card inspector requires attack and health badges.");
                }
                _statsGroup = statsGroup.gameObject;
                this.Bind("DetailViewportImage", out _viewport);
                this.Bind("DetailContentImage", out _content);
                this.Bind("ReferenceEffectTagText", out _effectTag);
                if (this.Bind("InspectorDivider", out _divider))
                {
                    _dividerPosition = _divider.anchoredPosition;
                }
                if (_viewport != null)
                {
                    _bodyPosition = _viewport.anchoredPosition;
                }
                if ((_viewport == null) != (_content == null))
                {
                    throw new System.InvalidOperationException("Card inspector requires both detail viewport and content.");
                }
                _scroll = _viewport != null ? _viewport.GetComponent<ScrollRect>() : null;
                if (_scroll != null && this.Bind("InspectorDescriptionInset", out _inset))
                {
                    _panelHeight = ((RectTransform)transform).sizeDelta.y;
                    _viewportHeight = _viewport.sizeDelta.y;
                    _insetHeight = _inset.sizeDelta.y;
                    if (_scroll.verticalScrollbar != null)
                    {
                        _scrollbarHeight = ((RectTransform)_scroll.verticalScrollbar.transform).sizeDelta.y;
                    }
                }
                BattleText.StyleHeading(Title);
                BattleText.StyleValue(_attackBadge);
                BattleText.StyleValue(_healthBadge);
                BattleText.StyleBody(Rules);
                BattleText.StyleBody(Forms);
                BattleText.StyleHud(_type);
                bound = true;
            }
            gameObject.SetActive(card != null);
            if (card == null)
            {
                return;
            }
            string language = CardPresentation.Library.Localization.Language;
            bool cardChanged = _shownCardId != card.Id || _shownDefinitionId != card.DefinitionId;
            bool languageChanged = _detailLanguage != language;
            _detailLanguage = language;
            if (cardChanged)
            {
                _keyword = null;
                _shownCardId = card.Id;
                _shownDefinitionId = card.DefinitionId;
            }
            Title.text = CardPresentation.Name(card);
            if (card.Yakou)
            {
                CardArtProvider.ApplyYakou(_artwork, card.DefinitionId);
            }
            else
            {
                CardArtProvider.Apply(_artwork, card.DefinitionId);
            }
            if (_artPlaceholder != null)
            {
                _artPlaceholder.gameObject.SetActive(_artwork.sprite == null);
            }
            _type.text = BattleText.Get(card.CardType == 1 ? "ui.card.spell" : "ui.card.monster");
            var library = CardPresentation.LibraryFor(card);
            var definition = library.Find(card.DefinitionId);
            if (_effectTag != null)
            {
                bool onSummon = definition?.Data?["Effects"] is JArray effects
                    && effects.Any(effect => (string)effect["Trigger"] == "OnSummoned");
                _effectTag.transform.parent.gameObject.SetActive(onSummon);
                if (onSummon)
                {
                    _effectTag.text = BattleText.Get("ui.battle.reference.on_summon");
                }
                float tag = onSummon ? EffectTagClearance : 0;
                float reclaimedStats = card.CardType == 1 ? SpellStatsClearance : 0;
                if (_divider != null)
                {
                    _divider.anchoredPosition = _dividerPosition + Vector2.up * reclaimedStats;
                }
                _viewport.anchoredPosition = _bodyPosition + Vector2.up * (reclaimedStats - tag * .5f);
                _viewport.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, _viewportHeight + reclaimedStats - tag);
            }
            string costs = card.Yakou || (ClientApp.Instance != null && !string.IsNullOrEmpty(ClientApp.Instance.Network.CatalogProblem))
                ? "" : CardPresentation.Costs(definition);
            if (!string.IsNullOrEmpty(costs))
            {
                _type.text += " / " + costs;
            }
            Stats.gameObject.SetActive(false);
            _statsGroup.SetActive(card.CardType != 1);
            if (card.CardType != 1)
            {
                _attackBadge.text = card.Attack.ToString();
                _healthBadge.text = card.Hp.ToString();
            }
            KeywordLinkView.Render(Rules, CardPresentation.Description(card), library.Localization,
                keyword =>
                {
                    _keyword = keyword;
                    Forms.text = keyword.Name + "\n" + keyword.Description;
                    Forms.gameObject.SetActive(true);
                    RefreshHeight();
                    if (_scroll != null)
                    {
                        _scroll.verticalNormalizedPosition = 0;
                    }
                }, lightBackground: _effectTag != null);
            Forms.text = _keyword == null ? CardPresentation.Manifestations(card)
                : _keyword.Name + "\n" + _keyword.Description;
            Forms.gameObject.SetActive(!string.IsNullOrWhiteSpace(Forms.text));
            if (cardChanged || languageChanged)
            {
                foreach (var label in new[] { Title, Rules, Forms, _type, _effectTag })
                {
                    if (label != null && label.TryGetComponent(out LocalizedBattleFont font))
                    {
                        font.Apply(language);
                    }
                }
            }
            RefreshHeight();
            if (cardChanged && _scroll != null)
            {
                _scroll.verticalNormalizedPosition = 1;
            }
        }

        private void RefreshHeight()
        {
            if (_viewport == null)
            {
                return;
            }
            LayoutRebuilder.ForceRebuildLayoutImmediate(_content);
            if (_inset == null || _scroll == null || _panelHeight >= MaximumPanelHeight)
            {
                return;
            }
            float extra = Mathf.Clamp(LayoutUtility.GetPreferredHeight(_content) - _viewportHeight,
                0, MaximumPanelHeight - _panelHeight);
            ((RectTransform)transform).SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, _panelHeight + extra);
            _viewport.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, _viewportHeight + extra);
            _inset.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, _insetHeight + extra);
            if (_scroll.verticalScrollbar != null)
            {
                ((RectTransform)_scroll.verticalScrollbar.transform).SetSizeWithCurrentAnchors(
                    RectTransform.Axis.Vertical, _scrollbarHeight + extra);
            }
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            // Inspector clicks are UI interaction, not empty-field dismissal.
        }

        public void Place(Vector3 world)
        {
            // Kept for callers compiled against the old inspector API. Prefab fixes its position.
        }
    }
}
