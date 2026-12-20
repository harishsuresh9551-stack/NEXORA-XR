using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;
using Nexora.Core;

namespace Nexora.Input
{
    /// <summary>
    /// Android native MediaPipe Hand Landmarker tracker consuming ArCameraCpuFrameProvider frames.
    /// Tracks both hands (21 landmarks each), measures real inference latency, filters confidence,
    /// handles temporary occlusion cleanly, and exposes simulation injection for Editor tests.
    /// </summary>
    public sealed class MediaPipeAndroidHandTracker : MonoBehaviour, ISpatialHandTracker
    {
        private const string BridgeClassName = "com.harishsaikrishnan.nexora.mediapipe.NexoraHandLandmarkerBridge";
        private const string RelativeModelPath = "Nexora/hand_landmarker.task";
        private const float LossGraceSeconds = 0.20f;

        [SerializeField] private ArCameraCpuFrameProvider frameProvider;
        [SerializeField] private float minConfidence = 0.55f;

        private readonly DualHandFrameData _latestDual = new DualHandFrameData();
        private readonly DualHandFrameData _cachedGraceDual = new DualHandFrameData();
        private readonly DualHandFrameData _scratchSingleHand = new DualHandFrameData();
        private bool _hasInjectedSimulation;
        private double _lastValidDetectionTime;

#if UNITY_ANDROID && !UNITY_EDITOR
        private AndroidJavaObject _bridge;
        private int _lastSeqProcessed = -1;
#endif
        private bool _runtimeInitialized;
        private sbyte[] _sbyteFrameBuffer;
        private string _statusReason = "Initializing";
        private int _lastFrameWidth = 256;
        private int _lastFrameHeight = 192;
        private bool _loggedFirstInference;

        public string ProviderName
        {
            get
            {
                if (_hasInjectedSimulation) return "MediaPipe Hand Landmarker (Simulated)";
                if (_runtimeInitialized) return IsDeskMode
                    ? "MediaPipe Hand Landmarker (Desk Front Cam)"
                    : "MediaPipe Hand Landmarker (Spatial Rear Cam)";
                return Application.isEditor ? "Touchscreen Primary (MediaPipe Android Ready)" : $"Touchscreen Fallback ({_statusReason})";
            }
        }

        public bool IsAvailable => _hasInjectedSimulation || _runtimeInitialized;
        public bool IsDeskMode => frameProvider != null && frameProvider.IsDeskFrontMode;
        public float FrameAspect => _lastFrameHeight > 0 ? _lastFrameWidth / (float)_lastFrameHeight : (4f / 3f);
        public float InferenceLatencyMs => _latestDual.InferenceLatencyMs;
        public int DetectedHandCount => _latestDual.ActiveCount;
        public string StatusReason => frameProvider != null && frameProvider.IsFrontCameraUnavailable
            ? "Front Camera Unavailable"
            : _statusReason;

        public void BindFrameProvider(ArCameraCpuFrameProvider provider)
        {
            if (frameProvider != null) frameProvider.RgbaFrameReady -= OnRgbaFrameReady;
            frameProvider = provider;
            if (isActiveAndEnabled && frameProvider != null)
            {
                frameProvider.RgbaFrameReady += OnRgbaFrameReady;
            }
        }

        private void OnEnable()
        {
            if (frameProvider == null) frameProvider = FindAnyObjectByType<ArCameraCpuFrameProvider>();
            if (frameProvider != null) frameProvider.RgbaFrameReady += OnRgbaFrameReady;

#if UNITY_ANDROID && !UNITY_EDITOR
            if (!_runtimeInitialized)
            {
                StartCoroutine(InitializeAndroidMediaPipeRoutine());
            }
#else
            _statusReason = "Editor Preview (Touchscreen Fallback)";
#endif
        }

        private void OnDisable()
        {
            if (frameProvider != null) frameProvider.RgbaFrameReady -= OnRgbaFrameReady;
        }

        private void OnDestroy()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (_bridge != null)
            {
                try { _bridge.Call("close"); } catch { }
                _bridge.Dispose();
                _bridge = null;
            }
#endif
            _runtimeInitialized = false;
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        private IEnumerator InitializeAndroidMediaPipeRoutine()
        {
            string localModelPath = Path.Combine(Application.persistentDataPath, "hand_landmarker.task");
            if (!File.Exists(localModelPath))
            {
                string streamingUrl = Path.Combine(Application.streamingAssetsPath, RelativeModelPath);
                if (!streamingUrl.Contains("://")) streamingUrl = "file://" + streamingUrl;
                using var req = UnityWebRequest.Get(streamingUrl);
                yield return req.SendWebRequest();
                if (req.result == UnityWebRequest.Result.Success && req.downloadHandler.data != null && req.downloadHandler.data.Length > 100000)
                {
                    File.WriteAllBytes(localModelPath, req.downloadHandler.data);
                }
            }

            string argPath = File.Exists(localModelPath) ? localModelPath : RelativeModelPath;
            try
            {
                using var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                AndroidJavaObject activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity");
                AndroidJavaObject appContext = activity.Call<AndroidJavaObject>("getApplicationContext");

                _bridge = new AndroidJavaObject(BridgeClassName);
                bool ok = _bridge.Call<bool>("initialize", appContext, argPath, minConfidence, 2);
                if (ok)
                {
                    _runtimeInitialized = true;
                    _statusReason = "Active (ARCore CPU Frame Bridge)";
                }
                else
                {
                    _statusReason = _bridge.Call<string>("getLastError");
                }
            }
            catch (Exception ex)
            {
                _runtimeInitialized = false;
                _statusReason = ex.Message;
            }
        }
#endif

        private void OnRgbaFrameReady(byte[] rgba, int width, int height, long timestampMs)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (_runtimeInitialized && _bridge != null && rgba != null)
            {
                _lastFrameWidth = width;
                _lastFrameHeight = height;
                int needed = width * height * 4;
                if (rgba.Length < needed || needed <= 0) return;
                if (_sbyteFrameBuffer == null || _sbyteFrameBuffer.Length != needed)
                {
                    _sbyteFrameBuffer = new sbyte[needed];
                }
                Buffer.BlockCopy(rgba, 0, _sbyteFrameBuffer, 0, needed);
                _bridge.Call<bool>("submitRgbaFrame", _sbyteFrameBuffer, width, height, timestampMs);
            }
#else
            _ = rgba; _ = width; _ = height; _ = timestampMs;
#endif
        }

        private void Update()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!_runtimeInitialized || _bridge == null) return;
            float[] packed = _bridge.Call<float[]>("getLatestPackedResult");
            if (packed == null || packed.Length < 134) return;

            int seq = Mathf.RoundToInt(packed[2]);
            if (seq <= 0 || seq == _lastSeqProcessed) return;
            _lastSeqProcessed = seq;

            _latestDual.InferenceLatencyMs = packed[1];
            _latestDual.TimestampSeconds = Time.unscaledTimeAsDouble;
            if (!_loggedFirstInference || Mathf.RoundToInt(packed[3]) % 120 == 0)
            {
                _loggedFirstInference = true;
                int handsNow = Mathf.Clamp(Mathf.RoundToInt(packed[0]), 0, 2);
                float bridgeFps = frameProvider != null ? frameProvider.MeasuredBridgeFps : 0f;
                Debug.Log($"[NEXORA Hand] Frame #{Mathf.RoundToInt(packed[3])} mode={(IsDeskMode ? "DeskFront" : "SpatialRear")} res={_lastFrameWidth}x{_lastFrameHeight} infer={packed[1]:F1}ms bridgeFps={bridgeFps:F1} hands={handsNow}");
            }

            int rawHands = Mathf.Clamp(Mathf.RoundToInt(packed[0]), 0, 2);
            int valid = 0;
            // In Desk Mode (front camera facing user), mirror horizontally by default for natural cursor movement;
            // toggle via Mirror Hand X in Settings if desired.
            bool effectiveMirrorX = IsDeskMode ^ NexoraTheme.DefaultMirrorHandX;
            bool flipLandscape = !IsDeskMode && Screen.orientation == ScreenOrientation.LandscapeRight;

            for (int h = 0; h < 2; h++)
            {
                var target = _latestDual.Hands[h];
                if (h < rawHands)
                {
                    int off = 4 + h * 65;
                    float conf = packed[off + 1];
                    if (conf >= minConfidence)
                    {
                        target.IsTracked = true;
                        int code = Mathf.RoundToInt(packed[off]);
                        HandChirality ch = code == 1 ? HandChirality.Left : (code == 2 ? HandChirality.Right : HandChirality.Unknown);
                        if (effectiveMirrorX && ch != HandChirality.Unknown)
                        {
                            ch = ch == HandChirality.Left ? HandChirality.Right : HandChirality.Left;
                        }
                        target.Chirality = ch;
                        target.Confidence = conf;
                        for (int p = 0; p < SingleHandLandmarks.LandmarkCount; p++)
                        {
                            int pOff = off + 2 + p * 3;
                            float nx = packed[pOff];
                            float ny = packed[pOff + 1];
                            if (flipLandscape) { nx = 1f - nx; ny = 1f - ny; }
                            if (effectiveMirrorX) nx = 1f - nx;
                            float nz = packed[pOff + 2];
                            target.NormalizedLandmarks[p] = new Vector3(nx, ny, nz);
                        }
                        valid++;
                        continue;
                    }
                }
                target.IsTracked = false;
            }
            _latestDual.ActiveCount = valid;
            if (valid > 0)
            {
                _lastValidDetectionTime = Time.unscaledTimeAsDouble;
                CopyDual(_latestDual, _cachedGraceDual);
            }
#endif
        }

        /// <summary>
        /// Allows automated tests and calibration verification to feed exact 21-landmark dual-hand frames.
        /// </summary>
        public void InjectSimulatedFrame(DualHandFrameData simulated)
        {
            _hasInjectedSimulation = true;
            _latestDual.ActiveCount = 0;
            _latestDual.InferenceLatencyMs = simulated != null ? simulated.InferenceLatencyMs : 0f;
            _latestDual.TimestampSeconds = simulated != null ? simulated.TimestampSeconds : Time.unscaledTimeAsDouble;

            if (simulated != null)
            {
                for (int i = 0; i < 2; i++)
                {
                    _latestDual.Hands[i].CopyFrom(simulated.Hands[i]);
                    if (_latestDual.Hands[i].IsTracked) _latestDual.ActiveCount++;
                }
                if (_latestDual.ActiveCount > 0)
                {
                    _lastValidDetectionTime = _latestDual.TimestampSeconds;
                    CopyDual(_latestDual, _cachedGraceDual);
                }
            }
        }

        public void ClearSimulation()
        {
            _hasInjectedSimulation = false;
            _latestDual.ActiveCount = 0;
            _latestDual.Hands[0].IsTracked = false;
            _latestDual.Hands[1].IsTracked = false;
            _cachedGraceDual.ActiveCount = 0;
        }

        public bool TryGetLatestDualHands(DualHandFrameData outFrame)
        {
            if (outFrame == null || !IsAvailable) return false;
            if (_latestDual.ActiveCount > 0)
            {
                CopyDual(_latestDual, outFrame);
                return true;
            }

            // Brief occlusion grace hold so temporary 1-frame landmark drop does not jitter or lose selection
            double age = Time.unscaledTimeAsDouble - _lastValidDetectionTime;
            if (_cachedGraceDual.ActiveCount > 0 && age >= 0.0 && age <= LossGraceSeconds)
            {
                CopyDual(_cachedGraceDual, outFrame);
                return true;
            }

            outFrame.ActiveCount = 0;
            outFrame.Hands[0].IsTracked = false;
            outFrame.Hands[1].IsTracked = false;
            return false;
        }

        public bool TryGetLatestHand(out HandFrameData frame)
        {
            frame = default;
            if (!TryGetLatestDualHands(_scratchSingleHand) || _scratchSingleHand.ActiveCount == 0) return false;

            SingleHandLandmarks primary = _scratchSingleHand.Hands[0].IsTracked ? _scratchSingleHand.Hands[0] : _scratchSingleHand.Hands[1];
            if (!primary.IsTracked) return false;

            Camera cam = Camera.main;
            if (cam == null) return false;

            Vector3 ProjectNorm(Vector3 norm)
            {
                // MediaPipe image y=0 is top, y=1 is bottom; Viewport y=0 is bottom, y=1 is top
                float vx = Mathf.Clamp01(norm.x);
                float vy = Mathf.Clamp01(1f - norm.y);
                float depth = Mathf.Clamp(1.35f + norm.z * 0.45f, 0.7f, 2.5f);
                return cam.ViewportToWorldPoint(new Vector3(vx, vy, depth));
            }

            frame = new HandFrameData
            {
                HasHand = true,
                Chirality = primary.Chirality,
                Confidence = primary.Confidence,
                WristWorld = ProjectNorm(primary.WristNorm),
                IndexTipWorld = ProjectNorm(primary.IndexTipNorm),
                ThumbTipWorld = ProjectNorm(primary.ThumbTipNorm),
                MiddleKnuckleWorld = ProjectNorm(primary.MiddleMcpNorm),
                IndexKnuckleWorld = ProjectNorm(primary.IndexMcpNorm),
                PinkyKnuckleWorld = ProjectNorm(primary.PinkyMcpNorm),
                ViewportPointer = new Vector2(primary.IndexTipNorm.x, 1f - primary.IndexTipNorm.y),
                TimestampSeconds = _scratchSingleHand.TimestampSeconds
            };
            return true;
        }

        public void SetMinConfidence(float conf)
        {
            minConfidence = Mathf.Clamp(conf, 0.25f, 0.90f);
        }

        private static void CopyDual(DualHandFrameData src, DualHandFrameData dst)
        {
            dst.ActiveCount = src.ActiveCount;
            dst.InferenceLatencyMs = src.InferenceLatencyMs;
            dst.TimestampSeconds = src.TimestampSeconds;
            dst.Hands[0].CopyFrom(src.Hands[0]);
            dst.Hands[1].CopyFrom(src.Hands[1]);
        }
    }
}
