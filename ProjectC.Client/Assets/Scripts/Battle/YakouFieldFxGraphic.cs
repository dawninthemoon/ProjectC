using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectC.Client
{
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class YakouFieldFxGraphic : MaskableGraphic
    {
        private Texture _texture;
        private Material _dissolveMaterial;

        internal void Dissolve(float progress)
        {
            if (_dissolveMaterial == null)
            {
                var shader = Resources.Load<Shader>("UI/YakouFragmentDissolve");
                if (shader == null || !shader.isSupported)
                {
                    return;
                }
                _dissolveMaterial = new Material(shader);
                material = _dissolveMaterial;
            }
            _dissolveMaterial.SetFloat("_Dissolve", progress);
            var rendered = materialForRendering;
            if (rendered != _dissolveMaterial)
            {
                rendered.SetFloat("_Dissolve", progress);
            }
        }

        protected override void OnDestroy()
        {
            if (_dissolveMaterial != null)
            {
                Destroy(_dissolveMaterial);
            }
            base.OnDestroy();
        }
        public override Texture mainTexture => _texture != null ? _texture : base.mainTexture;

        internal void UseTexture(Texture texture)
        {
            _texture = texture;
            SetMaterialDirty();
        }

        private readonly List<UIVertex> _vertices = new List<UIVertex>();

        internal void Clear()
        {
            _vertices.Clear();
        }

        internal void Draw()
        {
            SetVerticesDirty();
        }

        internal void Line(Vector2 a, Vector2 b, float startWidth, float endWidth, Color color)
        {
            Vector2 normal = Vector2.Perpendicular((b - a).normalized) * .5f;
            Triangle(a + normal * startWidth, a - normal * startWidth, b - normal * endWidth, color);
            Triangle(a + normal * startWidth, b - normal * endWidth, b + normal * endWidth, color);
        }

        internal void Triangle(Vector2 a, Vector2 b, Vector2 c, Color color,
            Vector2 uvA = default, Vector2 uvB = default, Vector2 uvC = default)
        {
            var vertex = UIVertex.simpleVert;
            vertex.color = color;
            vertex.position = a;
            vertex.uv0 = uvA;
            _vertices.Add(vertex);
            vertex.position = b;
            vertex.uv0 = uvB;
            _vertices.Add(vertex);
            vertex.position = c;
            vertex.uv0 = uvC;
            _vertices.Add(vertex);
        }

        internal void Ring(Vector2 center, float radius, float width, Color color, float flatten = 1)
        {
            const int Segments = 32;
            Vector2 previous = center + Vector2.right * radius;
            for (int index = 1; index <= Segments; ++index)
            {
                float angle = 2 * Mathf.PI * index / Segments;
                var point = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle) * flatten) * radius;
                Line(previous, point, width, width, color);
                previous = point;
            }
        }

        internal void Stamp(int tile, Vector2 position, Vector2 size, float rotation, Color tint, int columns = 4, int rows = 3)
        {
            const float Padding = .004f;
            int column = tile % columns;
            int row = rows - 1 - tile / columns;
            Vector2 uvMin = new Vector2((float)column / columns + Padding, (float)row / rows + Padding);
            Vector2 uvMax = new Vector2((float)(column + 1) / columns - Padding, (float)(row + 1) / rows - Padding);
            var spin = Quaternion.Euler(0, 0, rotation);
            Vector2 Corner(float x, float y) => position + (Vector2)(spin * new Vector2(x * size.x, y * size.y));
            Vector2 a = Corner(-.5f, -.5f);
            Vector2 b = Corner(-.5f, .5f);
            Vector2 c = Corner(.5f, .5f);
            Vector2 d = Corner(.5f, -.5f);
            var topLeft = new Vector2(uvMin.x, uvMax.y);
            var bottomRight = new Vector2(uvMax.x, uvMin.y);
            Triangle(a, b, c, tint, uvMin, topLeft, uvMax);
            Triangle(a, c, d, tint, uvMin, uvMax, bottomRight);
        }

        internal void Halo(Vector2 position, float radius, Color color)
        {
            const int Segments = 32;
            var center = UIVertex.simpleVert;
            center.position = position;
            center.color = color;
            var edge = center;
            color.a = 0;
            edge.color = color;
            for (int index = 0; index < Segments; ++index)
            {
                float a = 2 * Mathf.PI * index / Segments;
                float b = 2 * Mathf.PI * (index + 1) / Segments;
                _vertices.Add(center);
                edge.position = position + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius;
                _vertices.Add(edge);
                edge.position = position + new Vector2(Mathf.Cos(b), Mathf.Sin(b)) * radius;
                _vertices.Add(edge);
            }
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            for (int index = 0; index < _vertices.Count; index += 3)
            {
                mesh.AddVert(_vertices[index]);
                mesh.AddVert(_vertices[index + 1]);
                mesh.AddVert(_vertices[index + 2]);
                mesh.AddTriangle(index, index + 1, index + 2);
            }
        }
    }
}
