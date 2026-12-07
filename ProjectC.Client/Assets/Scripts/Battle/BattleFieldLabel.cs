using TMPro;
using UnityEngine;

namespace ProjectC.Client
{
    [RequireComponent(typeof(TextMeshProUGUI))]
    public sealed class BattleFieldLabel : MonoBehaviour
    {
        private TMP_Text _label;
        private BattleFieldSurface _surface;

        private void OnEnable()
        {
            _label = GetComponent<TMP_Text>();
            _surface = GetComponentInParent<BattleFieldSurface>();
            _label.OnPreRenderText += Project;
            Refresh();
        }

        private void OnDisable()
        {
            _label.OnPreRenderText -= Project;
        }

        internal void Refresh()
        {
            if (_label != null)
            {
                _label.havePropertiesChanged = true;
                _label.SetVerticesDirty();
            }
        }

        private void Project(TMP_TextInfo info)
        {
            if (_surface == null)
            {
                return;
            }

            var toSurface = _surface.transform.worldToLocalMatrix * transform.localToWorldMatrix;
            var toLabel = toSurface.inverse;
            foreach (var mesh in info.meshInfo)
            {
                for (int i = 0; i < mesh.vertexCount; ++i)
                {
                    Vector3 point = toSurface.MultiplyPoint3x4(mesh.vertices[i]);
                    Vector2 projected = _surface.Project(point);
                    mesh.vertices[i] = toLabel.MultiplyPoint3x4(new Vector3(projected.x, projected.y, point.z));
                }
            }
        }
    }
}
