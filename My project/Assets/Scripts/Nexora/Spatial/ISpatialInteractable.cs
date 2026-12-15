using UnityEngine;

namespace Nexora.Spatial
{
    public enum SpatialInteractionKind
    {
        Move,
        Rotate,
        Resize
    }

    /// <summary>
    /// Extensible spatial manipulation contract shared by touchscreen input and future camera-based hand tracking.
    /// </summary>
    public interface ISpatialInteractable
    {
        string WindowId { get; }
        Transform SpatialTransform { get; }
        bool IsOpen { get; }

        void SetHoverHighlight(bool hovered);
        void BeginSpatialDrag(Ray pointerRay, SpatialInteractionKind kind);
        void UpdateSpatialDrag(Ray pointerRay, SpatialInteractionKind kind);
        void EndSpatialDrag();
        void ApplySpatialScaleDelta(float scaleFactor);
        void ApplySpatialRotationDelta(float yawDegrees, float pitchDegrees = 0f);
        void FocusWindow();
    }
}
