using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Nexora.Spatial
{
    /// <summary>
    /// Applies a subtle cylindrical VisionOS-style depth curve to UI quads across wide media screens.
    /// Zero extra draw calls; subdivides simple 4-vertex RawImages horizontally inside uGUI Canvas mesh rebuild.
    /// </summary>
    [RequireComponent(typeof(Graphic))]
    public sealed class CurvedPanelEffect : BaseMeshEffect
    {
        [SerializeField] private float curvatureStrength = 0.00016f;
        [SerializeField] private int horizontalSubdivisions = 12;

        private readonly List<UIVertex> _sourceVerts = new List<UIVertex>(64);
        private readonly List<UIVertex> _curvedVerts = new List<UIVertex>(256);
        private float _multiplier = 1.0f;

        protected override void OnEnable()
        {
            base.OnEnable();
            _multiplier = Nexora.Core.NexoraTheme.DefaultCurvatureAmount;
        }

        public void SetCurvatureMultiplier(float mult)
        {
            _multiplier = Mathf.Clamp(mult, 0f, 2.2f);
            if (graphic != null) graphic.SetVerticesDirty();
        }

        public override void ModifyMesh(VertexHelper vh)
        {
            if (!IsActive() || vh.currentVertCount == 0) return;

            _sourceVerts.Clear();
            vh.GetUIVertexStream(_sourceVerts);
            if (_sourceVerts.Count < 4) return;

            float k = curvatureStrength * _multiplier;
            float maxAbsX = 0f;
            for (int i = 0; i < _sourceVerts.Count; i++)
            {
                float ax = Mathf.Abs(_sourceVerts[i].position.x);
                if (ax > maxAbsX) maxAbsX = ax;
            }
            float centerOffset = maxAbsX * maxAbsX * k * 0.45f;

            // Subdivide simple 2-triangle quad (RawImage) into vertical strips so curve is visibly smooth
            if (_sourceVerts.Count == 6 && horizontalSubdivisions > 1)
            {
                float minX = float.MaxValue, maxX = float.MinValue;
                float minY = float.MaxValue, maxY = float.MinValue;
                Vector2 uvMin = Vector2.one * 10f, uvMax = Vector2.one * -10f;
                Color32 color = _sourceVerts[0].color;

                for (int i = 0; i < 6; i++)
                {
                    var p = _sourceVerts[i].position;
                    Vector2 uv = _sourceVerts[i].uv0;
                    if (p.x < minX) minX = p.x;
                    if (p.x > maxX) maxX = p.x;
                    if (p.y < minY) minY = p.y;
                    if (p.y > maxY) maxY = p.y;
                    if (uv.x < uvMin.x) uvMin.x = uv.x;
                    if (uv.x > uvMax.x) uvMax.x = uv.x;
                    if (uv.y < uvMin.y) uvMin.y = uv.y;
                    if (uv.y > uvMax.y) uvMax.y = uv.y;
                }

                _curvedVerts.Clear();
                for (int s = 0; s < horizontalSubdivisions; s++)
                {
                    float t0 = s / (float)horizontalSubdivisions;
                    float t1 = (s + 1) / (float)horizontalSubdivisions;
                    float x0 = Mathf.Lerp(minX, maxX, t0);
                    float x1 = Mathf.Lerp(minX, maxX, t1);
                    float z0 = centerOffset - (x0 * x0) * k;
                    float z1 = centerOffset - (x1 * x1) * k;
                    float u0 = Mathf.Lerp(uvMin.x, uvMax.x, t0);
                    float u1 = Mathf.Lerp(uvMin.x, uvMax.x, t1);

                    UIVertex bl = _sourceVerts[0];
                    bl.position = new Vector3(x0, minY, z0);
                    bl.uv0 = new Vector2(u0, uvMin.y);
                    bl.color = color;

                    UIVertex tl = _sourceVerts[0];
                    tl.position = new Vector3(x0, maxY, z0);
                    tl.uv0 = new Vector2(u0, uvMax.y);
                    tl.color = color;

                    UIVertex tr = _sourceVerts[0];
                    tr.position = new Vector3(x1, maxY, z1);
                    tr.uv0 = new Vector2(u1, uvMax.y);
                    tr.color = color;

                    UIVertex br = _sourceVerts[0];
                    br.position = new Vector3(x1, minY, z1);
                    br.uv0 = new Vector2(u1, uvMin.y);
                    br.color = color;

                    _curvedVerts.Add(bl);
                    _curvedVerts.Add(tl);
                    _curvedVerts.Add(tr);
                    _curvedVerts.Add(tr);
                    _curvedVerts.Add(br);
                    _curvedVerts.Add(bl);
                }

                vh.Clear();
                vh.AddUIVertexTriangleStream(_curvedVerts);
                return;
            }

            // Sliced/composite graphic vertices
            UIVertex v = default;
            int count = vh.currentVertCount;
            for (int i = 0; i < count; i++)
            {
                vh.PopulateUIVertex(ref v, i);
                v.position.z += centerOffset - (v.position.x * v.position.x) * k;
                vh.SetUIVertex(v, i);
            }
        }
    }
}
