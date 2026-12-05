using UnityEngine;
using UnityEngine.UI;

namespace ProjectC.Client
{
    public sealed class BattleFieldMesh : BaseMeshEffect
    {
        private BattleFieldSurface _surface;

        public override void ModifyMesh(VertexHelper vertices)
        {
            if (!IsActive())
            {
                return;
            }

            _surface ??= GetComponentInParent<BattleFieldSurface>();
            if (_surface == null)
            {
                return;
            }

            Transform surface = _surface.transform;
            Matrix4x4 toSurface = surface.worldToLocalMatrix * transform.localToWorldMatrix;
            Matrix4x4 toGraphic = toSurface.inverse;
            UIVertex vertex = default;
            for (int i = 0; i < vertices.currentVertCount; ++i)
            {
                vertices.PopulateUIVertex(ref vertex, i);
                Vector3 local = toSurface.MultiplyPoint3x4(vertex.position);
                Vector2 projected = _surface.Project(local);
                vertex.position = toGraphic.MultiplyPoint3x4(new Vector3(projected.x, projected.y, local.z));
                vertices.SetUIVertex(vertex, i);
            }
        }
    }
}
