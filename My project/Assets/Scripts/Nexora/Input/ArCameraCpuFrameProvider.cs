using System;
using System.Collections;
using Unity.Collections;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace Nexora.Input
{
    public enum CameraAcquisitionSource
    {
        Disabled = 0,
        ArCoreRearCpu = 1,
        HeadsetRearWebCam = 2,
        DeskFrontWebCam = 3
    }

    /// <summary>
    /// Unified single-stream camera frame bridge feeding both Headset VR Passthrough and MediaPipe Hand Landmarker:
    /// - HeadsetRearWebCam: opens one rear WebCamTexture (1280x720) for zero-copy passthrough rendering AND downsamples
    ///   224x168 top-down RGBA32 frames to MediaPipe without any competing Camera2 stream.
    /// - DeskFrontWebCam: opens the front-facing WebCamTexture for hands-free stand interaction.
    /// - ArCoreRearCpu: consumes AR Foundation XRCpuImage during Handheld AR Mode.
    /// </summary>
    public sealed class ArCameraCpuFrameProvider : MonoBehaviour
    {
        [SerializeField] private ARCameraManager cameraManager;
        [SerializeField] private float maxProcessFps = 24f;
        [SerializeField] private int targetWidth = 224;
        [SerializeField] private int targetHeight = 168;

        private byte[] _rgbaBuffer;
        private Color32[] _webCamPixels;
        private WebCamTexture _webCamTex;
        private Coroutine _startWebCamRoutine;

        private CameraAcquisitionSource _source = CameraAcquisitionSource.ArCoreRearCpu;
        private double _lastAcquireTime;
        private int _framesSampled;
        private int _rgbaFramesConverted;
        private bool _conversionBusy;
        private float _measuredBridgeFps;
        private double _fpsWindowStart;
        private int _fpsWindowCount;

        private bool _requestedCameraUnavailable;
        private int _lastFrameWidth = 224;
        private int _lastFrameHeight = 168;

        public CameraAcquisitionSource ActiveSource => _source;
        public int CpuFramesSampled => _framesSampled;
        public int RgbaFramesConverted => _rgbaFramesConverted;
        public float MeasuredBridgeFps => _measuredBridgeFps;
        public bool IsDeskFrontMode => _source == CameraAcquisitionSource.DeskFrontWebCam;
        public bool IsHeadsetRearMode => _source == CameraAcquisitionSource.HeadsetRearWebCam;
        public bool IsFrontCameraUnavailable => _requestedCameraUnavailable && IsDeskFrontMode;
        public bool IsRearWebCamUnavailable => _requestedCameraUnavailable && IsHeadsetRearMode;
        public WebCamTexture FrontCameraTexture => IsDeskFrontMode ? _webCamTex : null;
        public WebCamTexture RearPassthroughTexture => IsHeadsetRearMode ? _webCamTex : null;
        public WebCamTexture ActiveWebCamTexture => _webCamTex;
        public int CurrentFrameWidth => _lastFrameWidth;
        public int CurrentFrameHeight => _lastFrameHeight;
        public float CurrentFrameAspect => _lastFrameHeight > 0 ? _lastFrameWidth / (float)_lastFrameHeight : (16f / 9f);
        public bool IsCameraSubsystemRunning => (_source == CameraAcquisitionSource.HeadsetRearWebCam || _source == CameraAcquisitionSource.DeskFrontWebCam)
            ? (_webCamTex != null && _webCamTex.isPlaying)
            : (_source == CameraAcquisitionSource.ArCoreRearCpu && cameraManager != null && cameraManager.subsystem != null && cameraManager.subsystem.running);

        public event Action<XRCpuImage> FrameAcquired;
        public event Action<byte[], int, int, long> RgbaFrameReady;
        public event Action<WebCamTexture> FrontCameraTextureChanged;
        public event Action<WebCamTexture> RearPassthroughTextureChanged;

        public void BindCameraManager(ARCameraManager camMgr) => cameraManager = camMgr;

        public void SetMaxProcessFps(float fps) => maxProcessFps = Mathf.Clamp(fps, 5f, 30f);

        public void ResetBridgeState()
        {
            _conversionBusy = false;
            _lastAcquireTime = 0.0;
        }

        public void SetDeskFrontMode(bool enabled)
        {
            SetAcquisitionSource(enabled ? CameraAcquisitionSource.DeskFrontWebCam : CameraAcquisitionSource.ArCoreRearCpu);
        }

        public void SetAcquisitionSource(CameraAcquisitionSource nextSource)
        {
            if (_source == nextSource &&
                ((nextSource != CameraAcquisitionSource.HeadsetRearWebCam && nextSource != CameraAcquisitionSource.DeskFrontWebCam) || _webCamTex != null))
            {
                return;
            }

            StopActiveWebCam();
            _source = nextSource;
            ResetBridgeState();
            _requestedCameraUnavailable = false;

            if (nextSource == CameraAcquisitionSource.HeadsetRearWebCam || nextSource == CameraAcquisitionSource.DeskFrontWebCam)
            {
                if (_startWebCamRoutine != null) StopCoroutine(_startWebCamRoutine);
                _startWebCamRoutine = StartCoroutine(StartWebCamAfterHardwareRelease(nextSource));
            }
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
            StopActiveWebCam();
            _conversionBusy = false;
        }

        private IEnumerator StartWebCamAfterHardwareRelease(CameraAcquisitionSource targetSource)
        {
            // Yield 2 frames so ARCore / previous WebCamTexture releases Camera2 device ownership cleanly
            yield return null;
            yield return null;
            _startWebCamRoutine = null;
            if (_source != targetSource || !isActiveAndEnabled) yield break;

            bool wantFront = targetSource == CameraAcquisitionSource.DeskFrontWebCam;
            var devices = WebCamTexture.devices;
            if (devices == null || devices.Length == 0)
            {
                _requestedCameraUnavailable = true;
                NotifyTextureListeners(null, wantFront);
                yield break;
            }

            string chosenName = null;
            foreach (var d in devices)
            {
                if (d.isFrontFacing == wantFront)
                {
                    chosenName = d.name;
                    break;
                }
            }
            if (string.IsNullOrEmpty(chosenName))
            {
                _requestedCameraUnavailable = true;
                NotifyTextureListeners(null, wantFront);
                yield break;
            }

            _requestedCameraUnavailable = false;
            int reqW = wantFront ? 320 : 1280;
            int reqH = wantFront ? 240 : 720;
            int reqFps = wantFront ? 24 : 30;
            _webCamTex = new WebCamTexture(chosenName, reqW, reqH, reqFps);
            _webCamTex.Play();
            Debug.Log($"[NEXORA Cam] {(wantFront ? "Front Desk" : "Rear Headset")} WebCam started: {chosenName} ({reqW}x{reqH}@{reqFps})");
            NotifyTextureListeners(_webCamTex, wantFront);
        }

        private void StopActiveWebCam()
        {
            if (_startWebCamRoutine != null)
            {
                StopCoroutine(_startWebCamRoutine);
                _startWebCamRoutine = null;
            }
            if (_webCamTex != null)
            {
                bool wasFront = IsDeskFrontMode;
                try { _webCamTex.Stop(); } catch { }
                Destroy(_webCamTex);
                _webCamTex = null;
                NotifyTextureListeners(null, wasFront);
            }
            _requestedCameraUnavailable = false;
        }

        private void NotifyTextureListeners(WebCamTexture tex, bool isFront)
        {
            if (isFront) FrontCameraTextureChanged?.Invoke(tex);
            else RearPassthroughTextureChanged?.Invoke(tex);
        }

        private void Update()
        {
            bool usingWebCam = _source == CameraAcquisitionSource.HeadsetRearWebCam || _source == CameraAcquisitionSource.DeskFrontWebCam;
            if (!usingWebCam || _webCamTex == null || !_webCamTex.isPlaying || !_webCamTex.didUpdateThisFrame) return;
            if (RgbaFrameReady == null) return;

            double now = Time.unscaledTimeAsDouble;
            if (now - _lastAcquireTime < (1.0 / Mathf.Max(5f, maxProcessFps))) return;

            int srcW = _webCamTex.width;
            int srcH = _webCamTex.height;
            if (srcW <= 16 || srcH <= 16) return;

            int pixelCount = srcW * srcH;
            if (_webCamPixels == null || _webCamPixels.Length != pixelCount)
            {
                _webCamPixels = new Color32[pixelCount];
            }
            _webCamTex.GetPixels32(_webCamPixels);

            _lastAcquireTime = now;
            _framesSampled++;

            int rot = ((_webCamTex.videoRotationAngle % 360) + 360) % 360;
            bool swapAxes = rot == 90 || rot == 270;
            int logicalW = swapAxes ? srcH : srcW;
            int logicalH = swapAxes ? srcW : srcH;

            // Downsample cleanly to targetWidth x targetHeight for MediaPipe while keeping full-res WebCamTexture on GPU for passthrough
            int outW = Mathf.Min(targetWidth, logicalW);
            int outH = Mathf.Min(targetHeight, logicalH);

            int needed = outW * outH * 4;
            if (_rgbaBuffer == null || _rgbaBuffer.Length < needed)
            {
                _rgbaBuffer = new byte[needed];
            }

            CopyWebCamRotatedToRgbaTopDown(_webCamPixels, srcW, srcH, _rgbaBuffer, outW, outH, rot, _webCamTex.videoVerticallyMirrored);
            _lastFrameWidth = outW;
            _lastFrameHeight = outH;
            _rgbaFramesConverted++;
            UpdateBridgeFps(now);
            if (_rgbaFramesConverted == 1 || _rgbaFramesConverted == 30)
            {
                Debug.Log($"[NEXORA Cam] {(IsDeskFrontMode ? "DeskFront" : "HeadsetRear")} Frame #{_rgbaFramesConverted}: raw={srcW}x{srcH} infer={outW}x{outH} rot={rot} vMir={_webCamTex.videoVerticallyMirrored} fps={_measuredBridgeFps:F1}");
            }

            RgbaFrameReady?.Invoke(_rgbaBuffer, outW, outH, (long)(now * 1000.0));
        }

        private static void CopyWebCamRotatedToRgbaTopDown(
            Color32[] src, int srcW, int srcH, byte[] dst, int outW, int outH, int rotDeg, bool vertMirrored)
        {
            for (int dy = 0; dy < outH; dy++)
            {
                float ny = dy / (float)Mathf.Max(1, outH - 1);
                for (int dx = 0; dx < outW; dx++)
                {
                    float nx = dx / (float)Mathf.Max(1, outW - 1);
                    float u, v;
                    switch (rotDeg)
                    {
                        case 90:
                            u = 1f - ny;
                            v = nx;
                            break;
                        case 180:
                            u = 1f - nx;
                            v = 1f - ny;
                            break;
                        case 270:
                            u = ny;
                            v = 1f - nx;
                            break;
                        default:
                            u = nx;
                            v = ny;
                            break;
                    }

                    float srcV = vertMirrored ? v : (1f - v);
                    int sx = Mathf.Clamp(Mathf.RoundToInt(u * (srcW - 1)), 0, srcW - 1);
                    int sy = Mathf.Clamp(Mathf.RoundToInt(srcV * (srcH - 1)), 0, srcH - 1);
                    Color32 c = src[sy * srcW + sx];

                    int dOff = (dy * outW + dx) * 4;
                    dst[dOff] = c.r;
                    dst[dOff + 1] = c.g;
                    dst[dOff + 2] = c.b;
                    dst[dOff + 3] = 255;
                }
            }
        }

        private void OnCameraFrameReceived(ARCameraFrameEventArgs _)
        {
            if (_source != CameraAcquisitionSource.ArCoreRearCpu || (FrameAcquired == null && RgbaFrameReady == null) || cameraManager == null) return;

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
                    _lastFrameWidth = convParams.outputDimensions.x;
                    _lastFrameHeight = convParams.outputDimensions.y;
                    _rgbaFramesConverted++;
                    UpdateBridgeFps(Time.unscaledTimeAsDouble);

                    RgbaFrameReady?.Invoke(_rgbaBuffer, _lastFrameWidth, _lastFrameHeight, tsMs);
                });
            }
        }

        private void UpdateBridgeFps(double doneTime)
        {
            _fpsWindowCount++;
            if (doneTime - _fpsWindowStart >= 0.5)
            {
                _measuredBridgeFps = (float)(_fpsWindowCount / Math.Max(0.05, doneTime - _fpsWindowStart));
                _fpsWindowStart = doneTime;
                _fpsWindowCount = 0;
            }
        }
    }
}
