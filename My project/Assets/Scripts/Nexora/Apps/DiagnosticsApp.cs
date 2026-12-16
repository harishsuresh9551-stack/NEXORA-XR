using System;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.UI;
using UnityEngine.XR.ARFoundation;
using TMPro;
using Nexora.Core;
using Nexora.Input;
using Nexora.UI;
using Nexora.XR;

namespace Nexora.Apps
{
    /// <summary>
    /// Right-side floating spatial information and live developer diagnostics panel.
    /// Measures genuine frame timing, ARSession state, plane counts, anchors, and hardware telemetry.
    /// </summary>
    public sealed class DiagnosticsApp : MonoBehaviour
    {
        private NexoraAREnvironment _arEnv;
        private SpatialHandGestureRouter _handRouter;
        private ArCameraCpuFrameProvider _cpuBridge;
        private TextMeshProUGUI _fpsValueText;
        private TextMeshProUGUI _frameMsText;
        private TextMeshProUGUI _trackingText;
        private TextMeshProUGUI _planesText;
        private TextMeshProUGUI _hardwareText;
        private TextMeshProUGUI _noticeText;

        private float _accumTime;
        private int _accumFrames;
        private int _warmupSamples;
        private float _minFps = float.MaxValue;
        private float _lastRefreshTime;
        private float _measuredFps;
        private float _measuredMs;

        public float MeasuredFps => _measuredFps;

        public void BuildUI(
            RectTransform contentRoot,
            ProceduralGlassSprites sprites,
            NexoraAudioSynth audio,
            NexoraAREnvironment arEnv,
            Action onRecoverTracking,
            Action onResetWorkspace,
            Action onHideHud,
            SpatialHandGestureRouter handRouter = null,
            ArCameraCpuFrameProvider cpuBridge = null)
        {
            _arEnv = arEnv;
            _handRouter = handRouter != null ? handRouter : FindAnyObjectByType<SpatialHandGestureRouter>();
            _cpuBridge = cpuBridge != null ? cpuBridge : FindAnyObjectByType<ArCameraCpuFrameProvider>();

            var stack = WindowChromeFactory.CreateUIObject("DiagnosticsStack", contentRoot);
            WindowChromeFactory.StretchFull(stack, new Vector2(4f, 4f), new Vector2(-4f, -4f));
            var vlg = stack.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 8f;
            vlg.padding = new RectOffset(4, 4, 4, 4);
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            // Live FPS Card
            var fpsCard = CreateMetricCard(stack.transform, sprites, "Performance", 84f);
            _fpsValueText = WindowChromeFactory.CreateTMP("FpsNum", fpsCard.transform, "-- FPS", 34, FontStyles.Bold, NexoraTheme.AccentEmerald, TextAlignmentOptions.MidlineLeft);
            var fpsRect = _fpsValueText.rectTransform;
            fpsRect.anchorMin = Vector2.zero;
            fpsRect.anchorMax = Vector2.one;
            fpsRect.offsetMin = new Vector2(16f, 22f);
            fpsRect.offsetMax = new Vector2(-16f, -18f);
            _fpsValueText.raycastTarget = false;

            _frameMsText = WindowChromeFactory.CreateTMP("FrameMs", fpsCard.transform, "Sampling real frame timing...", 13, FontStyles.Normal, NexoraTheme.TextSecondary, TextAlignmentOptions.BottomLeft);
            var msRect = _frameMsText.rectTransform;
            msRect.anchorMin = Vector2.zero;
            msRect.anchorMax = Vector2.one;
            msRect.offsetMin = new Vector2(16f, 10f);
            msRect.offsetMax = new Vector2(-16f, 0f);
            _frameMsText.raycastTarget = false;

            // Tracking & Surface Telemetry Card
            var trackCard = CreateMetricCard(stack.transform, sprites, "AR Telemetry", 104f);
            _trackingText = WindowChromeFactory.CreateTMP("TrackInfo", trackCard.transform, "State: Initializing", 15, FontStyles.Bold, NexoraTheme.TextPrimary, TextAlignmentOptions.TopLeft);
            WindowChromeFactory.StretchFull(_trackingText.gameObject, new Vector2(14f, 36f), new Vector2(-14f, -24f));
            _trackingText.raycastTarget = false;

            _planesText = WindowChromeFactory.CreateTMP("PlanesInfo", trackCard.transform, "Planes: 0 H · 0 V | Anchors: 0", 14, FontStyles.Normal, NexoraTheme.AccentCyan, TextAlignmentOptions.BottomLeft);
            WindowChromeFactory.StretchFull(_planesText.gameObject, new Vector2(14f, 10f), new Vector2(-14f, -66f));
            _planesText.raycastTarget = false;

            // Unsupported / Guidance Banner Card
            var noticeCard = CreateMetricCard(stack.transform, sprites, "Status Notice", 84f);
            _noticeText = WindowChromeFactory.CreateTMP("NoticeBody", noticeCard.transform, "Ready", 13, FontStyles.Normal, NexoraTheme.TextSecondary, TextAlignmentOptions.TopLeft);
            WindowChromeFactory.StretchFull(_noticeText.gameObject, new Vector2(14f, 8f), new Vector2(-14f, -24f));
            _noticeText.raycastTarget = false;

            // Device & Graphics Info Card
            var devCard = CreateMetricCard(stack.transform, sprites, "Device Specs", 96f);
            _hardwareText = WindowChromeFactory.CreateTMP("HardwareInfo", devCard.transform, "", 13, FontStyles.Normal, NexoraTheme.TextMuted, TextAlignmentOptions.TopLeft);
            WindowChromeFactory.StretchFull(_hardwareText.gameObject, new Vector2(14f, 8f), new Vector2(-14f, -24f));
            _hardwareText.raycastTarget = false;

            // Action Buttons Row
            var row = WindowChromeFactory.CreateUIObject("DiagActions", stack.transform);
            row.AddComponent<LayoutElement>().preferredHeight = 46f;
            var hlg = row.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 8f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;

            WindowChromeFactory.CreateGlassButton(row.transform, sprites, audio, "RecoverBtn", "Recover AR", NexoraTheme.ButtonNormal, 14, () => onRecoverTracking?.Invoke());
            WindowChromeFactory.CreateGlassButton(row.transform, sprites, audio, "ResetBtn", "Reset Space", NexoraTheme.ButtonNormal, 14, () => onResetWorkspace?.Invoke());
            WindowChromeFactory.CreateGlassButton(row.transform, sprites, audio, "HideBtn", "Hide HUD", new Color(0.28f, 0.22f, 0.44f, 0.88f), 14, () => onHideHud?.Invoke());

            if (_arEnv != null)
            {
                _arEnv.StateUpdated += RefreshTelemetry;
            }
            RefreshTelemetry();
        }

        private void OnDestroy()
        {
            if (_arEnv != null)
            {
                _arEnv.StateUpdated -= RefreshTelemetry;
            }
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            _accumTime += dt;
            _accumFrames++;

            if (Time.unscaledTime - _lastRefreshTime >= 0.45f && _accumTime > 0.001f)
            {
                _measuredFps = _accumFrames / _accumTime;
                _measuredMs = (_accumTime / _accumFrames) * 1000f;
                _warmupSamples++;
                if (_warmupSamples > 1 && _measuredFps > 1f && _measuredFps < _minFps) _minFps = _measuredFps;

                if (_fpsValueText != null)
                {
                    _fpsValueText.text = $"{Mathf.RoundToInt(_measuredFps)} FPS";
                    _fpsValueText.color = _measuredFps >= 50f
                        ? NexoraTheme.AccentEmerald
                        : (_measuredFps >= 28f ? NexoraTheme.AccentAmber : NexoraTheme.AccentCoral);
                }

                if (_frameMsText != null)
                {
                    float minDisplay = _minFps < float.MaxValue ? _minFps : _measuredFps;
                    _frameMsText.text = $"Frame: {_measuredMs:0.0} ms · Min: {Mathf.RoundToInt(minDisplay)} FPS · Target: {Application.targetFrameRate}";
                }

                _accumTime = 0f;
                _accumFrames = 0;
                _lastRefreshTime = Time.unscaledTime;
                RefreshTelemetry();
            }
        }

        public void RefreshTelemetry()
        {
            if (_arEnv == null) return;

            if (_trackingText != null)
            {
                string reason = _arEnv.NotTrackingReason == UnityEngine.XR.ARSubsystems.NotTrackingReason.None
                    ? "OK"
                    : _arEnv.NotTrackingReason.ToString();
                int qPct = Mathf.RoundToInt(_arEnv.GetTrackingQualityScore() * 100f);
                string depthTag = _arEnv.HasEnvironmentDepthSupport ? "Depth OK" : "No Depth";
                _trackingText.text = $"AR: {_arEnv.SessionState} ({qPct}%) · {reason}\n{depthTag} · Light {_arEnv.EstimatedAmbientBrightness:0.0} ({_arEnv.EstimatedColorTemperature:0}K)";
            }

            if (_planesText != null)
            {
                _planesText.text = $"Planes: {_arEnv.HorizontalPlaneCount} Horiz · {_arEnv.VerticalPlaneCount} Vert | Anchors: {_arEnv.AnchorCount}";
            }

            if (_noticeText != null)
            {
                _noticeText.text = _arEnv.GetStatusSummary();
                _noticeText.color = _arEnv.IsTracking ? NexoraTheme.AccentEmerald : NexoraTheme.AccentAmber;
            }

            if (_hardwareText != null)
            {
                var tel = AndroidSystemBridge.Instance.QueryTelemetry();
                string battery = tel.batteryPct >= 0 ? $"{tel.batteryPct}%" : "N/A";
                long memMb = Profiler.GetTotalAllocatedMemoryLong() / (1024L * 1024L);
                string inputName = _handRouter != null ? _handRouter.ActiveProviderName : "Touchscreen Direct";
                float bridgeFps = _cpuBridge != null ? _cpuBridge.MeasuredBridgeFps : 0f;
                int hands = _handRouter != null ? _handRouter.DetectedHandCount : 0;
                float inferMs = _handRouter != null ? _handRouter.InferenceLatencyMs : 0f;
                string pose = _handRouter != null ? _handRouter.LastRecognizedPose.ToString() : "None";
                _hardwareText.text = hands > 0
                    ? $"Hands: {hands} ({pose}) · Infer: {inferMs:0.0}ms · {bridgeFps:0}Hz\nMem: {memMb}MB · Bat: {battery} · Therm: {tel.thermalStatus}"
                    : $"Input: {inputName} ({bridgeFps:0}Hz)\nMem: {memMb}MB · {SystemInfo.graphicsDeviceType} · Bat: {battery}";
            }
        }

        private static GameObject CreateMetricCard(Transform parent, ProceduralGlassSprites sprites, string header, float height)
        {
            var go = WindowChromeFactory.CreateUIObject($"Card_{header}", parent);
            go.AddComponent<LayoutElement>().preferredHeight = height;

            var bg = go.AddComponent<UnityEngine.UI.Image>();
            bg.sprite = sprites.GlassPanel;
            bg.type = UnityEngine.UI.Image.Type.Sliced;
            bg.color = NexoraTheme.GlassSurfaceCard;
            bg.raycastTarget = false;

            var title = WindowChromeFactory.CreateTMP("Header", go.transform, header.ToUpperInvariant(), 11, FontStyles.Bold, NexoraTheme.TextMuted, TextAlignmentOptions.TopLeft);
            var rect = title.rectTransform;
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = new Vector2(0f, -6f);
            rect.sizeDelta = new Vector2(-28f, 18f);
            title.raycastTarget = false;
            return go;
        }
    }
}
