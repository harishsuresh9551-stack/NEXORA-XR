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
            Action onTogglePlanes,
            Action onSmartArrange = null,
            Action onToggleVrMode = null)
        {
            var header = WindowChromeFactory.CreateTMP("AppsHeader", contentRoot, "SPATIAL APPLICATIONS", 13, FontStyles.Bold, NexoraTheme.TextMuted, TextAlignmentOptions.MidlineLeft);
            var hdrRect = header.rectTransform;
            hdrRect.anchorMin = new Vector2(0f, 1f);
            hdrRect.anchorMax = new Vector2(1f, 1f);
            hdrRect.pivot = new Vector2(0.5f, 1f);
            hdrRect.offsetMin = new Vector2(8f, -26f);
            hdrRect.offsetMax = new Vector2(-8f, -4f);
            header.raycastTarget = false;

            // Scrollable application catalog (accommodates all 9 spatial apps comfortably)
            var (_, listContent) = WindowChromeFactory.CreateGlassScrollView(contentRoot, sprites, "LauncherAppsScroll");
            var srRect = listContent.parent.parent.GetComponent<RectTransform>();
            srRect.anchorMin = new Vector2(0f, 0f);
            srRect.anchorMax = new Vector2(1f, 1f);
            srRect.offsetMin = new Vector2(4f, 178f);
            srRect.offsetMax = new Vector2(-4f, -28f);

            var vlg = listContent.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 7f;
            vlg.padding = new RectOffset(4, 4, 4, 4);
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            var csf = listContent.gameObject.AddComponent<ContentSizeFitter>();
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            foreach (var app in apps)
            {
                CreateAppRow(listContent, sprites, audio, app.id, app.title, app.subtitle, app.accent, app.onSelect);
            }

            // Fixed bottom Mixed Reality Action Controls
            var mrDock = WindowChromeFactory.CreateUIObject("MrControlsDock", contentRoot);
            var mrRect = mrDock.GetComponent<RectTransform>();
            mrRect.anchorMin = new Vector2(0f, 0f);
            mrRect.anchorMax = new Vector2(1f, 0f);
            mrRect.pivot = new Vector2(0.5f, 0f);
            mrRect.offsetMin = new Vector2(4f, 4f);
            mrRect.offsetMax = new Vector2(-4f, 172f);

            var mrVlg = mrDock.AddComponent<VerticalLayoutGroup>();
            mrVlg.spacing = 6f;
            mrVlg.padding = new RectOffset(4, 4, 2, 2);
            mrVlg.childControlWidth = true;
            mrVlg.childControlHeight = true;
            mrVlg.childForceExpandWidth = true;
            mrVlg.childForceExpandHeight = false;

            var envHeader = WindowChromeFactory.CreateTMP("EnvHeader", mrDock.transform, "MIXED REALITY CONTROLS", 12, FontStyles.Bold, NexoraTheme.TextMuted, TextAlignmentOptions.MidlineLeft);
            envHeader.gameObject.AddComponent<LayoutElement>().preferredHeight = 18f;
            envHeader.raycastTarget = false;

            var anchorBtn = WindowChromeFactory.CreateGlassButton(mrDock.transform, sprites, audio, "DropAnchorBtn", "Pin Workspace Anchor", new Color(0.14f, 0.24f, 0.42f, 0.88f), 14, () => onAnchorDrop?.Invoke());
            anchorBtn.gameObject.AddComponent<LayoutElement>().preferredHeight = 36f;

            var rowA = WindowChromeFactory.CreateUIObject("MrRowA", mrDock.transform);
            rowA.AddComponent<LayoutElement>().preferredHeight = 36f;
            var ha = rowA.AddComponent<HorizontalLayoutGroup>();
            ha.spacing = 6f; ha.childControlWidth = true; ha.childControlHeight = true; ha.childForceExpandWidth = true; ha.childForceExpandHeight = true;
            WindowChromeFactory.CreateGlassButton(rowA.transform, sprites, audio, "RecenterBtn", "Recenter", NexoraTheme.ButtonNormal, 13, () => onRecenter?.Invoke());
            WindowChromeFactory.CreateGlassButton(rowA.transform, sprites, audio, "ArrangeBtn", "Arrange Grid", NexoraTheme.ButtonNormal, 13, () => onSmartArrange?.Invoke());

            var rowB = WindowChromeFactory.CreateUIObject("MrRowB", mrDock.transform);
            rowB.AddComponent<LayoutElement>().preferredHeight = 36f;
            var hb = rowB.AddComponent<HorizontalLayoutGroup>();
            hb.spacing = 6f; hb.childControlWidth = true; hb.childControlHeight = true; hb.childForceExpandWidth = true; hb.childForceExpandHeight = true;
            WindowChromeFactory.CreateGlassButton(rowB.transform, sprites, audio, "PlanesToggleBtn", "AR Planes", NexoraTheme.ButtonNormal, 13, () => onTogglePlanes?.Invoke());
            WindowChromeFactory.CreateGlassButton(rowB.transform, sprites, audio, "VrModeLauncherBtn", "VR Mode", new Color(0.28f, 0.36f, 0.66f, 0.90f), 13, () => onToggleVrMode?.Invoke());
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
            go.AddComponent<LayoutElement>().preferredHeight = 56f;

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

            var titleTmp = WindowChromeFactory.CreateTMP("Title", go.transform, title, 16, FontStyles.Bold, NexoraTheme.TextPrimary, TextAlignmentOptions.BottomLeft);
            var tRect = titleTmp.rectTransform;
            tRect.anchorMin = new Vector2(0f, 0.5f);
            tRect.anchorMax = new Vector2(1f, 1f);
            tRect.offsetMin = new Vector2(34f, 0f);
            tRect.offsetMax = new Vector2(-78f, -4f);
            titleTmp.raycastTarget = false;

            var subTmp = WindowChromeFactory.CreateTMP("Subtitle", go.transform, subtitle, 12, FontStyles.Normal, NexoraTheme.TextMuted, TextAlignmentOptions.TopLeft);
            var sRect = subTmp.rectTransform;
            sRect.anchorMin = new Vector2(0f, 0f);
            sRect.anchorMax = new Vector2(1f, 0.5f);
            sRect.offsetMin = new Vector2(34f, 4f);
            sRect.offsetMax = new Vector2(-78f, 0f);
            subTmp.raycastTarget = false;

            var stateTmp = WindowChromeFactory.CreateTMP("State", go.transform, "Closed", 12, FontStyles.Bold, NexoraTheme.TextSecondary, TextAlignmentOptions.MidlineRight);
            var stRect = stateTmp.rectTransform;
            stRect.anchorMin = new Vector2(1f, 0f);
            stRect.anchorMax = new Vector2(1f, 1f);
            stRect.pivot = new Vector2(1f, 0.5f);
            stRect.offsetMin = new Vector2(-74f, 0f);
            stRect.offsetMax = new Vector2(-12f, 0f);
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
