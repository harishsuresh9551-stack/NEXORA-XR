using System;
using Unity.Collections;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace Nexora.Input
{
    /// <summary>
    /// ARCore-safe throttled CPU camera frame bridge reusing AR Foundation's XRCpuImage
    /// via zero-blocking async conversion into a single pre-allocated RGBA32 byte buffer.
    /// Avoids secondary Camera2 hardware conflicts on Android while minimizing CPU & GC churn.
    /// </summary>
    public sealed class ArCameraCpuFrameProvider : MonoBehaviour
    {
        [SerializeField] private ARCameraManager cameraManager;
        [SerializeField] private float maxProcessFps = 20f;
        [SerializeField] private int targetWidth = 256;
        [SerializeField] private int targetHeight = 192;

        private byte[] _rgbaBuffer;
        private double _lastAcquireTime;
        private int _framesSampled;
        private int _rgbaFramesConverted;
        private bool _conversionBusy;
        private float _measuredBridgeFps;
        private double _fpsWindowStart;
        private int _fpsWindowCount;

        public int CpuFramesSampled => _framesSampled;
        public int RgbaFramesConverted => _rgbaFramesConverted;
        public float MeasuredBridgeFps => _measuredBridgeFps;
        public bool IsCameraSubsystemRunning => cameraManager != null && cameraManager.subsystem != null && cameraManager.subsystem.running;

        public event Action<XRCpuImage> FrameAcquired;
        public event Action<byte[], int, int, long> RgbaFrameReady;

        public void BindCameraManager(ARCameraManager camMgr) => cameraManager = camMgr;

        public void SetMaxProcessFps(float fps) => maxProcessFps = Mathf.Clamp(fps, 5f, 30f);

        public void ResetBridgeState()
        {
            _conversionBusy = false;
            _lastAcquireTime = 0.0;
        }

        private void Awake()
        {
            _rgbaBuffer = new byte[targetWidth * targetHeight * 4];
        }

        private void OnEnable()
        {
            if (cameraManager == null) cameraManager = FindAnyObjectByType<ARCameraManager>();
            if (cameraManager != null) cameraManager.frameReceived += OnCameraFrameReceived;
        }

        private void OnDisable()
        {
            if (cameraManager != null) cameraManager.frameReceived -= OnCameraFrameReceived;
            _conversionBusy = false;
        }

        private void OnCameraFrameReceived(ARCameraFrameEventArgs _)
        {
            if ((FrameAcquired == null && RgbaFrameReady == null) || cameraManager == null) return;

            double now = Time.unscaledTimeAsDouble;
            if (now - _lastAcquireTime < (1.0 / Mathf.Max(5f, maxProcessFps))) return;

            if (!cameraManager.TryAcquireLatestCpuImage(out XRCpuImage image)) return;

            using (image)
            {
                _lastAcquireTime = now;
                _framesSampled++;
                FrameAcquired?.Invoke(image);

                if (RgbaFrameReady == null || _conversionBusy || image.width <= 0 || image.height <= 0) return;

                int w = Mathf.Min(targetWidth, image.width);
                int h = Mathf.Min(targetHeight, image.height);
                int needed = w * h * 4;
                if (_rgbaBuffer == null || _rgbaBuffer.Length < needed)
                {
                    _rgbaBuffer = new byte[needed];
                }

                var conversionParams = new XRCpuImage.ConversionParams
                {
                    inputRect = new RectInt(0, 0, image.width, image.height),
                    outputDimensions = new Vector2Int(w, h),
                    outputFormat = TextureFormat.RGBA32,
                    transformation = XRCpuImage.Transformation.None
                };

                _conversionBusy = true;
                long tsMs = (long)(now * 1000.0);
                image.ConvertAsync(conversionParams, (status, convParams, data) =>
                {
                    _conversionBusy = false;
                    if (status != XRCpuImage.AsyncConversionStatus.Ready || !data.IsCreated) return;

                    int count = Mathf.Min(_rgbaBuffer.Length, data.Length);
                    NativeArray<byte>.Copy(data, _rgbaBuffer, count);
                    _rgbaFramesConverted++;

                    double doneTime = Time.unscaledTimeAsDouble;
                    _fpsWindowCount++;
                    if (doneTime - _fpsWindowStart >= 0.5)
                    {
                        _measuredBridgeFps = (float)(_fpsWindowCount / Math.Max(0.05, doneTime - _fpsWindowStart));
                        _fpsWindowStart = doneTime;
                        _fpsWindowCount = 0;
                    }

                    RgbaFrameReady?.Invoke(_rgbaBuffer, convParams.outputDimensions.x, convParams.outputDimensions.y, tsMs);
                });
            }
        }
    }
}
