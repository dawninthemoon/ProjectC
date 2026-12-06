using System;
using System.Collections.Generic;
using Game.Utils;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectC.Client
{
    public sealed class PlayerPanelView : MonoBehaviour
    {
        [Serializable]
        private struct ResourceCrest
        {
            public string ResourceId;
            public Sprite Sprite;
            public Rect VisibleBounds;
        }

        [Serializable]
        private struct ResourceSlot
        {
            public GameObject Root;
            public Image Icon;
            public TMP_Text Amount;
        }

        public TMP_Text Life;

        [SerializeField] private ResourceCrest[] _resourceCrests;
        [SerializeField] private ResourceSlot[] _resourceSlots;
        private bool _bound;
        private TMP_Text _seatLabel;
        private Rect[] _resourceIconBoxes;
        private readonly Dictionary<string, TMP_Text> _resourceAmounts = new Dictionary<string, TMP_Text>(StringComparer.Ordinal);
        private readonly HashSet<string> _warnedResourceIds = new HashSet<string>();

        public void Render(PlayerView player, bool own, bool active, int maxYokai = 0)
        {
            if (!_bound)
            {
                if (!this.Bind("LifeText", out Life))
                {
                    throw new InvalidOperationException("Player panel requires its live health text.");
                }
                BattleText.StyleValue(Life);
                this.Bind("ReferenceSeatLabel", out _seatLabel);
                _bound = true;
            }
            Life.text = player.Life.ToString();
            if (_seatLabel != null)
            {
                _seatLabel.text = own ? "PLAYER" : "ENEMY";
            }
        }

        public void RenderResources(JObject resources, int? legacyKi = null)
        {
            if (_resourceSlots == null || _resourceSlots.Length != 2)
            {
                throw new InvalidOperationException("Player panel requires two authored resource crest slots.");
            }
            if (_resourceIconBoxes == null)
            {
                _resourceIconBoxes = new Rect[_resourceSlots.Length];
                for (int i = 0; i < _resourceSlots.Length; ++i)
                {
                    if (_resourceSlots[i].Icon != null)
                    {
                        var rect = _resourceSlots[i].Icon.rectTransform;
                        _resourceIconBoxes[i] = new Rect(rect.anchoredPosition, rect.sizeDelta);
                    }
                }
            }

            var values = new Dictionary<string, int>(StringComparer.Ordinal);
            if (resources != null)
            {
                foreach (var property in resources.Properties())
                {
                    values.Add(property.Name, (int)property.Value["Current"]);
                }
            }
            else if (legacyKi.HasValue)
            {
                values.Add("Ki", legacyKi.Value);
            }
            var orderedIds = new List<string>();
            if (_resourceCrests != null)
            {
                foreach (var crest in _resourceCrests)
                {
                    if (values.ContainsKey(crest.ResourceId) && !orderedIds.Contains(crest.ResourceId))
                    {
                        orderedIds.Add(crest.ResourceId);
                    }
                }
            }
            var unknownIds = new List<string>();
            foreach (var resourceId in values.Keys)
            {
                if (!orderedIds.Contains(resourceId))
                {
                    unknownIds.Add(resourceId);
                }
            }
            unknownIds.Sort(StringComparer.Ordinal);
            orderedIds.AddRange(unknownIds);
            if (orderedIds.Count > _resourceSlots.Length)
            {
                Debug.LogWarning($"Player panel has {orderedIds.Count} resources but only two crest slots.", this);
            }
            _resourceAmounts.Clear();
            for (int index = 0; index < _resourceSlots.Length; index++)
            {
                var slot = _resourceSlots[index];
                if (slot.Root == null || slot.Icon == null || slot.Amount == null)
                {
                    throw new InvalidOperationException("Player panel resource crest slot has a missing prefab reference.");
                }
                if (index >= orderedIds.Count)
                {
                    slot.Root.SetActive(false);
                    continue;
                }
                string resourceId = orderedIds[index];
                ResourceCrest crest = FindCrest(resourceId);
                Sprite sprite = crest.Sprite;
                if (sprite == null && _warnedResourceIds.Add(resourceId))
                {
                    Debug.LogWarning($"No resource crest sprite is mapped for '{resourceId}'.", this);
                }
                slot.Icon.enabled = sprite != null;
                if (slot.Icon.sprite != sprite)
                {
                    slot.Icon.sprite = sprite;
                    AlignResourceIcon(slot.Icon, _resourceIconBoxes[index], crest);
                }
                string amount = values[resourceId].ToString();
                if (slot.Amount.text != amount)
                {
                    slot.Amount.text = amount;
                }
                slot.Root.SetActive(true);
                if (slot.Amount.GetComponent<LocalizedBattleFont>() is { Role: BattleFontRole.Number })
                {
                    slot.Amount.color = resourceId switch
                    {
                        "Ki" => new Color32(255, 226, 41, 255),
                        "Spirit" => new Color32(193, 138, 255, 255),
                        _ => new Color32(248, 245, 255, 255),
                    };
                }
                _resourceAmounts[resourceId] = slot.Amount;
            }
        }

        internal TMP_Text ResourceAmount(string resourceId)
        {
            return _resourceAmounts.TryGetValue(resourceId, out var amount) ? amount : null;
        }

        private static void AlignResourceIcon(Image image, Rect box, ResourceCrest crest)
        {
            var bounds = crest.VisibleBounds;
            if (crest.Sprite == null || bounds.width <= 0 || bounds.height <= 0)
            {
                return;
            }

            var source = crest.Sprite.rect.size;
            float scale = Mathf.Min(box.width / (source.x * bounds.width), box.height / (source.y * bounds.height));
            var size = source * scale;
            var rect = image.rectTransform;
            rect.sizeDelta = size;
            rect.anchoredPosition = box.position - Vector2.Scale(bounds.center - rect.pivot, size);
        }

        private ResourceCrest FindCrest(string resourceId)
        {
            if (_resourceCrests != null)
            {
                foreach (var crest in _resourceCrests)
                {
                    if (string.Equals(crest.ResourceId, resourceId, StringComparison.Ordinal))
                    {
                        return crest;
                    }
                }
            }
            return default;
        }
    }
}
