using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace Nexora.XR
{
    /// <summary>
    /// Lightweight AR plane boundary & translucent mesh visualizer tuned for ordinary mobile GPUs.
    /// </summary>
    [RequireComponent(typeof(ARPlane), typeof(ARPlaneMeshVisualizer), typeof(MeshRenderer))]
    public sealed class ARPlaneVisualizerLite : MonoBehaviour
    {
        [SerializeField] private Color horizontalColor = new Color(0.24f, 0.84f, 1.0f, 0.055f);
        [SerializeField] private Color verticalColor = new Color(0.62f, 0.42f, 1.0f, 0.055f);

        private ARPlane _plane;
        private MeshRenderer _meshRenderer;
        private Material _material;
        private bool _visible = true;

        private void Awake()
        {
            _plane = GetComponent<ARPlane>();
            _meshRenderer = GetComponent<MeshRenderer>();

            if (_meshRenderer != null)
            {
                var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
                if (shader != null)
                {
                    _material = new Material(shader);
                    ConfigureTransparentMaterial(_material);
                    _meshRenderer.sharedMaterial = _material;
                }
            }
        }

        private void OnEnable()
        {
            if (_plane != null)
            {
                _plane.boundaryChanged += OnBoundaryChanged;
            }
            ApplyColor();
        }

        private void OnDisable()
        {
            if (_plane != null)
            {
                _plane.boundaryChanged -= OnBoundaryChanged;
            }
        }

        private void OnDestroy()
        {
            if (_material != null)
            {
                Destroy(_material);
            }
        }

        public void SetVisualizerVisible(bool visible)
        {
            _visible = visible;
            UpdateVisibility();
        }

        private void OnBoundaryChanged(ARPlaneBoundaryChangedEventArgs _)
        {
            ApplyColor();
            UpdateVisibility();
        }

        private void ApplyColor()
        {
            if (_material == null || _plane == null) return;
            Color tint = _plane.alignment.IsVertical() ? verticalColor : horizontalColor;
            if (_plane.subsumedBy != null) tint.a = 0f;
            if (_material.HasProperty("_BaseColor")) _material.SetColor("_BaseColor", tint);
            if (_material.HasProperty("_Color")) _material.SetColor("_Color", tint);
        }

        private void UpdateVisibility()
        {
            if (_meshRenderer == null || _plane == null) return;
            _meshRenderer.enabled = _visible && _plane.subsumedBy == null && _plane.trackingState != TrackingState.None;
        }

        private static void ConfigureTransparentMaterial(Material mat)
        {
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);
            if (mat.HasProperty("_SrcBlend")) mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend")) mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 0);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent - 10;
        }
    }
}
