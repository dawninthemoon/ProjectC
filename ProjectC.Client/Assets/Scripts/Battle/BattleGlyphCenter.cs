using TMPro;
using UnityEngine;

namespace ProjectC.Client
{
    [RequireComponent(typeof(TMP_Text))]
    public sealed class BattleGlyphCenter : MonoBehaviour
    {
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

            Vector3 shift = _label.rectTransform.rect.center - (minimum + maximum) * .5f;
            for (int i = 0; i < text.materialCount; ++i)
            {
                var mesh = text.meshInfo[i];
                for (int vertex = 0; vertex < mesh.vertexCount; ++vertex)
                {
                    mesh.vertices[vertex] += shift;
                }
            }
        }
    }
}
