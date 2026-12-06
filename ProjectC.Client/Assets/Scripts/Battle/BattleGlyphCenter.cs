using TMPro;
using UnityEngine;

namespace ProjectC.Client
{
    [RequireComponent(typeof(TMP_Text))]
    public sealed class BattleGlyphCenter : MonoBehaviour
    {
        [SerializeField] private Vector2 _inkSize;
        [SerializeField] private bool _leftAligned;
        [SerializeField] private bool _fixedDigits;
        private TMP_Text _label;

        private void OnEnable()
        {
            _label = GetComponent<TMP_Text>();
            _label.OnPreRenderText += Center;
            _label.SetVerticesDirty();
        }

        private void OnDisable()
        {
            _label.OnPreRenderText -= Center;
            _label.SetVerticesDirty();
        }

        private void Center(TMP_TextInfo text)
        {
            Vector2 minimum = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
            Vector2 maximum = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
            for (int i = 0; i < text.characterCount; ++i)
            {
                var character = text.characterInfo[i];
                if (character.isVisible)
                {
                    minimum = Vector2.Min(minimum, character.bottomLeft);
                    maximum = Vector2.Max(maximum, character.topRight);
                }
            }

            if (float.IsInfinity(minimum.x))
            {
                return;
            }

            Vector2 inkCenter = (minimum + maximum) * .5f;
            Vector2 destination = _label.rectTransform.rect.center;
            float scale = 1;
            if (_fixedDigits && TryFixedDigits(text, minimum, maximum, out float fixedScale, out float baseline, out float destinationBaseline))
            {
                Vector2 ink = maximum - minimum;
                var rect = _label.rectTransform.rect;
                inkCenter.y = baseline;
                destination = new Vector2(rect.xMin + 2 + ink.x * fixedScale * .5f, destinationBaseline);
                scale = fixedScale;
            }
            else if (_inkSize.x > 0 && _inkSize.y > 0)
            {
                Vector2 ink = maximum - minimum;
                Vector2 limit = Vector2.Min(_inkSize, _label.rectTransform.rect.size);
                scale = Mathf.Min(limit.x / Mathf.Max(1, ink.x), limit.y / Mathf.Max(1, ink.y));
                if (_leftAligned)
                {
                    destination.x = _label.rectTransform.rect.xMin + ink.x * scale * .5f;
                }
            }
            for (int i = 0; i < text.materialCount; ++i)
            {
                var mesh = text.meshInfo[i];
                for (int vertex = 0; vertex < mesh.vertexCount; ++vertex)
                {
                    mesh.vertices[vertex] = (mesh.vertices[vertex] - (Vector3)inkCenter) * scale + (Vector3)destination;
                    // TMP 3.2 stores the signed SDF scale in UV0.w.
                    mesh.uvs0[vertex].w *= scale;
                }
            }
        }

        private bool TryFixedDigits(TMP_TextInfo text, Vector2 min, Vector2 max,
            out float scale, out float baseline, out float destinationBaseline)
        {
            scale = 1;
            destinationBaseline = 0;
            baseline = 0;
            if (text.characterCount == 0)
            {
                return false;
            }
            for (int i = 0; i < text.characterCount; i++)
            {
                char c = text.characterInfo[i].character;
                if (c < '0' || c > '9')
                {
                    return false;
                }
            }

            // Measure the widest possible pair in the actual assigned typeface.
            // Anchor the baseline to the same extrema for every one- and two-digit value.
            var first = text.characterInfo[0];
            var font = first.fontAsset;
            float left = float.PositiveInfinity;
            float right = float.NegativeInfinity;
            float advance = 0, ascent = 0, descent = 0;
            for (uint c = '0'; c <= '9'; ++c)
            {
                if (!font.characterLookupTable.TryGetValue(c, out var glyph))
                {
                    return false;
                }
                var metric = glyph.glyph.metrics;
                left = Mathf.Min(left, metric.horizontalBearingX);
                right = Mathf.Max(right, metric.horizontalBearingX + metric.width);
                advance = Mathf.Max(advance, metric.horizontalAdvance);
                ascent = Mathf.Max(ascent, metric.horizontalBearingY);
                descent = Mathf.Max(descent, metric.height - metric.horizontalBearingY);
            }
            var rect = _label.rectTransform.rect;
            float width = _inkSize.x > 0 ? Mathf.Min(_inkSize.x, rect.width - 4) : rect.width - 4;
            float height = _inkSize.y > 0 ? Mathf.Min(_inkSize.y, rect.height - 4) : rect.height - 4;
            if (first.scale <= 0 || width <= 0 || height <= 0)
            {
                return false;
            }
            scale = Mathf.Min(width / ((advance + right - left) * first.scale),
                height / ((ascent + descent) * first.scale));
            if (text.characterCount > 2)
            {
                scale = Mathf.Min(scale, width / Mathf.Max(1, max.x - min.x));
            }
            baseline = first.baseLine;
            destinationBaseline = rect.center.y - (ascent - descent) * first.scale * scale * .5f;
            return true;
        }
    }
}
