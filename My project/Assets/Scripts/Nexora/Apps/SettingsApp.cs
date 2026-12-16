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
        private TextMeshProUGUI _privacyStatusLabel;

        private bool _showPlanes;
        private bool _snapToSurface;
        private bool _windowSnap;
        private bool _mirrorHand;
        private bool _soundFx;
        private bool _depthOcc;
        private bool _autoAssist;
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
            Action onClearLocalData = null)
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
            var actRow = CreateActionRow(scrollContent, "SpaceRow", 42f);
            WindowChromeFactory.CreateGlassButton(actRow.transform, sprites, audio, "RecenterBtn", "Recenter", new Color(0.16f, 0.56f, 0.78f, 0.90f), 13, () => onRecenter?.Invoke());
            WindowChromeFactory.CreateGlassButton(actRow.transform, sprites, audio, "VrModeBtn", "SBS VR (Exp)", new Color(0.28f, 0.38f, 0.68f, 0.92f), 13, () => onToggleVrMode?.Invoke());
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
