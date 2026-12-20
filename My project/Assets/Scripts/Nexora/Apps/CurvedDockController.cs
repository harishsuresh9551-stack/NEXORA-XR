using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Nexora.Core;
using Nexora.Spatial;
using Nexora.UI;

namespace Nexora.Apps
{
    /// <summary>
    /// Bottom curved floating dock inspired by Apple Vision Pro / Meta Quest spatial navigation.
    /// Places curved segmented app pills along a subtle ergonomic spatial arc.
    /// </summary>
    public sealed class CurvedDockController : MonoBehaviour
    {
        private readonly Dictionary<string, (UnityEngine.UI.Image bg, UnityEngine.UI.Image indicator)> _dockItems =
            new Dictionary<string, (UnityEngine.UI.Image, UnityEngine.UI.Image)>();

        private CanvasGroup _dockCanvasGroup;

        public void BuildDock(
            Transform parent,
            Camera worldCamera,
            ProceduralGlassSprites sprites,
            NexoraAudioSynth audio,
            (string id, string shortLabel, Color accent, Action onTap)[] items)
        {
            var dockRoot = gameObject;
            dockRoot.transform.SetParent(parent, false);
            dockRoot.transform.localPosition = new Vector3(0f, -0.44f, -0.08f);
            dockRoot.transform.localRotation = Quaternion.Euler(14f, 0f, 0f);
            dockRoot.transform.localScale = Vector3.one * 0.001f;

            _dockCanvasGroup = dockRoot.AddComponent<CanvasGroup>();

            // Arrange curved floating pill pods along a smooth spatial arc (radius = 1.35m relative curvature)
            int count = items.Length;
            float spacing = count > 12 ? 78f : (count > 8 ? 93f : 128f);
            float podWidth = count > 12 ? 72f : (count > 8 ? 85f : 116f);
            float podHeight = count > 8 ? 76f : 84f;
            float fontSize = count > 12 ? 12f : (count > 8 ? 13f : 17f);
            float totalWidth = (count - 1) * spacing;

            for (int i = 0; i < count; i++)
            {
                var item = items[i];
                float normalized = count > 1 ? (i / (float)(count - 1)) * 2f - 1f : 0f;
                float x = -totalWidth * 0.5f + i * spacing;
                float curveZ = -(1f - normalized * normalized) * 48f;
                float curveYaw = normalized * -13f;

                var podGo = new GameObject($"DockPod_{item.id}", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
                podGo.transform.SetParent(dockRoot.transform, false);
                var canvas = podGo.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.WorldSpace;
                canvas.worldCamera = worldCamera;
                canvas.overrideSorting = true;
                canvas.sortingOrder = 18;

                var rect = podGo.GetComponent<RectTransform>();
                rect.sizeDelta = new Vector2(podWidth, podHeight);
                rect.localPosition = new Vector3(x, 0f, curveZ);
                rect.localRotation = Quaternion.Euler(0f, curveYaw, 0f);

                // Subtle shadow behind pod
                var shadow = WindowChromeFactory.CreateUIObject("Shadow", podGo.transform);
                WindowChromeFactory.StretchFull(shadow, new Vector2(-12f, -14f), new Vector2(12f, 10f));
                var shadowImg = shadow.AddComponent<UnityEngine.UI.Image>();
                shadowImg.sprite = sprites.SoftShadow;
                shadowImg.type = UnityEngine.UI.Image.Type.Sliced;
                shadowImg.color = NexoraTheme.SoftShadowColor;
                shadowImg.raycastTarget = false;

                var bgImg = podGo.AddComponent<UnityEngine.UI.Image>();
                bgImg.sprite = sprites.GlassPill;
                bgImg.type = UnityEngine.UI.Image.Type.Sliced;
                bgImg.color = NexoraTheme.GlassDockBase;

                var rim = WindowChromeFactory.CreateUIObject("Rim", podGo.transform);
                WindowChromeFactory.StretchFull(rim, Vector2.zero, Vector2.zero);
                var rimImg = rim.AddComponent<UnityEngine.UI.Image>();
                rimImg.sprite = sprites.SpecularOutline;
                rimImg.type = UnityEngine.UI.Image.Type.Sliced;
                rimImg.color = NexoraTheme.GlassBorderSpec;
                rimImg.raycastTarget = false;

                var btn = podGo.AddComponent<UnityEngine.UI.Button>();
                WindowChromeFactory.ConfigureButtonColors(btn, NexoraTheme.GlassDockBase, NexoraTheme.ButtonHighlight);
                var action = item.onTap;
                btn.onClick.AddListener(() =>
                {
                    audio?.PlayWindowToggle();
                    action?.Invoke();
                });

                var dot = WindowChromeFactory.CreateUIObject("Dot", podGo.transform);
                var dotRect = dot.GetComponent<RectTransform>();
                dotRect.anchorMin = new Vector2(0.5f, 1f);
                dotRect.anchorMax = new Vector2(0.5f, 1f);
                dotRect.pivot = new Vector2(0.5f, 1f);
                dotRect.anchoredPosition = new Vector2(0f, -12f);
                dotRect.sizeDelta = new Vector2(28f, 8f);
                var dotImg = dot.AddComponent<UnityEngine.UI.Image>();
                dotImg.sprite = sprites.GlassPill;
                dotImg.type = UnityEngine.UI.Image.Type.Sliced;
                dotImg.color = new Color(item.accent.r, item.accent.g, item.accent.b, 0.35f);
                dotImg.raycastTarget = false;

                var label = WindowChromeFactory.CreateTMP("Label", podGo.transform, item.shortLabel, fontSize, FontStyles.Bold, NexoraTheme.TextPrimary, TextAlignmentOptions.Center);
                label.textWrappingMode = TextWrappingModes.NoWrap;
                WindowChromeFactory.StretchFull(label.gameObject, new Vector2(4f, 10f), new Vector2(-4f, -24f));
                label.raycastTarget = false;

                _dockItems[item.id] = (bgImg, dotImg);
            }
        }

        public void SyncWindowState(string id, SpatialWindowState state)
        {
            if (!_dockItems.TryGetValue(id, out var entry)) return;
            entry.indicator.color = state == SpatialWindowState.Open
                ? NexoraTheme.AccentCyan
                : (state == SpatialWindowState.Minimized ? NexoraTheme.AccentAmber : new Color(0.5f, 0.6f, 0.75f, 0.32f));
        }

        public void SetOpacity(float opacity)
        {
            foreach (var kvp in _dockItems)
            {
                Color c = NexoraTheme.GlassDockBase;
                c.a = Mathf.Clamp(opacity, 0.4f, 0.96f);
                kvp.Value.bg.color = c;
            }
        }

        public bool IsVisible => gameObject.activeSelf && (_dockCanvasGroup == null || _dockCanvasGroup.alpha > 0.1f);

        public void ToggleVisible() => SetVisible(!IsVisible);

        public void SetWorldCamera(Camera worldCamera)
        {
            if (worldCamera == null) return;
            foreach (var kvp in _dockItems)
            {
                if (kvp.Value.bg == null) continue;
                var canvas = kvp.Value.bg.GetComponent<Canvas>();
                if (canvas != null) canvas.worldCamera = worldCamera;
            }
        }

        public void SetVisible(bool visible)
        {
            if (_dockCanvasGroup != null)
            {
                _dockCanvasGroup.alpha = visible ? 1f : 0f;
                _dockCanvasGroup.interactable = visible;
                _dockCanvasGroup.blocksRaycasts = visible;
            }
            gameObject.SetActive(visible);
        }
    }
}
