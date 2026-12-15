using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace Nexora.Input
{
    /// <summary>
    /// Optional Android/ARCore-safe CPU camera image acquisition bridge throttled for future
    /// MediaPipe / TFLite hand tracking without opening a conflicting Camera2 hardware stream.
    /// </summary>
    public sealed class ArCameraCpuFrameProvider : MonoBehaviour
    {
        [SerializeField] private ARCameraManager cameraManager;
        [SerializeField] private float maxProcessFps = 24f;

        private double _lastAcquireTime;
        private int _framesSampled;

        public int CpuFramesSampled => _framesSampled;
        public bool IsCameraSubsystemRunning => cameraManager != null && cameraManager.subsystem != null && cameraManager.subsystem.running;

        public event System.Action<XRCpuImage> FrameAcquired;

        public void BindCameraManager(ARCameraManager camMgr) => cameraManager = camMgr;

        private void OnEnable()
        {
            if (cameraManager == null) cameraManager = FindAnyObjectByType<ARCameraManager>();
            if (cameraManager != null) cameraManager.frameReceived += OnCameraFrameReceived;
        }

        private void OnDisable()
        {
            if (cameraManager != null) cameraManager.frameReceived -= OnCameraFrameReceived;
        }

        private void OnCameraFrameReceived(ARCameraFrameEventArgs _)
        {
            if (FrameAcquired == null || cameraManager == null) return;
            double now = Time.unscaledTimeAsDouble;
            if (now - _lastAcquireTime < (1.0 / Mathf.Max(5f, maxProcessFps))) return;

            if (cameraManager.TryAcquireLatestCpuImage(out XRCpuImage image))
            {
                using (image)
                {
                    _lastAcquireTime = now;
                    _framesSampled++;
                    FrameAcquired.Invoke(image);
                }
            }
        }
    }
}
