using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Nexora.Core;
using Nexora.Input;
using Nexora.Spatial;
using Nexora.XR;

namespace Nexora.UI
{
    /// <summary>
    /// Deterministic autonomous workspace intelligence monitor:
    /// - Spatial collision avoidance between open windows
    /// - Tracking failure & distance recentering recommendations
    /// - FPS / battery / Android thermal adaptive quality scaling
    /// - Context-sensitive HUD hints
    /// </summary>
    public sealed class NexoraAutonomousAgent : MonoBehaviour
    {
        private NexoraAREnvironment _arEnv;
        private NexoraWorkspaceController _workspace;
        private ArCameraCpuFrameProvider _cpuBridge;
        private IEnumerable<SpatialWindow> _windows;

        private float _checkTimer;
        private float _lowFpsDuration;
        private float _trackingLostDuration;
        private float _accumDt;
        private int _accumFrames;
        private int _activeQualityTier = 2; // 2=100%, 1=85%, 0=72%

        public float CurrentMeasuredFps { get; private set; } = 60f;
        public string ActiveRecommendation { get; private set; } = "Workspace stable";
        public DeviceThermalBatteryTelemetry LastTelemetry { get; private set; }

        public event Action<string, bool> HintChanged; // message, showRecenterAction

        public void Initialize(
            NexoraAREnvironment arEnv,
            NexoraWorkspaceController workspace,
            ArCameraCpuFrameProvider cpuBridge,
            IEnumerable<SpatialWindow> windows)
        {
            _arEnv = arEnv;
            _workspace = workspace;
            _cpuBridge = cpuBridge;
            _windows = windows;
            ApplyGraphicsTier(NexoraTheme.DefaultGraphicsTier);
        }

        public void ApplyGraphicsTier(int tier)
        {
            _activeQualityTier = Mathf.Clamp(tier, 0, 2);
            float scale = _activeQualityTier == 2 ? 1.0f : (_activeQualityTier == 1 ? 0.85f : 0.72f);
            if (UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
            {
                urp.renderScale = scale;
            }
            if (_cpuBridge != null)
            {
                _cpuBridge.SetMaxProcessFps(_activeQualityTier == 2 ? 20f : (_activeQualityTier == 1 ? 15f : 10f));
            }
        }

        public bool ResolveOpenWindowOverlaps()
        {
            if (_windows == null || !NexoraTheme.DefaultWindowSnap) return false;
            var openList = new List<SpatialWindow>(8);
            foreach (var w in _windows)
            {
                if (w != null && w.IsOpen) openList.Add(w);
            }

            bool movedAny = false;
            for (int i = 0; i < openList.Count; i++)
            {
                for (int j = i + 1; j < openList.Count; j++)
                {
                    var a = openList[i];
                    var b = openList[j];
                    Vector3 pa = a.TargetLocalPos;
                    Vector3 pb = b.TargetLocalPos;
                    Vector2 delta = new Vector2(pb.x - pa.x, pb.y - pa.y);
                    if (Mathf.Abs(delta.x) < 0.36f && Mathf.Abs(delta.y) < 0.24f && Mathf.Abs(pa.z - pb.z) < 0.14f)
                    {
                        float push = delta.x >= 0f ? 0.18f : -0.18f;
                        b.SetPoseDirect(
                            new Vector3(Mathf.Clamp(pb.x + push, -0.82f, 0.82f), pb.y, pb.z - 0.02f),
                            b.TargetLocalRot,
                            b.UserScale,
                            b.State);
                        movedAny = true;
                    }
                }
            }
            return movedAny;
        }

        private void Update()
        {
            _accumDt += Time.unscaledDeltaTime;
            _accumFrames++;
            _checkTimer += Time.unscaledDeltaTime;
            if (_checkTimer < 1.0f) return;

            CurrentMeasuredFps = _accumFrames / Mathf.Max(0.01f, _accumDt);
            _accumDt = 0f;
            _accumFrames = 0;
            _checkTimer = 0f;

            if (!NexoraTheme.DefaultAutonomousAssist) return;

            LastTelemetry = AndroidSystemBridge.Instance.QueryTelemetry();

            // 1. Battery / Thermal / Frame-drop adaptive scaling
            bool stressedThermal = LastTelemetry.thermalStatus >= 2 || (LastTelemetry.batteryPct > 0 && LastTelemetry.batteryPct <= 18 && !LastTelemetry.charging);
            if (stressedThermal || CurrentMeasuredFps < 34f)
            {
                _lowFpsDuration += 1.0f;
                if (_lowFpsDuration >= 3.0f && _activeQualityTier > 0)
                {
                    ApplyGraphicsTier(_activeQualityTier - 1);
                    _lowFpsDuration = 0f;
                    SetRecommendation("Adaptive Eco Mode enabled to stabilize thermal & FPS", false);
                    return;
                }
            }
            else
            {
                _lowFpsDuration = 0f;
            }

            // 2. AR Tracking & Workspace Distance guidance
            if (_arEnv != null && !_arEnv.IsUnsupportedFallback)
            {
                if (!_arEnv.IsTracking || _arEnv.NotTrackingReason != UnityEngine.XR.ARSubsystems.NotTrackingReason.None)
                {
                    _trackingLostDuration += 1.0f;
                    if (_trackingLostDuration >= 2.5f)
                    {
                        SetRecommendation("Tracking weak — aim rear camera at textured surface", true);
                        return;
                    }
                }
                else
                {
                    _trackingLostDuration = 0f;
                    if (_arEnv.MainCamera != null && _workspace != null && _workspace.SpatialHubTransform != null)
                    {
                        float dist = Vector3.Distance(_arEnv.MainCamera.transform.position, _workspace.SpatialHubTransform.position);
                        if (dist > 3.1f)
                        {
                            SetRecommendation("Workspace far behind you — tap Recenter", true);
                            return;
                        }
                    }
                }
            }

            SetRecommendation(
                _arEnv != null && _arEnv.IsUnsupportedFallback
                    ? "Fallback 3D Mode · Pinch/Drag windows · Two-finger scroll"
                    : "AR Active · Pinch UI or drag window grab pills",
                false);
        }

        private void SetRecommendation(string msg, bool showRecenter)
        {
            if (ActiveRecommendation == msg) return;
            ActiveRecommendation = msg;
            HintChanged?.Invoke(msg, showRecenter);
        }
    }
}
