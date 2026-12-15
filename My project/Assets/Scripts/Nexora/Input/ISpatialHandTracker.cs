using UnityEngine;

namespace Nexora.Input
{
    public enum HandChirality
    {
        Unknown,
        Left,
        Right
    }

    public struct HandFrameData
    {
        public bool HasHand;
        public HandChirality Chirality;
        public float Confidence;
        public Vector3 WristWorld;
        public Vector3 IndexTipWorld;
        public Vector3 ThumbTipWorld;
        public Vector3 MiddleKnuckleWorld;
        public Vector3 IndexKnuckleWorld;
        public Vector3 PinkyKnuckleWorld;
        public Vector2 ViewportPointer;
        public double TimestampSeconds;
    }

    /// <summary>
    /// Clean hardware-agnostic hand tracking provider interface.
    /// Note on Android compatibility: ARCore acquires exclusive camera access while active, so a future
    /// MediaPipe/TFLite module should consume throttled ARCameraManager CPU frames or XR Hands subsystem
    /// via this interface without opening a conflicting Camera2 device.
    /// </summary>
    public interface ISpatialHandTracker
    {
        string ProviderName { get; }
        bool IsAvailable { get; }
        bool TryGetLatestHand(out HandFrameData frame);
    }
}
