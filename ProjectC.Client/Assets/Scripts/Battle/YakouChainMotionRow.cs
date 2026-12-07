using TMPro;
using Game.Utils;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectC.Client
{
    public sealed class YakouChainMotionRow : MonoBehaviour
    {
        [SerializeField] private Image _row, _status;
        [SerializeField] private Sprite _normal, _current, _pending, _resolving, _resolved, _negated;
        [SerializeField] private TMP_Text _number, _name, _result, _controller;
        private AspectFillImage _art;
        private bool _own;
        private static readonly Color Ink = new Color32(17, 16, 25, 255);

        private void Awake()
        {
            if (!this.Bind("LinkArt", out _art))
            {
                throw new System.InvalidOperationException("Chain row requires its card thumbnail.");
            }
        }

        internal void Show(int index, CardView card, bool own)
        {
            _own = own;
            _number.text = (index + 1).ToString();
            CardArtProvider.ApplyYakou(_art, card.DefinitionId);
            _name.text = CardPresentation.Name(card);
            SetResult("PendingSelection", false);
        }

        internal void Place(int row, int pageSize)
        {
            gameObject.SetActive(row >= 0 && row < pageSize);
            ((RectTransform)transform).anchoredPosition = new Vector2(1567, -275 - row * 120);
        }

        internal static string OwnerLabel(bool own, string language) => language switch
        {
            "japanese" => own ? "自分" : "相手",
            "english" => own ? "YOU" : "ENEMY",
            _ => own ? "나" : "상대",
        };

        internal void SetResult(string result, bool current)
        {
            bool resolving = current && result == "PendingSelection";
            _row.sprite = resolving ? _current : _normal;
            string language = CardPresentation.Library.Localization.Language;
            var (sprite, korean, japanese, english) = result switch
            {
                "Resolved" => (_resolved, "해결", "解決", "RESOLVED"),
                "Negated" => (_negated, "무효", "無効", "NEGATED"),
                "Fizzled" => (_negated, "불발", "不発", "FIZZLED"),
                _ when resolving => (_resolving, "해결 중", "解決中", "RESOLVING"),
                _ => (_pending, "대기", "待機", "WAITING"),
            };
            _status.sprite = sprite;
            _result.text = language == "japanese" ? japanese : language == "english" ? english : korean;
            _result.color = result is "Negated" or "Fizzled" ? new Color32(163, 0, 68, 255) : Ink;
            _controller.text = OwnerLabel(_own, language);
            _controller.color = _own ? new Color32(8, 121, 186, 255) : new Color32(189, 24, 89, 255);
        }
    }
}
