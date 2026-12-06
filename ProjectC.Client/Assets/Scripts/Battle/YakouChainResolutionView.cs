using System;
using System.Collections;
using System.Collections.Generic;
using Game.Utils;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectC.Client
{
    // The server supplies every link and outcome. This view only plays their public order.
    public sealed class YakouChainResolutionView : MonoBehaviour
    {
        private const int MaximumCards = 8;
        private const float CardPitch = 174f;
        private const float InitialDelay = .2f;
        private const float HighlightDelay = .3f;
        private const float RemovalDelay = .15f;
        private const float FinalDelay = .2f;
        private readonly RectTransform[] _slots = new RectTransform[MaximumCards];
        private readonly CardWidget[] _cards = new CardWidget[MaximumCards];
        private readonly TMP_Text[] _numbers = new TMP_Text[MaximumCards];
        private readonly YakouChainMotionRow[] _rows = new YakouChainMotionRow[MaximumCards];
        private CanvasGroup _group;
        private CanvasRenderer _background;
        private TMP_Text _referenceHeader;
        private TMP_Text _referenceCount;
        private bool _inputWindow;
        private CardDetailView _detail;
        private int _rowCount, _rowStart;
        private TMP_Text _page;
        private Button _previous, _next;
        private const int VisibleRows = 3;

        internal void UseDetail(CardDetailView detail) => _detail = detail;
        private Coroutine _playback;

        internal void SetInputWindow(bool active)
        {
            _inputWindow = active;
            if (gameObject.activeSelf && (_detail != null || _referenceHeader != null))
            {
                _group.alpha = active ? 0 : 1;
                _group.blocksRaycasts = !active && _rowCount > VisibleRows;
                _detail?.SetEffectVisible(!active);
            }
        }

        private void Awake()
        {
            _group = GetComponent<CanvasGroup>();
            _background = GetComponent<CanvasRenderer>();
            for (int index = 0; index < MaximumCards; ++index)
            {
                string suffix = (index + 1).ToString();
                if (!this.Bind("ChainSlot" + suffix, out _slots[index]) ||
                    !_slots[index].Bind("ChainCard" + suffix, out _cards[index]) ||
                    !_slots[index].Bind("ChainNumber" + suffix, out _numbers[index]))
                {
                    throw new InvalidOperationException("Yakou chain resolution prefab is incomplete.");
                }
            }
        }

        public void Play(JArray resolution) => Play(resolution, null, 0, 0);

        internal void Play(JArray resolution, Func<float> delta, int alreadyPresented, int ownSeat)
        {
            Stop();
            if (resolution == null || resolution.Count == 0 || resolution.Count > MaximumCards)
            {
                return;
            }
            gameObject.SetActive(true);
            _playback = StartCoroutine(Animate(resolution, delta, alreadyPresented, ownSeat));
        }

        public void Stop()
        {
            if (_playback != null)
            {
                StopCoroutine(_playback);
                _playback = null;
            }
            foreach (var slot in _slots)
            {
                if (slot != null)
                {
                    slot.gameObject.SetActive(false);
                }
            }
            if (_referenceHeader != null)
            {
                _referenceHeader.transform.parent.gameObject.SetActive(false);
            }
            foreach (var row in _rows)
            {
                if (row != null)
                {
                    row.gameObject.SetActive(false);
                }
            }
            _detail?.ClearEffect();
            _rowCount = 0;
            gameObject.SetActive(false);
        }

        internal void BeginSteps(JArray resolution, int alreadyPresented, int ownSeat)
        {
            Stop();
            if (resolution == null || resolution.Count == 0 || resolution.Count > MaximumCards)
            {
                return;
            }
            gameObject.SetActive(true);
            _group.alpha = _inputWindow ? 0 : 1;
            _group.interactable = _group.blocksRaycasts = false;
            _background.SetAlpha(0);
            ShowReferencePanel(resolution.Count);
            _rowCount = resolution.Count;
            _group.blocksRaycasts = !_inputWindow && _rowCount > VisibleRows;
            for (int order = 0; order < resolution.Count; ++order)
            {
                int index = resolution.Count - order - 1;
                var link = resolution[order];
                if (_rows[index] == null)
                {
                    _rows[index] = Instantiate(Resources.Load<GameObject>("UI/YakouChainMotionRow"), transform)
                        .GetComponent<YakouChainMotionRow>();
                }
                var row = _rows[index];
                row.gameObject.SetActive(true);
                row.Show(index, YakouBattlePresenter.Card(link["Card"]), (int)link["Controller"] == ownSeat);
                if (order < alreadyPresented)
                {
                    row.SetResult((string)link["Result"], false);
                }
            }
            ShowRows(resolution.Count - 1);
        }

        internal void ShowFieldEffect(CardView card)
        {
            gameObject.SetActive(true);
            _group.alpha = _inputWindow ? 0 : 1;
            _group.interactable = _group.blocksRaycasts = false;
            _background.SetAlpha(0);
            ShowStep(-1, card, false);
        }

        internal void ShowStep(int index, CardView card, bool resolving)
        {
            _detail?.ShowEffect(card, !_inputWindow);
            ShowRows(index);
            if (resolving)
            {
                SetStepResult(index, "PendingSelection", true);
            }
        }

        private void ShowRows(int index)
        {
            if (_rowCount == 0)
            {
                return;
            }
            int active = _rowCount - 1 - index;
            SetPage(active);
        }

        private void SetPage(int start)
        {
            _rowStart = Mathf.Clamp(start, 0, Mathf.Max(0, _rowCount - VisibleRows));
            for (int order = 0; order < _rowCount; order++)
            {
                _rows[_rowCount - 1 - order].Place(order - _rowStart, VisibleRows);
            }
            bool pages = _rowCount > VisibleRows;
            _page.gameObject.SetActive(pages);
            _previous.gameObject.SetActive(pages);
            _next.gameObject.SetActive(pages);
            _previous.interactable = _rowStart > 0;
            _next.interactable = _rowStart < _rowCount - VisibleRows;
            _page.text = $"{_rowStart + 1}–{Mathf.Min(_rowStart + VisibleRows, _rowCount)} / {_rowCount}";
        }

        internal void SetStepResult(int index, string result, bool current)
        {
            if (index >= 0 && index < MaximumCards && _rows[index] != null)
            {
                _rows[index].SetResult(result, current);
            }
        }

        private void ShowReferencePanel(int count)
        {
            if (_referenceHeader == null)
            {
                var panel = Instantiate(Resources.Load<GameObject>("UI/YakouChainMotionPanel"), transform);
                if (!panel.Bind("ChainTitle", out _referenceHeader) || !panel.Bind("LinkCount", out _referenceCount)
                    || !panel.Bind("ChainPage", out _page) || !panel.Bind("ChainPrevious", out _previous)
                    || !panel.Bind("ChainNext", out _next))
                {
                    throw new InvalidOperationException("Yakou chain panel requires the title, link count and paging.");
                }
                _previous.onClick.AddListener(() => SetPage(_rowStart - 1));
                _next.onClick.AddListener(() => SetPage(_rowStart + 1));
            }
            var parent = _referenceHeader.transform.parent;
            parent.SetAsFirstSibling();
            parent.gameObject.SetActive(true);
            string locale = CardPresentation.Library.Localization.Language;
            _referenceHeader.text = locale == "japanese" ? "チェーン" : locale == "english" ? "CHAIN" : "체인";
            _referenceCount.text = count + (count == 1 ? " LINK" : " LINKS");
        }

        private static IEnumerator Wait(float seconds, Func<float> delta)
        {
            for (float elapsed = 0; elapsed < seconds; elapsed += delta?.Invoke() ?? Time.unscaledDeltaTime)
            {
                yield return null;
            }
        }

        private IEnumerator Animate(JArray resolution, Func<float> delta, int alreadyPresented, int ownSeat)
        {
            _group.alpha = delta != null && _inputWindow ? 0 : 1;
            _group.interactable = _group.blocksRaycasts = false;
            int count = resolution.Count;
            bool referenceRows = delta != null;
            _background.SetAlpha(referenceRows ? 0 : 1);
            var rowPrefab = referenceRows ? Resources.Load<GameObject>("UI/YakouChainMotionRow") : null;
            if (referenceRows)
            {
                ShowReferencePanel(count);
                _rowCount = count;
            }
            // Resolution is LIFO. Fixed positions retain the activation order.
            for (int index = 0; index < count; ++index)
            {
                var entry = resolution[count - index - 1];
                var card = entry["Card"];
                var view = new CardView
                {
                    Yakou = true,
                    Id = (int)card["Id"],
                    DefinitionId = (int)card["DefinitionId"],
                    CardType = (int)card["CardType"],
                    Attack = (int)card["Attack"],
                    Hp = (int)card["Hp"],
                    MaxHp = (int)card["MaxHp"],
                };
                if (referenceRows)
                {
                    if (_rows[index] == null)
                    {
                        _rows[index] = Instantiate(rowPrefab, transform).GetComponent<YakouChainMotionRow>();
                    }
                    var row = _rows[index];
                    row.gameObject.SetActive(true);
                    row.Show(index, view, (int)entry["Controller"] == ownSeat);
                    if (count - index - 1 < alreadyPresented)
                    {
                        row.SetResult((string)entry["Result"], false);
                    }
                    continue;
                }
                var slot = _slots[index];
                slot.gameObject.SetActive(index < count - alreadyPresented);
                slot.anchoredPosition = new Vector2((index - (count - 1) * .5f) * CardPitch, 0);
                slot.localScale = Vector3.one;
                _cards[index].Bind(view, false, false, false, false);
                _cards[index].SetActionPermissions(false, false, false);
                _numbers[index].text = (index + 1).ToString();
                _numbers[index].gameObject.SetActive(true);
                slot.GetComponent<CanvasGroup>().alpha = 1;
            }
            if (delta == null)
            {
                yield return Wait(InitialDelay, null);
            }
            var clip = YakouMotionProfile.Get("chainLink");
            for (int order = alreadyPresented; order < count; ++order)
            {
                int index = count - order - 1;
                var slot = _slots[index];
                string result = (string)resolution[order]["Result"];
                if (result == "PendingSelection")
                {
                    break;
                }
                if (referenceRows)
                {
                    ShowRows(index);
                    _rows[index].SetResult("PendingSelection", true);
                }
                else
                {
                    slot.localScale = Vector3.one * 1.15f;
                    for (int other = 0; other < index; ++other)
                    {
                        _slots[other].GetComponent<CanvasGroup>().alpha = .55f;
                    }
                }
                yield return Wait(referenceRows ? clip.Commit : HighlightDelay, delta);
                if (referenceRows)
                {
                    _rows[index].SetResult(result, true);
                }
                else if (result == "Negated" || result == "Fizzled")
                {
                    slot.GetComponent<CanvasGroup>().alpha = .3f;
                }
                yield return Wait(referenceRows ? clip.Duration - clip.Commit : RemovalDelay, delta);
                if (referenceRows)
                {
                    _rows[index].SetResult(result, false);
                }
                else
                {
                    slot.gameObject.SetActive(false);
                }
            }
            if (delta == null)
            {
                yield return Wait(FinalDelay, null);
            }
            Stop();
        }
    }
}
