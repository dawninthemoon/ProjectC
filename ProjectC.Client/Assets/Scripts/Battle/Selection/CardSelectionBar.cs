using System;
using System.Collections.Generic;
using System.Linq;
using Game.Utils;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectC.Client
{
    public sealed class CardSelectionBar : MonoBehaviour
    {
        private const float CardWidth = 132;
        private const float CardPitch = 134;
        private const float ScrollPadding = 20;
        private const int EdgeFade = 10;
        private RectTransform _content;
        private RectTransform _viewport;
        private RectMask2D _viewportMask;
        private RectTransform _slotTemplate;
        private GameObject _panel;
        private GameObject _guide;
        private TMP_Text _title;
        private TMP_Text _count;
        private Button _confirm;
        private Button _cancel;
        private Button _eye;
        private ScrollRect _scroll;
        private readonly List<CardWidget> _cards = new List<CardWidget>();
        private readonly List<GameObject> _checks = new List<GameObject>();
        private readonly List<TMP_Text> _sources = new List<TMP_Text>();
        private readonly CardSelectionDraft _draft = new CardSelectionDraft();
        private CardSelectionRequest _request;
        private Action<string> _pick;
        private Action<CardView> _inspect;
        private bool _submitting;
        private bool _bound;
        private BattlePrimaryActionOverride _passAction;
        private ModalBlocker.Lease _passModal;
        private bool _hidden;
        private int _selectedCount;
        private string _language;
        private float _lastViewportWidth;
        public CardSelectionDraft Draft => _draft;
        public bool Hidden => _hidden;
        public bool Visible => isActiveAndEnabled && _request != null && !_hidden;
        public ScrollRect Scroll => _scroll;
        public Button ConfirmButton => _confirm;
        public event Action<bool> VisibilityChanged;

        private void BindReferences()
        {
            if (_bound)
            {
                return;
            }
            if (!this.Bind("SelectionContent", out _content) || !this.Bind("SelectionViewport", out _viewport)
                || !this.Bind("SelectionTitle", out _title) || !this.Bind("SelectionCount", out _count)
                || !this.Bind("SelectionConfirm", out _confirm) || !this.Bind("SelectionCancel", out _cancel)
                || !this.Bind("SelectionEye", out _eye) || !this.Bind("SelectionScroll", out _scroll)
                || !this.Bind("SelectionSlotTemplate", out _slotTemplate))
            {
                throw new InvalidOperationException("CardSelectionBar is missing an authored UI binding.");
            }
            _viewportMask = _viewport.GetComponent<RectMask2D>();
            _panel = _scroll.transform.parent.gameObject;
            _guide = _title.transform.parent.gameObject;
            _eye.onClick.AddListener(ToggleVisibility);
            _bound = true;
        }

        public void Show(CardSelectionRequest request, CardWidget cardPrefab, Action<string> pick,
            Action confirm, Action cancel, Action<CardView> inspect, Action pass = null, BattlePresenter presenter = null)
        {
            if (request == null)
            {
                throw new ArgumentNullException(nameof(request));
            }
            BindReferences();
            bool sameRequest = _request != null && (ReferenceEquals(_request, request)
                || !string.IsNullOrEmpty(request.RequestId) && _request.RequestId == request.RequestId);
            float scrollPosition = sameRequest ? _scroll.horizontalNormalizedPosition : 0;
            _draft.Refresh(request);
            if (!sameRequest)
            {
                _draft.Restore(Array.Empty<string>());
                _hidden = false;
            }
            _request = request;
            _selectedCount = _draft.Selected.Count;
            if (cardPrefab == null)
            {
                throw new ArgumentNullException(nameof(cardPrefab));
            }
            _pick = pick;
            _inspect = inspect;
            _submitting = false;
            _passAction?.Dispose();
            _passModal?.Dispose();
            _passModal = null;
            _passAction = request.AllowPass && presenter != null && pass != null
                ? new BattlePrimaryActionOverride(presenter.EndTurn, "ui.selection.pass", () =>
                {
                    if (presenter.Client.Input.CanExecute(GameplayInputAction.ConfirmSelection))
                    {
                        pass();
                    }
                }) : null;
            if (_passAction != null)
            {
                _passModal = presenter.Modal.Acquire(this, null, (RectTransform)transform,
                    (RectTransform)presenter.EndTurn.transform, (RectTransform)presenter.Detail.transform);
                _passModal.BackdropTint = Color.clear;
            }
            _title.text = string.IsNullOrEmpty(request.TitleKey) ? request.Title : BattleText.Get(request.TitleKey, request.TitleArguments);
            _language = CardPresentation.Library.Localization.Language;
            _confirm.GetComponentInChildren<TMP_Text>().text = BattleText.Get("ui.choice.confirm");
            _cancel.GetComponentInChildren<TMP_Text>().text = BattleText.Get("ui.choice.cancel");
            _confirm.onClick.RemoveAllListeners();
            _confirm.onClick.AddListener(() =>
            {
                if (!_submitting && CanConfirm())
                {
                    confirm?.Invoke();
                }
            });
            _cancel.onClick.RemoveAllListeners();
            _cancel.onClick.AddListener(() =>
            {
                if (!_submitting && request.AllowCancel)
                {
                    cancel?.Invoke();
                }
            });
            _cancel.gameObject.SetActive(request.AllowCancel);
            _eye.gameObject.SetActive(request.AllowEye);
            for (int i = 0; i < request.Items.Length; ++i)
            {
                AddItem(request.Items[i], i);
            }
            for (int i = request.Items.Length; i < _cards.Count; ++i)
            {
                _cards[i].transform.parent.gameObject.SetActive(false);
            }
            gameObject.SetActive(true);
            SetVisibility();
            Canvas.ForceUpdateCanvases();
            LayoutCards();
            _scroll.horizontalNormalizedPosition = scrollPosition;
            RefreshSelection();
        }

        private void AddItem(CardSelectionItem item, int index)
        {
            if (index == _cards.Count)
            {
                var rect = Instantiate(_slotTemplate, _content);
                rect.name = "SelectionSlot" + index;
                rect.gameObject.SetActive(true);
                if (!rect.Bind("SelectionCard", out CardWidget widget) ||
                    !rect.Bind("SelectionCheck", out RectTransform check) ||
                    !rect.Bind("SelectionSource", out TMP_Text source))
                {
                    throw new InvalidOperationException("Card selection slot template is incomplete.");
                }
                _cards.Add(widget);
                _checks.Add(check.gameObject);
                _sources.Add(source);
            }
            CardWidget card = _cards[index];
            card.transform.parent.gameObject.SetActive(true);
            card.Bind(item.Card, false, false, false, true);
            card.SetActionPermissions(false, false, false);
            card.Clicked = selected =>
            {
                if (!_submitting && item.Enabled)
                {
                    _pick?.Invoke(item.Key);
                }
            };
            card.Hovered = selected => _inspect?.Invoke(item.Card);
            card.HoverLeft = null;
            card.DragStarted = (selected, pointer) => _scroll.OnBeginDrag(pointer);
            card.DragMoved = (selected, pointer) => _scroll.OnDrag(pointer);
            card.DragEnded = (selected, pointer) => _scroll.OnEndDrag(pointer);
            var opacity = card.GetComponent<CanvasGroup>();
            opacity.alpha = item.Enabled ? 1 : .45f;
            _sources[index].text = SourceText(item);
            _sources[index].transform.parent.gameObject.SetActive(!string.IsNullOrEmpty(_sources[index].text));
        }

        private static string SourceText(CardSelectionItem item)
        {
            if (string.IsNullOrEmpty(item.SourceKey))
            {
                return item.SourceLabel ?? string.Empty;
            }
            string source = BattleText.Get(item.SourceKey);
            return string.IsNullOrEmpty(item.SourceDetailKey) ? source
                : BattleText.Get("ui.selection.source_detail", source, BattleText.Get(item.SourceDetailKey));
        }

        public void RenderPrimaryAction() => _passAction?.Render(_submitting);

        private void OnDisable()
        {
            _passAction?.Dispose();
            _passAction = null;
            _passModal?.Dispose();
            _passModal = null;
            _request = null;
        }

        private void LateUpdate()
        {
            RenderPrimaryAction();
            if (_bound && _request != null && _language != CardPresentation.Library.Localization.Language)
            {
                _language = CardPresentation.Library.Localization.Language;
                _title.text = string.IsNullOrEmpty(_request.TitleKey) ? _request.Title : BattleText.Get(_request.TitleKey, _request.TitleArguments);
                _confirm.GetComponentInChildren<TMP_Text>().text = BattleText.Get("ui.choice.confirm");
                _cancel.GetComponentInChildren<TMP_Text>().text = BattleText.Get("ui.choice.cancel");
                for (int i = 0; i < _request.Items.Length; ++i)
                {
                    var item = _request.Items[i];
                    _sources[i].text = SourceText(item);
                }
                RefreshSelection();
            }
            if (_bound && _request != null && Mathf.Abs(_lastViewportWidth - _viewport.rect.width) > .5f)
            {
                LayoutCards();
            }
        }

        private void LayoutCards()
        {
            _lastViewportWidth = _viewport.rect.width;
            float width = _request.Items.Length == 0 ? 0 : CardWidth + (_request.Items.Length - 1) * CardPitch;
            _content.sizeDelta = new Vector2(Mathf.Max(_viewport.rect.width, width + ScrollPadding * 2), 0);
            float left = width + ScrollPadding * 2 <= _viewport.rect.width
                ? (_viewport.rect.width - width) * .5f : ScrollPadding;
            for (int i = 0; i < _request.Items.Length; ++i)
            {
                ((RectTransform)_cards[i].transform.parent).anchoredPosition = new Vector2(left + i * CardPitch, -2);
            }
            _scroll.horizontal = width + ScrollPadding * 2 > _viewport.rect.width;
            _viewportMask.softness = _scroll.horizontal ? new Vector2Int(EdgeFade, 0) : Vector2Int.zero;
            if (!_scroll.horizontal)
            {
                _content.anchoredPosition = Vector2.zero;
            }
        }

        public void SetSelected(IEnumerable<string> selected)
        {
            var keys = selected.ToArray();
            _draft.Restore(keys);
            _selectedCount = _draft.Selected.Count;
            RefreshSelection();
        }

        private void RefreshSelection()
        {
            for (int i = 0; i < _request.Items.Length; ++i)
            {
                bool selected = _draft.Selected.Contains(_request.Items[i].Key);
                _cards[i].SetSelected(selected);
                _cards[i].SetHint(selected ? TargetHint.Focused : TargetHint.None);
                _checks[i].SetActive(selected);
            }
            _count.text = _request.MinCount == _request.MaxCount
                ? BattleText.Get("ui.selection.count", _selectedCount, _request.MaxCount)
                : BattleText.Get("ui.selection.range", _selectedCount, _request.MinCount, _request.MaxCount);
            _confirm.interactable = !_submitting && CanConfirm();
            var confirmLabel = _confirm.GetComponentInChildren<TMP_Text>();
            var legacyFrame = _confirm.GetComponent<SelectionFrameGraphic>();
            if (_confirm.Bind("BattleBSkin", out Image confirmPlate))
            {
                legacyFrame.color = Color.clear;
                confirmPlate.color = _confirm.interactable ? Color.white : new Color(.61f, .61f, .61f);
                confirmLabel.color = new Color32(17, 16, 25, 255);
            }
            else
            {
                legacyFrame.color = _confirm.interactable
                    ? new Color(.725f, .176f, .192f) : new Color(.329f, .322f, .325f);
                confirmLabel.color = _confirm.interactable
                    ? new Color(1, 1, .97f) : new Color(.773f, .761f, .753f);
            }
            _cancel.interactable = !_submitting && _request.AllowCancel;
        }

        private bool CanConfirm() => _selectedCount >= _request.MinCount && _selectedCount <= _request.MaxCount;

        public void SetSubmitting(bool submitting)
        {
            _submitting = submitting;
            if (_request != null)
            {
                RefreshSelection();
            }
        }

        public void ToggleVisibility()
        {
            _hidden = !_hidden;
            SetVisibility();
        }

        private void SetVisibility()
        {
            _panel.SetActive(!_hidden);
            _guide.SetActive(!_hidden);
            if (!_hidden && _request != null)
            {
                RefreshSelection();
            }
            _eye.GetComponent<SelectionFrameGraphic>().EyeClosed = _hidden;
            _eye.GetComponent<Graphic>().color = _hidden ? new Color32(120, 98, 14, 255) : new Color32(27, 25, 36, 255);
            VisibilityChanged?.Invoke(_hidden);
        }
    }
}
