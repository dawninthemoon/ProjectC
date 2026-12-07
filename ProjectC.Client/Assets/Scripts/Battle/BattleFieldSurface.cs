using UnityEngine;
using UnityEngine.UI;

namespace ProjectC.Client
{
    [RequireComponent(typeof(RectTransform))]
    public sealed class BattleFieldSurface : MonoBehaviour, ICanvasRaycastFilter
    {
        [SerializeField] private Vector2[] _authoredQuad;
        private Vector2[] _quad;

        private void Awake()
        {
            if (_authoredQuad != null && _authoredQuad.Length == 4)
            {
                SetQuad(_authoredQuad);
            }
        }
        private BattleFieldMesh[] _meshes;
        private BattleFieldLabel[] _labels;

        public void SetQuad(Vector2[] quad)
        {
            if (ReferenceEquals(_quad, quad))
            {
                return;
            }

            _quad = quad;
            _meshes ??= GetComponentsInChildren<BattleFieldMesh>(true);
            foreach (var mesh in _meshes)
            {
                if (mesh.TryGetComponent(out Graphic graphic))
                {
                    graphic.SetVerticesDirty();
                }
            }
            _labels ??= GetComponentsInChildren<BattleFieldLabel>(true);
            foreach (var label in _labels)
            {
                label.Refresh();
            }
        }

        internal Vector2 Project(Vector2 point)
        {
            if (_quad == null)
            {
                return point;
            }

            var rect = ((RectTransform)transform).rect;
            float u = (point.x - rect.xMin) / rect.width;
            float v = (rect.yMax - point.y) / rect.height;
            return ProjectQuad(_quad, u, v);
        }

        internal static Vector2 ProjectQuad(Vector2[] quad, float u, float v)
        {
            Vector2 topLeft = quad[0];
            Vector2 topRight = quad[1];
            Vector2 bottomRight = quad[2];
            Vector2 bottomLeft = quad[3];
            Vector2 right = topRight - bottomRight;
            Vector2 bottom = bottomLeft - bottomRight;
            Vector2 delta = topLeft - topRight + bottomRight - bottomLeft;
            float denominator = Cross(right, bottom);
            float g = Cross(delta, bottom) / denominator;
            float h = Cross(right, delta) / denominator;
            return (topLeft + ((1 + g) * topRight - topLeft) * u +
                ((1 + h) * bottomLeft - topLeft) * v) / (1 + g * u + h * v);
        }

        public bool IsRaycastLocationValid(Vector2 screenPoint, Camera eventCamera)
        {
            if (_quad == null)
            {
                return true;
            }

            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    (RectTransform)transform, screenPoint, eventCamera, out Vector2 local))
            {
                return false;
            }

            for (int i = 0; i < _quad.Length; ++i)
            {
                Vector2 from = _quad[i];
                Vector2 to = _quad[(i + 1) % _quad.Length];
                if (Cross(to - from, local - from) > 0)
                {
                    return false;
                }
            }
            return true;
        }

        private static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;
    }
}
