using System;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Nexora.Core;
using Nexora.Input;
using Nexora.UI;
using Nexora.XR;

namespace Nexora.Apps
{
    /// <summary>
    /// Persistent spatial Settings window controlling glass opacity, workspace scale & distance,
    /// screen curvature, hand gesture calibration/sensitivity, snapping, layout persistence, and VR mode.
    /// </summary>
    public sealed class SettingsApp : MonoBehaviour
    {
        private TextMeshProUGUI _opacityVal;
        private TextMeshProUGUI _scaleVal;
        private TextMeshProUGUI _distanceVal;
        private TextMeshProUGUI _curvatureVal;
        private TextMeshProUGUI _sensitivityVal;
        private TextMeshProUGUI _fpsBtnLabel;
        private TextMeshProUGUI _planesBtnLabel;
        private TextMeshProUGUI _snapBtnLabel;
        private TextMeshProUGUI _winSnapBtnLabel;
        private TextMeshProUGUI _mirrorBtnLabel;
        private TextMeshProUGUI _soundBtnLabel;
        private TextMeshProUGUI _depthBtnLabel;
        private TextMeshProUGUI _autoBtnLabel;
        private TextMeshProUGUI _gfxBtnLabel;
        private TextMeshProUGUI _calibBtnLabel;
        private TextMeshProUGUI _modeBtnLabel;
        private TextMeshProUGUI _autoCalBtnLabel;
        private TextMeshProUGUI _profileBtnLabel;
        private TextMeshProUGUI _handsVisBtnLabel;
        private TextMeshProUGUI _gazeBtnLabel;
        private TextMeshProUGUI _ipdVal;
        private TextMeshProUGUI _fovVal;
        private TextMeshProUGUI _k1Val;
        private TextMeshProUGUI _k2Val;
        private TextMeshProUGUI _zoomVal;
        private TextMeshProUGUI _passBrightVal;
        private TextMeshProUGUI _privacyStatusLabel;

        private bool _showPlanes;
        private bool _snapToSurface;
        private bool _windowSnap;
        private bool _mirrorHand;
        private bool _soundFx;
        private bool _depthOcc;
        private bool _autoAssist;
        private bool _autoCalibratePinch;
        private bool _showVirtualHands;
        private bool _headGazeFallback;
        private int _graphicsTier;
        private int _targetFps;

        public void BuildUI(
            RectTransform contentRoot,
            ProceduralGlassSprites sprites,
            NexoraAudioSynth audio,
            NexoraAREnvironment arEnv,
            Action<float> onOpacityChanged,
            Action<float> onScaleChanged,
            Action onRecenter,
            Action onResetSpace,
            Action<float> onDistanceChanged = null,
            Action<float> onCurvatureChanged = null,
            Action onSmartArrange = null,
            Action onSaveLayout = null,
            Action onToggleVrMode = null,
            SpatialHandGestureRouter handRouter = null,
            Action<int> onGraphicsTierChanged = null,
            Action onClearLocalData = null,
            Action onOpenDiagnostics = null,
            ExperimentalImmersiveVrController vrCtrl = null)
        {
            float initOpacity = NexoraTheme.DefaultGlassOpacity;
            float initScale = NexoraTheme.DefaultWorkspaceScale;
            float initDist = NexoraTheme.DefaultWorkspaceDistance;
            float initCurve = NexoraTheme.DefaultCurvatureAmount;
            float initSens = NexoraTheme.DefaultGestureSensitivity;
            _targetFps = NexoraTheme.DefaultTargetFps;
            _showPlanes = NexoraTheme.DefaultShowPlanes;
            _snapToSurface = NexoraTheme.DefaultSnapToSurface;
            _windowSnap = NexoraTheme.DefaultWindowSnap;
            _mirrorHand = NexoraTheme.DefaultMirrorHandX;
            _soundFx = NexoraTheme.DefaultSoundFx;
            _depthOcc = NexoraTheme.DefaultDepthOcclusion;
            _autoAssist = NexoraTheme.DefaultAutonomousAssist;
            _autoCalibratePinch = NexoraTheme.DefaultAutoCalibratePinch;
            _showVirtualHands = NexoraTheme.DefaultShowVirtualHands;
            _headGazeFallback = NexoraTheme.DefaultHeadGazeFallback;
            _graphicsTier = NexoraTheme.DefaultGraphicsTier;

            var (_, scrollContent) = WindowChromeFactory.CreateGlassScrollView(contentRoot, sprites, "SettingsScroll");
            var srRect = scrollContent.parent.parent.GetComponent<RectTransform>();
            WindowChromeFactory.StretchFull(srRect.gameObject, new Vector2(4f, 4f), new Vector2(-4f, -4f));

            var vlg = scrollContent.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 7f;
            vlg.padding = new RectOffset(6, 6, 6, 6);
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            var csf = scrollContent.gameObject.AddComponent<ContentSizeFitter>();
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            // Operating Mode Selector Row (Headset MR / Immersive VR / Handheld AR / Desk Mode)
            string ModeShort(NexoraOperatingMode m) => m switch
            {
                NexoraOperatingMode.HeadsetMixedReality => "Mode: Headset MR",
                NexoraOperatingMode.ImmersiveVr => "Mode: VR 360",
                NexoraOperatingMode.DeskMode => "Mode: Desk (Front)",
                _ => "Mode: Handheld AR"
            };
            var opModeRow = CreateActionRow(scrollContent, "PrimaryModeRow", 40f);
            WindowChromeFactory.CreateGlassButton(opModeRow.transform, sprites, audio, "ModeMrBtn", "Headset MR", new Color(0.10f, 0.56f, 0.62f, 0.94f), 11, () =>
            {
                arEnv?.SetOperatingMode(NexoraOperatingMode.HeadsetMixedReality);
                if (_modeBtnLabel != null) _modeBtnLabel.text = ModeShort(NexoraOperatingMode.HeadsetMixedReality);
            });
            WindowChromeFactory.CreateGlassButton(opModeRow.transform, sprites, audio, "ModeVrBtn", "VR 360", new Color(0.36f, 0.24f, 0.68f, 0.94f), 11, () =>
            {
                arEnv?.SetOperatingMode(NexoraOperatingMode.ImmersiveVr);
                if (_modeBtnLabel != null) _modeBtnLabel.text = ModeShort(NexoraOperatingMode.ImmersiveVr);
            });
            WindowChromeFactory.CreateGlassButton(opModeRow.transform, sprites, audio, "ModeArBtn", "Handheld AR", NexoraTheme.ButtonNormal, 11, () =>
            {
                arEnv?.SetOperatingMode(NexoraOperatingMode.HandheldAr);
                if (_modeBtnLabel != null) _modeBtnLabel.text = ModeShort(NexoraOperatingMode.HandheldAr);
            });
            WindowChromeFactory.CreateGlassButton(opModeRow.transform, sprites, audio, "ModeDeskBtn", "Desk Cam", NexoraTheme.ButtonNormal, 11, () =>
            {
                arEnv?.SetOperatingMode(NexoraOperatingMode.DeskMode);
                if (_modeBtnLabel != null) _modeBtnLabel.text = ModeShort(NexoraOperatingMode.DeskMode);
            });

            // Headset Optics Profile, Virtual Hands & Head Gaze Controls
            string ProfileName(HeadsetViewerProfile p) => p switch
            {
                HeadsetViewerProfile.GenericVrBox => "Profile: VR Box",
                HeadsetViewerProfile.WideFovHeadset => "Profile: Wide FOV",
                HeadsetViewerProfile.FlatSplit => "Profile: Flat SBS",
                _ => "Profile: Cardboard"
            };
            var opticsRow = CreateActionRow(scrollContent, "HeadsetOpticsRow", 40f);
            var profBtn = WindowChromeFactory.CreateGlassButton(opticsRow.transform, sprites, audio, "ViewerProfBtn", ProfileName(vrCtrl != null ? vrCtrl.ActiveViewerProfile : NexoraTheme.DefaultVrProfile), new Color(0.18f, 0.34f, 0.56f, 0.92f), 11, () =>
            {
                vrCtrl?.CycleViewerProfile();
                if (_profileBtnLabel != null)
                {
                    _profileBtnLabel.text = ProfileName(vrCtrl != null ? vrCtrl.ActiveViewerProfile : NexoraTheme.DefaultVrProfile);
                }
            });
            _profileBtnLabel = profBtn.GetComponentInChildren<TextMeshProUGUI>();

            var vHandsBtn = WindowChromeFactory.CreateGlassButton(opticsRow.transform, sprites, audio, "VHandsBtn", $"3D Hands: {(_showVirtualHands ? "ON" : "OFF")}", NexoraTheme.ButtonNormal, 11, () =>
            {
                _showVirtualHands = !_showVirtualHands;
                PlayerPrefs.SetInt(NexoraTheme.PrefShowVirtualHands, _showVirtualHands ? 1 : 0);
                PlayerPrefs.Save();
                if (_handsVisBtnLabel != null) _handsVisBtnLabel.text = $"3D Hands: {(_showVirtualHands ? "ON" : "OFF")}";
            });
            _handsVisBtnLabel = vHandsBtn.GetComponentInChildren<TextMeshProUGUI>();

            var gazeBtn = WindowChromeFactory.CreateGlassButton(opticsRow.transform, sprites, audio, "HeadGazeBtn", $"Head Gaze: {(_headGazeFallback ? "ON" : "OFF")}", NexoraTheme.ButtonNormal, 11, () =>
            {
                _headGazeFallback = !_headGazeFallback;
                PlayerPrefs.SetInt(NexoraTheme.PrefHeadGazeFallback, _headGazeFallback ? 1 : 0);
                PlayerPrefs.Save();
                if (_gazeBtnLabel != null) _gazeBtnLabel.text = $"Head Gaze: {(_headGazeFallback ? "ON" : "OFF")}";
            });
            _gazeBtnLabel = gazeBtn.GetComponentInChildren<TextMeshProUGUI>();

            float initIpd = NexoraTheme.DefaultVrIpdMm;
            float initFov = NexoraTheme.DefaultVrFov;
            float initK1 = NexoraTheme.DefaultVrDistortionK1;
            float initK2 = NexoraTheme.DefaultVrDistortionK2;
            float initZoom = NexoraTheme.DefaultVrZoom;
            float initBright = NexoraTheme.DefaultPassthroughBrightness;

            var ipdCard = CreateSliderRow(scrollContent, sprites, "Headset IPD", $"{initIpd:F1} mm", 52f, 76f, initIpd, out _ipdVal, val =>
            {
                if (_ipdVal != null) _ipdVal.text = $"{val:F1} mm";
                vrCtrl?.SetIpdMillimeters(val);
            });
            ipdCard.AddComponent<LayoutElement>().preferredHeight = 50f;

            var fovCard = CreateSliderRow(scrollContent, sprites, "Headset FOV", $"{initFov:F0}°", 64f, 104f, initFov, out _fovVal, val =>
            {
                if (_fovVal != null) _fovVal.text = $"{val:F0}°";
                vrCtrl?.SetFov(val);
            });
            fovCard.AddComponent<LayoutElement>().preferredHeight = 50f;

            var k1Card = CreateSliderRow(scrollContent, sprites, "Lens Barrel K1", $"{initK1:0.00}", 0f, 0.55f, initK1, out _k1Val, val =>
            {
                if (_k1Val != null) _k1Val.text = $"{val:0.00}";
                vrCtrl?.SetDistortionK1(val);
            });
            k1Card.AddComponent<LayoutElement>().preferredHeight = 50f;

            var k2Card = CreateSliderRow(scrollContent, sprites, "Lens Warp K2", $"{initK2:0.00}", 0f, 0.35f, initK2, out _k2Val, val =>
            {
                if (_k2Val != null) _k2Val.text = $"{val:0.00}";
                vrCtrl?.SetDistortionK2(val);
            });
            k2Card.AddComponent<LayoutElement>().preferredHeight = 50f;

            var zoomCard = CreateSliderRow(scrollContent, sprites, "Eye Viewport Zoom", $"{Mathf.RoundToInt(initZoom * 100f)}%", 0.65f, 1.15f, initZoom, out _zoomVal, val =>
            {
                if (_zoomVal != null) _zoomVal.text = $"{Mathf.RoundToInt(val * 100f)}%";
                vrCtrl?.SetDisplayZoom(val);
            });
            zoomCard.AddComponent<LayoutElement>().preferredHeight = 50f;

            var brightCard = CreateSliderRow(scrollContent, sprites, "Passthrough Brightness", $"{Mathf.RoundToInt(initBright * 100f)}%", 0.15f, 1.25f, initBright, out _passBrightVal, val =>
            {
                if (_passBrightVal != null) _passBrightVal.text = $"{Mathf.RoundToInt(val * 100f)}%";
                vrCtrl?.SetPassthroughBrightness(val);
            });
            brightCard.AddComponent<LayoutElement>().preferredHeight = 50f;

            // Sliders
            var opCard = CreateSliderRow(scrollContent, sprites, "Glass Translucency", $"{Mathf.RoundToInt(initOpacity * 100)}%", 0.40f, 0.95f, initOpacity, out _opacityVal, val =>
            {
                PlayerPrefs.SetFloat(NexoraTheme.PrefGlassOpacity, val);
                PlayerPrefs.Save();
                if (_opacityVal != null) _opacityVal.text = $"{Mathf.RoundToInt(val * 100)}%";
                onOpacityChanged?.Invoke(val);
            });
            opCard.AddComponent<LayoutElement>().preferredHeight = 52f;

            var scCard = CreateSliderRow(scrollContent, sprites, "Spatial Window Scale", $"{Mathf.RoundToInt(initScale * 100)}%", 0.70f, 1.35f, initScale, out _scaleVal, val =>
            {
                PlayerPrefs.SetFloat(NexoraTheme.PrefWorkspaceScale, val);
                PlayerPrefs.Save();
                if (_scaleVal != null) _scaleVal.text = $"{Mathf.RoundToInt(val * 100)}%";
                onScaleChanged?.Invoke(val);
            });
            scCard.AddComponent<LayoutElement>().preferredHeight = 52f;

            var distCard = CreateSliderRow(scrollContent, sprites, "Workspace Distance", $"{initDist:0.00} m", 0.90f, 2.60f, initDist, out _distanceVal, val =>
            {
                PlayerPrefs.SetFloat(NexoraTheme.PrefWorkspaceDistance, val);
                PlayerPrefs.Save();
                if (_distanceVal != null) _distanceVal.text = $"{val:0.00} m";
                arEnv?.SetWorkspaceDistance(val);
                onDistanceChanged?.Invoke(val);
            });
            distCard.AddComponent<LayoutElement>().preferredHeight = 52f;

            var curveCard = CreateSliderRow(scrollContent, sprites, "Media Screen Curvature", $"{Mathf.RoundToInt(initCurve * 100)}%", 0f, 2.0f, initCurve, out _curvatureVal, val =>
            {
                PlayerPrefs.SetFloat(NexoraTheme.PrefCurvatureAmount, val);
                PlayerPrefs.Save();
                if (_curvatureVal != null) _curvatureVal.text = $"{Mathf.RoundToInt(val * 100)}%";
                onCurvatureChanged?.Invoke(val);
            });
            curveCard.AddComponent<LayoutElement>().preferredHeight = 52f;

            var sensCard = CreateSliderRow(scrollContent, sprites, "Hand Gesture Sensitivity", $"{initSens:0.00}x", 0.65f, 1.80f, initSens, out _sensitivityVal, val =>
            {
                PlayerPrefs.SetFloat(NexoraTheme.PrefGestureSensitivity, val);
                PlayerPrefs.Save();
                if (_sensitivityVal != null) _sensitivityVal.text = $"{val:0.00}x";
                handRouter?.RefreshCalibration();
            });
            sensCard.AddComponent<LayoutElement>().preferredHeight = 52f;

            // Toggles Row 1
            var toggleRow1 = CreateActionRow(scrollContent, "ToggleRow1", 38f);
            var fpsBtn = WindowChromeFactory.CreateGlassButton(toggleRow1.transform, sprites, audio, "FpsBtn", $"Target: {_targetFps} FPS", NexoraTheme.ButtonNormal, 13, () =>
            {
                _targetFps = _targetFps >= 60 ? 30 : 60;
                Application.targetFrameRate = _targetFps;
                PlayerPrefs.SetInt(NexoraTheme.PrefTargetFps, _targetFps);
                PlayerPrefs.Save();
                if (_fpsBtnLabel != null) _fpsBtnLabel.text = $"Target: {_targetFps} FPS";
            });
            _fpsBtnLabel = fpsBtn.GetComponentInChildren<TextMeshProUGUI>();

            var planesBtn = WindowChromeFactory.CreateGlassButton(toggleRow1.transform, sprites, audio, "PlanesBtn", $"AR Planes: {(_showPlanes ? "ON" : "OFF")}", NexoraTheme.ButtonNormal, 13, () =>
            {
                _showPlanes = !_showPlanes;
                PlayerPrefs.SetInt(NexoraTheme.PrefShowPlanes, _showPlanes ? 1 : 0);
                PlayerPrefs.Save();
                arEnv?.SetPlaneVisualization(_showPlanes);
                if (_planesBtnLabel != null) _planesBtnLabel.text = $"AR Planes: {(_showPlanes ? "ON" : "OFF")}";
            });
            _planesBtnLabel = planesBtn.GetComponentInChildren<TextMeshProUGUI>();

            // Toggles Row 2
            var toggleRow2 = CreateActionRow(scrollContent, "ToggleRow2", 38f);
            var snapBtn = WindowChromeFactory.CreateGlassButton(toggleRow2.transform, sprites, audio, "SnapBtn", $"Surface Snap: {(_snapToSurface ? "ON" : "OFF")}", NexoraTheme.ButtonNormal, 13, () =>
            {
                _snapToSurface = !_snapToSurface;
                PlayerPrefs.SetInt(NexoraTheme.PrefSnapToSurface, _snapToSurface ? 1 : 0);
                PlayerPrefs.Save();
                arEnv?.SetSnapToSurfaces(_snapToSurface);
                if (_snapBtnLabel != null) _snapBtnLabel.text = $"Surface Snap: {(_snapToSurface ? "ON" : "OFF")}";
            });
            _snapBtnLabel = snapBtn.GetComponentInChildren<TextMeshProUGUI>();

            var winSnapBtn = WindowChromeFactory.CreateGlassButton(toggleRow2.transform, sprites, audio, "WinSnapBtn", $"Window Snap: {(_windowSnap ? "ON" : "OFF")}", NexoraTheme.ButtonNormal, 13, () =>
            {
                _windowSnap = !_windowSnap;
                PlayerPrefs.SetInt(NexoraTheme.PrefWindowSnap, _windowSnap ? 1 : 0);
                PlayerPrefs.Save();
                if (_winSnapBtnLabel != null) _winSnapBtnLabel.text = $"Window Snap: {(_windowSnap ? "ON" : "OFF")}";
            });
            _winSnapBtnLabel = winSnapBtn.GetComponentInChildren<TextMeshProUGUI>();

            // Toggles Row 3
            var toggleRow3 = CreateActionRow(scrollContent, "ToggleRow3", 38f);
            var mirBtn = WindowChromeFactory.CreateGlassButton(toggleRow3.transform, sprites, audio, "MirrorHandBtn", $"Mirror Hand X: {(_mirrorHand ? "ON" : "OFF")}", NexoraTheme.ButtonNormal, 13, () =>
            {
                _mirrorHand = !_mirrorHand;
                PlayerPrefs.SetInt(NexoraTheme.PrefMirrorHandX, _mirrorHand ? 1 : 0);
                PlayerPrefs.Save();
                if (_mirrorBtnLabel != null) _mirrorBtnLabel.text = $"Mirror Hand X: {(_mirrorHand ? "ON" : "OFF")}";
            });
            _mirrorBtnLabel = mirBtn.GetComponentInChildren<TextMeshProUGUI>();

            var soundBtn = WindowChromeFactory.CreateGlassButton(toggleRow3.transform, sprites, audio, "SoundBtn", $"UI Audio: {(_soundFx ? "ON" : "OFF")}", NexoraTheme.ButtonNormal, 13, () =>
            {
                _soundFx = !_soundFx;
                if (audio != null) audio.SoundEnabled = _soundFx;
                PlayerPrefs.SetInt(NexoraTheme.PrefSoundFx, _soundFx ? 1 : 0);
                PlayerPrefs.Save();
                if (_soundBtnLabel != null) _soundBtnLabel.text = $"UI Audio: {(_soundFx ? "ON" : "OFF")}";
            });
            _soundBtnLabel = soundBtn.GetComponentInChildren<TextMeshProUGUI>();

            // Calibration & Layout Persistence Row
            var calRow = CreateActionRow(scrollContent, "CalLayoutRow", 40f);
            var calBtn = WindowChromeFactory.CreateGlassButton(calRow.transform, sprites, audio, "CalibrateHandBtn", "Calibrate Pinch", new Color(0.14f, 0.34f, 0.56f, 0.90f), 13, () =>
            {
                if (handRouter != null && handRouter.CalibrateNeutralPinch(out float thr))
                {
                    if (_calibBtnLabel != null) _calibBtnLabel.text = $"Calibrated ({thr:0.00})";
                }
                else
                {
                    PlayerPrefs.SetFloat(NexoraTheme.PrefPinchThreshold, 0.28f);
                    PlayerPrefs.Save();
                    handRouter?.RefreshCalibration();
                    if (_calibBtnLabel != null) _calibBtnLabel.text = "Default 0.28";
                }
            });
            _calibBtnLabel = calBtn.GetComponentInChildren<TextMeshProUGUI>();
            WindowChromeFactory.CreateGlassButton(calRow.transform, sprites, audio, "ArrangeGridBtn", "Smart Arrange", NexoraTheme.ButtonNormal, 13, () => onSmartArrange?.Invoke());
            WindowChromeFactory.CreateGlassButton(calRow.transform, sprites, audio, "SaveLayoutBtn", "Save Layout", NexoraTheme.ButtonNormal, 13, () => onSaveLayout?.Invoke());

            // Toggles Row 4 (Depth Occlusion, Autonomous Assist, Graphics Quality)
            var toggleRow4 = CreateActionRow(scrollContent, "ToggleRow4", 38f);
            var depthBtn = WindowChromeFactory.CreateGlassButton(toggleRow4.transform, sprites, audio, "DepthOccBtn", $"Depth Occl: {(_depthOcc ? "ON" : "OFF")}", NexoraTheme.ButtonNormal, 12, () =>
            {
                _depthOcc = !_depthOcc;
                PlayerPrefs.SetInt(NexoraTheme.PrefDepthOcclusion, _depthOcc ? 1 : 0);
                PlayerPrefs.Save();
                arEnv?.SetDepthOcclusionEnabled(_depthOcc);
                if (_depthBtnLabel != null) _depthBtnLabel.text = $"Depth Occl: {(_depthOcc ? "ON" : "OFF")}";
            });
            _depthBtnLabel = depthBtn.GetComponentInChildren<TextMeshProUGUI>();

            var autoBtn = WindowChromeFactory.CreateGlassButton(toggleRow4.transform, sprites, audio, "AutoAssistBtn", $"Auto AI: {(_autoAssist ? "ON" : "OFF")}", NexoraTheme.ButtonNormal, 12, () =>
            {
                _autoAssist = !_autoAssist;
                PlayerPrefs.SetInt(NexoraTheme.PrefAutonomousAssist, _autoAssist ? 1 : 0);
                PlayerPrefs.Save();
                if (_autoBtnLabel != null) _autoBtnLabel.text = $"Auto AI: {(_autoAssist ? "ON" : "OFF")}";
            });
            _autoBtnLabel = autoBtn.GetComponentInChildren<TextMeshProUGUI>();

            string TierLabel(int t) => t == 0 ? "Quality: Eco" : (t == 1 ? "Quality: Bal" : "Quality: High");
            var gfxBtn = WindowChromeFactory.CreateGlassButton(toggleRow4.transform, sprites, audio, "GfxTierBtn", TierLabel(_graphicsTier), NexoraTheme.ButtonNormal, 12, () =>
            {
                _graphicsTier = (_graphicsTier + 1) % 3;
                PlayerPrefs.SetInt(NexoraTheme.PrefGraphicsTier, _graphicsTier);
                PlayerPrefs.Save();
                onGraphicsTierChanged?.Invoke(_graphicsTier);
                if (_gfxBtnLabel != null) _gfxBtnLabel.text = TierLabel(_graphicsTier);
            });
            _gfxBtnLabel = gfxBtn.GetComponentInChildren<TextMeshProUGUI>();

            // Mode & Workspace Actions Row
            var handModeRow = CreateActionRow(scrollContent, "HandModeRow", 40f);
            NexoraOperatingMode curMode = arEnv != null ? arEnv.ActiveOperatingMode : NexoraTheme.DefaultPrimaryOperatingMode;
            var modeBtn = WindowChromeFactory.CreateGlassButton(handModeRow.transform, sprites, audio, "CameraModeBtn", ModeShort(curMode), new Color(0.16f, 0.42f, 0.68f, 0.92f), 11, () =>
            {
                if (arEnv == null) return;
                NexoraOperatingMode next = arEnv.ActiveOperatingMode switch
                {
                    NexoraOperatingMode.HeadsetMixedReality => NexoraOperatingMode.ImmersiveVr,
                    NexoraOperatingMode.ImmersiveVr => NexoraOperatingMode.HandheldAr,
                    NexoraOperatingMode.HandheldAr => NexoraOperatingMode.DeskMode,
                    _ => NexoraOperatingMode.HeadsetMixedReality
                };
                arEnv.SetOperatingMode(next);
                if (_modeBtnLabel != null) _modeBtnLabel.text = ModeShort(next);
            });
            _modeBtnLabel = modeBtn.GetComponentInChildren<TextMeshProUGUI>();

            var autoCalBtn = WindowChromeFactory.CreateGlassButton(handModeRow.transform, sprites, audio, "AutoCalBtn", $"Auto Calib: {(_autoCalibratePinch ? "ON" : "OFF")}", NexoraTheme.ButtonNormal, 12, () =>
            {
                _autoCalibratePinch = !_autoCalibratePinch;
                PlayerPrefs.SetInt(NexoraTheme.PrefAutoCalibratePinch, _autoCalibratePinch ? 1 : 0);
                PlayerPrefs.Save();
                if (_autoCalBtnLabel != null) _autoCalBtnLabel.text = $"Auto Calib: {(_autoCalibratePinch ? "ON" : "OFF")}";
            });
            _autoCalBtnLabel = autoCalBtn.GetComponentInChildren<TextMeshProUGUI>();

            WindowChromeFactory.CreateGlassButton(handModeRow.transform, sprites, audio, "OpenDiagBtn", "Diagnostics", NexoraTheme.ButtonNormal, 12, () => onOpenDiagnostics?.Invoke());

            var actRow = CreateActionRow(scrollContent, "SpaceRow", 42f);
            WindowChromeFactory.CreateGlassButton(actRow.transform, sprites, audio, "RecenterBtn", "Recenter", new Color(0.16f, 0.56f, 0.78f, 0.90f), 13, () => onRecenter?.Invoke());
            WindowChromeFactory.CreateGlassButton(actRow.transform, sprites, audio, "VrModeBtn", "Headset / AR", new Color(0.28f, 0.38f, 0.68f, 0.92f), 13, () => onToggleVrMode?.Invoke());
            WindowChromeFactory.CreateGlassButton(actRow.transform, sprites, audio, "ResetBtn", "Reset Layout", new Color(0.45f, 0.24f, 0.58f, 0.88f), 13, () => onResetSpace?.Invoke());

            // Privacy, Local Data Purge & About NEXORA XR Card
            var privacyRow = CreateActionRow(scrollContent, "PrivacyRow", 40f);
            WindowChromeFactory.CreateGlassButton(privacyRow.transform, sprites, audio, "GrantCamBtn", "Request Camera", NexoraTheme.ButtonNormal, 12, () => arEnv?.RequestCameraPermissionIfNeeded());
            WindowChromeFactory.CreateGlassButton(privacyRow.transform, sprites, audio, "ClearDataBtn", "Clear Local Data", new Color(0.55f, 0.18f, 0.24f, 0.86f), 12, () =>
            {
                onClearLocalData?.Invoke();
                if (_privacyStatusLabel != null) _privacyStatusLabel.text = "Cleared local notes, calendar & layout JSON. Processing remains 100% local.";
            });

            _privacyStatusLabel = WindowChromeFactory.CreateTMP(
                "PrivacyAboutInfo",
                scrollContent,
                $"{NexoraTheme.BrandTitle} v{Application.version} · {NexoraTheme.BrandCredit}\nOn-device camera & vision processing · Zero telemetry uploads.",
                11,
                FontStyles.Normal,
                NexoraTheme.TextMuted,
                TextAlignmentOptions.TopLeft);
            _privacyStatusLabel.gameObject.AddComponent<LayoutElement>().preferredHeight = 36f;
            _privacyStatusLabel.raycastTarget = false;
        }

        private static GameObject CreateActionRow(Transform parent, string name, float height)
        {
            var row = WindowChromeFactory.CreateUIObject(name, parent);
            row.AddComponent<LayoutElement>().preferredHeight = height;
            var h = row.AddComponent<HorizontalLayoutGroup>();
            h.spacing = 8f;
            h.childControlWidth = true;
            h.childControlHeight = true;
            h.childForceExpandWidth = true;
            h.childForceExpandHeight = true;
            return row;
        }

        private static GameObject CreateSliderRow(
            Transform parent,
            ProceduralGlassSprites sprites,
            string title,
            string initialDisplay,
            float min,
            float max,
            float initial,
            out TextMeshProUGUI valueLabel,
            UnityEngine.Events.UnityAction<float> onChanged)
        {
            var card = WindowChromeFactory.CreateUIObject($"SliderCard_{title}", parent);
            var bg = card.AddComponent<UnityEngine.UI.Image>();
            bg.sprite = sprites.GlassPanel;
            bg.type = UnityEngine.UI.Image.Type.Sliced;
            bg.color = NexoraTheme.GlassSurfaceCard;
            bg.raycastTarget = false;

            var lbl = WindowChromeFactory.CreateTMP("Title", card.transform, title, 15, FontStyles.Bold, NexoraTheme.TextPrimary, TextAlignmentOptions.TopLeft);
            WindowChromeFactory.StretchFull(lbl.gameObject, new Vector2(14f, 34f), new Vector2(-90f, -8f));
            lbl.raycastTarget = false;

            valueLabel = WindowChromeFactory.CreateTMP("Value", card.transform, initialDisplay, 15, FontStyles.Bold, NexoraTheme.AccentCyan, TextAlignmentOptions.TopRight);
            WindowChromeFactory.StretchFull(valueLabel.gameObject, new Vector2(180f, 34f), new Vector2(-14f, -8f));
            valueLabel.raycastTarget = false;

            var slider = WindowChromeFactory.CreateGlassSlider(card.transform, sprites, "Slider", min, max, initial, NexoraTheme.AccentCyan);
            var sRect = slider.GetComponent<RectTransform>();
            sRect.anchorMin = new Vector2(0f, 0f);
            sRect.anchorMax = new Vector2(1f, 0f);
            sRect.pivot = new Vector2(0.5f, 0f);
            sRect.offsetMin = new Vector2(14f, 8f);
            sRect.offsetMax = new Vector2(-14f, 34f);
            slider.onValueChanged.AddListener(onChanged);
            return card;
        }
    }
}
