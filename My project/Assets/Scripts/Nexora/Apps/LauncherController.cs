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
    /// Left-side floating curved application launcher and quick spatial action panel.
    /// </summary>
    public sealed class LauncherController : MonoBehaviour
    {
        private readonly Dictionary<string, (UnityEngine.UI.Image bg, TextMeshProUGUI status)> _items =
            new Dictionary<string, (UnityEngine.UI.Image, TextMeshProUGUI)>();

        public void BuildUI(
            RectTransform contentRoot,
            ProceduralGlassSprites sprites,
            NexoraAudioSynth audio,
            (string id, string title, string subtitle, Color accent, Action onSelect)[] apps,
            Action onAnchorDrop,
            Action onRecenter,
            Action onTogglePlanes)
        {
            var stack = WindowChromeFactory.CreateUIObject("LauncherStack", contentRoot);
            WindowChromeFactory.StretchFull(stack, new Vector2(4f, 4f), new Vector2(-4f, -4f));

            var vlg = stack.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 10f;
            vlg.padding = new RectOffset(4, 4, 4, 4);
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            var section = WindowChromeFactory.CreateTMP("AppsHeader", stack.transform, "SPATIAL APPLICATIONS", 13, FontStyles.Bold, NexoraTheme.TextMuted, TextAlignmentOptions.MidlineLeft);
            var secLe = section.gameObject.AddComponent<LayoutElement>();
            secLe.preferredHeight = 22f;
            section.raycastTarget = false;

            foreach (var app in apps)
            {
                CreateAppRow(stack.transform, sprites, audio, app.id, app.title, app.subtitle, app.accent, app.onSelect);
            }

            var envHeader = WindowChromeFactory.CreateTMP("EnvHeader", stack.transform, "MIXED REALITY CONTROLS", 13, FontStyles.Bold, NexoraTheme.TextMuted, TextAlignmentOptions.MidlineLeft);
            var envLe = envHeader.gameObject.AddComponent<LayoutElement>();
            envLe.preferredHeight = 26f;
            envHeader.raycastTarget = false;

            var anchorBtn = WindowChromeFactory.CreateGlassButton(stack.transform, sprites, audio, "DropAnchorBtn", "Pin Workspace Anchor", new Color(0.14f, 0.24f, 0.42f, 0.88f), 15, () => onAnchorDrop?.Invoke());
            anchorBtn.gameObject.AddComponent<LayoutElement>().preferredHeight = 46f;

            var recenterBtn = WindowChromeFactory.CreateGlassButton(stack.transform, sprites, audio, "RecenterBtn", "Recenter Spatial Hub", NexoraTheme.ButtonNormal, 15, () => onRecenter?.Invoke());
            recenterBtn.gameObject.AddComponent<LayoutElement>().preferredHeight = 46f;

            var planesBtn = WindowChromeFactory.CreateGlassButton(stack.transform, sprites, audio, "PlanesToggleBtn", "Toggle AR Plane Mesh", NexoraTheme.ButtonNormal, 15, () => onTogglePlanes?.Invoke());
            planesBtn.gameObject.AddComponent<LayoutElement>().preferredHeight = 46f;
        }

        private void CreateAppRow(
            Transform parent,
            ProceduralGlassSprites sprites,
            NexoraAudioSynth audio,
            string id,
            string title,
            string subtitle,
            Color accent,
            Action onSelect)
        {
            var go = WindowChromeFactory.CreateUIObject($"Launch_{id}", parent);
            go.AddComponent<LayoutElement>().preferredHeight = 68f;

            var bg = go.AddComponent<UnityEngine.UI.Image>();
            bg.sprite = sprites.GlassPanel;
            bg.type = UnityEngine.UI.Image.Type.Sliced;
            bg.color = NexoraTheme.GlassSurfaceCard;

            var btn = go.AddComponent<UnityEngine.UI.Button>();
            WindowChromeFactory.ConfigureButtonColors(btn, NexoraTheme.GlassSurfaceCard, NexoraTheme.ButtonHighlight);
            btn.onClick.AddListener(() =>
            {
                audio?.PlayTap();
                onSelect?.Invoke();
            });

            var badge = WindowChromeFactory.CreateUIObject("AccentDot", go.transform);
            var bRect = badge.GetComponent<RectTransform>();
            bRect.anchorMin = new Vector2(0f, 0.5f);
            bRect.anchorMax = new Vector2(0f, 0.5f);
            bRect.pivot = new Vector2(0f, 0.5f);
            bRect.anchoredPosition = new Vector2(14f, 0f);
            bRect.sizeDelta = new Vector2(12f, 34f);
            var bImg = badge.AddComponent<UnityEngine.UI.Image>();
            bImg.sprite = sprites.GlassPill;
            bImg.type = UnityEngine.UI.Image.Type.Sliced;
            bImg.color = accent;
            bImg.raycastTarget = false;

            var titleTmp = WindowChromeFactory.CreateTMP("Title", go.transform, title, 18, FontStyles.Bold, NexoraTheme.TextPrimary, TextAlignmentOptions.BottomLeft);
            var tRect = titleTmp.rectTransform;
            tRect.anchorMin = new Vector2(0f, 0.5f);
            tRect.anchorMax = new Vector2(1f, 1f);
            tRect.offsetMin = new Vector2(36f, 0f);
            tRect.offsetMax = new Vector2(-88f, -6f);
            titleTmp.raycastTarget = false;

            var subTmp = WindowChromeFactory.CreateTMP("Subtitle", go.transform, subtitle, 13, FontStyles.Normal, NexoraTheme.TextMuted, TextAlignmentOptions.TopLeft);
            var sRect = subTmp.rectTransform;
            sRect.anchorMin = new Vector2(0f, 0f);
            sRect.anchorMax = new Vector2(1f, 0.5f);
            sRect.offsetMin = new Vector2(36f, 6f);
            sRect.offsetMax = new Vector2(-88f, 0f);
            subTmp.raycastTarget = false;

            var stateTmp = WindowChromeFactory.CreateTMP("State", go.transform, "Closed", 13, FontStyles.Bold, NexoraTheme.TextSecondary, TextAlignmentOptions.MidlineRight);
            var stRect = stateTmp.rectTransform;
            stRect.anchorMin = new Vector2(1f, 0f);
            stRect.anchorMax = new Vector2(1f, 1f);
            stRect.pivot = new Vector2(1f, 0.5f);
            stRect.offsetMin = new Vector2(-84f, 0f);
            stRect.offsetMax = new Vector2(-14f, 0f);
            stateTmp.raycastTarget = false;

            _items[id] = (bg, stateTmp);
        }

        public void SyncWindowState(string id, SpatialWindowState state)
        {
            if (!_items.TryGetValue(id, out var item)) return;
            item.status.text = state switch
            {
                SpatialWindowState.Open => "Active",
                SpatialWindowState.Minimized => "Dock",
                _ => "Open"
            };
            item.status.color = state == SpatialWindowState.Open ? NexoraTheme.AccentEmerald : NexoraTheme.TextSecondary;
            item.bg.color = state == SpatialWindowState.Open
                ? new Color(0.14f, 0.24f, 0.42f, 0.88f)
                : NexoraTheme.GlassSurfaceCard;
        }
    }
}
