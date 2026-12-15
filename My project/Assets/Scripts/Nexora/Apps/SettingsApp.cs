using System;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Nexora.Core;
using Nexora.UI;
using Nexora.XR;

namespace Nexora.Apps
{
    /// <summary>
    /// Persistent spatial Settings window controlling glass opacity, workspace scale,
    /// target FPS, AR surface visualization, sound feedback, and workspace recenter/reset.
    /// </summary>
    public sealed class SettingsApp : MonoBehaviour
    {
        private TextMeshProUGUI _opacityVal;
        private TextMeshProUGUI _scaleVal;
        private TextMeshProUGUI _distanceVal;
        private TextMeshProUGUI _fpsBtnLabel;
        private TextMeshProUGUI _planesBtnLabel;
        private TextMeshProUGUI _snapBtnLabel;
        private TextMeshProUGUI _soundBtnLabel;

        private bool _showPlanes;
        private bool _snapToSurface;
        private bool _soundFx;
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
            Action<float> onDistanceChanged = null)
        {
            float initOpacity = NexoraTheme.DefaultGlassOpacity;
            float initScale = NexoraTheme.DefaultWorkspaceScale;
            float initDist = NexoraTheme.DefaultWorkspaceDistance;
            _targetFps = NexoraTheme.DefaultTargetFps;
            _showPlanes = NexoraTheme.DefaultShowPlanes;
            _snapToSurface = NexoraTheme.DefaultSnapToSurface;
            _soundFx = NexoraTheme.DefaultSoundFx;

            var stack = WindowChromeFactory.CreateUIObject("SettingsStack", contentRoot);
            WindowChromeFactory.StretchFull(stack, new Vector2(6f, 6f), new Vector2(-6f, -6f));
            var vlg = stack.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 6f;
            vlg.padding = new RectOffset(4, 4, 4, 4);
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            // Glass Opacity Slider
            var opCard = CreateSliderRow(stack.transform, sprites, "Glass Translucency", $"{Mathf.RoundToInt(initOpacity * 100)}%", 0.40f, 0.95f, initOpacity, out _opacityVal, val =>
            {
                PlayerPrefs.SetFloat(NexoraTheme.PrefGlassOpacity, val);
                PlayerPrefs.Save();
                if (_opacityVal != null) _opacityVal.text = $"{Mathf.RoundToInt(val * 100)}%";
                onOpacityChanged?.Invoke(val);
            });
            opCard.AddComponent<LayoutElement>().preferredHeight = 54f;

            // Workspace Scale Slider
            var scCard = CreateSliderRow(stack.transform, sprites, "Spatial Window Scale", $"{Mathf.RoundToInt(initScale * 100)}%", 0.70f, 1.35f, initScale, out _scaleVal, val =>
            {
                PlayerPrefs.SetFloat(NexoraTheme.PrefWorkspaceScale, val);
                PlayerPrefs.Save();
                if (_scaleVal != null) _scaleVal.text = $"{Mathf.RoundToInt(val * 100)}%";
                onScaleChanged?.Invoke(val);
            });
            scCard.AddComponent<LayoutElement>().preferredHeight = 54f;

            // Workspace Distance Slider (0.90m - 2.60m)
            var distCard = CreateSliderRow(stack.transform, sprites, "Workspace Distance", $"{initDist:0.00} m", 0.90f, 2.60f, initDist, out _distanceVal, val =>
            {
                PlayerPrefs.SetFloat(NexoraTheme.PrefWorkspaceDistance, val);
                PlayerPrefs.Save();
                if (_distanceVal != null) _distanceVal.text = $"{val:0.00} m";
                arEnv?.SetWorkspaceDistance(val);
                onDistanceChanged?.Invoke(val);
            });
            distCard.AddComponent<LayoutElement>().preferredHeight = 54f;

            // Toggles Row 1
            var toggleRow1 = WindowChromeFactory.CreateUIObject("ToggleRow1", stack.transform);
            toggleRow1.AddComponent<LayoutElement>().preferredHeight = 38f;
            var h1 = toggleRow1.AddComponent<HorizontalLayoutGroup>();
            h1.spacing = 8f;
            h1.childControlWidth = true;
            h1.childControlHeight = true;
            h1.childForceExpandWidth = true;
            h1.childForceExpandHeight = true;

            var fpsBtn = WindowChromeFactory.CreateGlassButton(toggleRow1.transform, sprites, audio, "FpsBtn", $"Target: {_targetFps} FPS", NexoraTheme.ButtonNormal, 14, () =>
            {
                _targetFps = _targetFps >= 60 ? 30 : 60;
                Application.targetFrameRate = _targetFps;
                PlayerPrefs.SetInt(NexoraTheme.PrefTargetFps, _targetFps);
                PlayerPrefs.Save();
                if (_fpsBtnLabel != null) _fpsBtnLabel.text = $"Target: {_targetFps} FPS";
            });
            _fpsBtnLabel = fpsBtn.GetComponentInChildren<TextMeshProUGUI>();

            var planesBtn = WindowChromeFactory.CreateGlassButton(toggleRow1.transform, sprites, audio, "PlanesBtn", $"AR Planes: {(_showPlanes ? "ON" : "OFF")}", NexoraTheme.ButtonNormal, 14, () =>
            {
                _showPlanes = !_showPlanes;
                PlayerPrefs.SetInt(NexoraTheme.PrefShowPlanes, _showPlanes ? 1 : 0);
                PlayerPrefs.Save();
                arEnv?.SetPlaneVisualization(_showPlanes);
                if (_planesBtnLabel != null) _planesBtnLabel.text = $"AR Planes: {(_showPlanes ? "ON" : "OFF")}";
            });
            _planesBtnLabel = planesBtn.GetComponentInChildren<TextMeshProUGUI>();

            // Toggles Row 2
            var toggleRow2 = WindowChromeFactory.CreateUIObject("ToggleRow2", stack.transform);
            toggleRow2.AddComponent<LayoutElement>().preferredHeight = 38f;
            var h2 = toggleRow2.AddComponent<HorizontalLayoutGroup>();
            h2.spacing = 8f;
            h2.childControlWidth = true;
            h2.childControlHeight = true;
            h2.childForceExpandWidth = true;
            h2.childForceExpandHeight = true;

            var snapBtn = WindowChromeFactory.CreateGlassButton(toggleRow2.transform, sprites, audio, "SnapBtn", $"Surface Snap: {(_snapToSurface ? "ON" : "OFF")}", NexoraTheme.ButtonNormal, 14, () =>
            {
                _snapToSurface = !_snapToSurface;
                PlayerPrefs.SetInt(NexoraTheme.PrefSnapToSurface, _snapToSurface ? 1 : 0);
                PlayerPrefs.Save();
                arEnv?.SetSnapToSurfaces(_snapToSurface);
                if (_snapBtnLabel != null) _snapBtnLabel.text = $"Surface Snap: {(_snapToSurface ? "ON" : "OFF")}";
            });
            _snapBtnLabel = snapBtn.GetComponentInChildren<TextMeshProUGUI>();

            var soundBtn = WindowChromeFactory.CreateGlassButton(toggleRow2.transform, sprites, audio, "SoundBtn", $"UI Audio: {(_soundFx ? "ON" : "OFF")}", NexoraTheme.ButtonNormal, 14, () =>
            {
                _soundFx = !_soundFx;
                if (audio != null) audio.SoundEnabled = _soundFx;
                PlayerPrefs.SetInt(NexoraTheme.PrefSoundFx, _soundFx ? 1 : 0);
                PlayerPrefs.Save();
                if (_soundBtnLabel != null) _soundBtnLabel.text = $"UI Audio: {(_soundFx ? "ON" : "OFF")}";
            });
            _soundBtnLabel = soundBtn.GetComponentInChildren<TextMeshProUGUI>();

            // Workspace Actions Row
            var actRow = WindowChromeFactory.CreateUIObject("SpaceRow", stack.transform);
            actRow.AddComponent<LayoutElement>().preferredHeight = 40f;
            var h3 = actRow.AddComponent<HorizontalLayoutGroup>();
            h3.spacing = 8f;
            h3.childControlWidth = true;
            h3.childControlHeight = true;
            h3.childForceExpandWidth = true;
            h3.childForceExpandHeight = true;

            WindowChromeFactory.CreateGlassButton(actRow.transform, sprites, audio, "RecenterBtn", "Recenter View", new Color(0.16f, 0.56f, 0.78f, 0.90f), 15, () => onRecenter?.Invoke());
            WindowChromeFactory.CreateGlassButton(actRow.transform, sprites, audio, "ResetBtn", "Reset Spatial Layout", new Color(0.45f, 0.24f, 0.58f, 0.88f), 15, () => onResetSpace?.Invoke());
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
