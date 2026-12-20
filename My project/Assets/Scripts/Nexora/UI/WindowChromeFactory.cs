using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Nexora.Core;
using Nexora.Spatial;

namespace Nexora.UI
{
    public struct ChromeWindowResult
    {
        public SpatialWindow Window;
        public RectTransform ContentRoot;
        public TextMeshProUGUI TitleLabel;
    }

    /// <summary>
    /// Builds consistent VisionOS / Meta Quest translucent spatial glass windows with rounded corners,
    /// soft shadow halos, subtle specular rim borders, top drag chrome, rotate/resize/minimize/close controls,
    /// and a bottom spatial grab pill.
    /// </summary>
    public static class WindowChromeFactory
    {
        public static ChromeWindowResult CreateWindow(
            Transform parent,
            ProceduralGlassSprites sprites,
            NexoraAudioSynth audio,
            string id,
            string title,
            Vector2 pixelSize,
            float worldMetersPerPixel,
            Vector3 localPos,
            Quaternion localRot,
            bool startOpen,
            bool allowClose)
        {
            var go = new GameObject($"Win_{id}", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup), typeof(GraphicRaycaster));
            go.transform.SetParent(parent, false);

            // Soft drop shadow halo behind panel
            var shadowGo = CreateUIObject("SoftShadow", go.transform);
            StretchFull(shadowGo, new Vector2(-28f, -32f), new Vector2(28f, 24f));
            var shadowImg = shadowGo.AddComponent<UnityEngine.UI.Image>();
            shadowImg.sprite = sprites.SoftShadow;
            shadowImg.type = UnityEngine.UI.Image.Type.Sliced;
            shadowImg.color = NexoraTheme.SoftShadowColor;
            shadowImg.raycastTarget = false;

            // Translucent dark glass base
            var bodyGo = CreateUIObject("GlassBody", go.transform);
            StretchFull(bodyGo, Vector2.zero, Vector2.zero);
            var bodyImg = bodyGo.AddComponent<UnityEngine.UI.Image>();
            bodyImg.sprite = sprites.GlassPanel;
            bodyImg.type = UnityEngine.UI.Image.Type.Sliced;
            bodyImg.color = NexoraTheme.GlassDarkBase;

            // Subtle specular rim highlight outline
            var borderGo = CreateUIObject("SpecularRim", go.transform);
            StretchFull(borderGo, Vector2.zero, Vector2.zero);
            var borderImg = borderGo.AddComponent<UnityEngine.UI.Image>();
            borderImg.sprite = sprites.SpecularOutline;
            borderImg.type = UnityEngine.UI.Image.Type.Sliced;
            borderImg.color = NexoraTheme.GlassBorderSpec;
            borderImg.raycastTarget = false;

            // Header bar (draggable)
            var headerGo = CreateUIObject("HeaderBar", go.transform);
            var headerRect = headerGo.GetComponent<RectTransform>();
            headerRect.anchorMin = new Vector2(0f, 1f);
            headerRect.anchorMax = new Vector2(1f, 1f);
            headerRect.pivot = new Vector2(0.5f, 1f);
            headerRect.offsetMin = new Vector2(10f, -64f);
            headerRect.offsetMax = new Vector2(-10f, -10f);
            var headerBg = headerGo.AddComponent<UnityEngine.UI.Image>();
            headerBg.sprite = sprites.GlassPanel;
            headerBg.type = UnityEngine.UI.Image.Type.Sliced;
            headerBg.color = NexoraTheme.GlassHeaderFill;

            bool hasDepthButtons = pixelSize.x >= 500f;
            int btnCount = 5 + (allowClose ? 1 : 0) + (hasDepthButtons ? 3 : 0);
            float reservedRight = btnCount * 34f + 22f;

            var titleTmp = CreateTMP("Title", headerGo.transform, title, 20, FontStyles.Bold, NexoraTheme.TextPrimary, TextAlignmentOptions.MidlineLeft);
            var titleRect = titleTmp.rectTransform;
            titleRect.anchorMin = new Vector2(0f, 0f);
            titleRect.anchorMax = new Vector2(1f, 1f);
            titleRect.offsetMin = new Vector2(18f, 0f);
            titleRect.offsetMax = new Vector2(-reservedRight, 0f);
            titleTmp.textWrappingMode = TextWrappingModes.NoWrap;
            titleTmp.overflowMode = TextOverflowModes.Ellipsis;
            titleTmp.enableAutoSizing = true;
            titleTmp.fontSizeMin = 13f;
            titleTmp.fontSizeMax = 20f;
            titleTmp.raycastTarget = false;

            // Scale feedback badge
            var badgeTmp = CreateTMP("ScaleBadge", headerGo.transform, "100%", 13, FontStyles.Bold, NexoraTheme.AccentCyan, TextAlignmentOptions.Center);
            var badgeRect = badgeTmp.rectTransform;
            badgeRect.anchorMin = new Vector2(1f, 0.5f);
            badgeRect.anchorMax = new Vector2(1f, 0.5f);
            badgeRect.pivot = new Vector2(1f, 0.5f);
            badgeRect.anchoredPosition = new Vector2(-reservedRight + 4f, 0f);
            badgeRect.sizeDelta = new Vector2(92f, 28f);
            badgeTmp.raycastTarget = false;
            badgeTmp.gameObject.SetActive(false);

            // Attach SpatialWindow before wiring button handlers
            var win = go.AddComponent<SpatialWindow>();
            win.InitializeWindow(
                id, title, startOpen, allowClose, pixelSize, worldMetersPerPixel,
                localPos, localRot, bodyImg, borderImg, shadowImg, badgeTmp);

            var bodyDrag = bodyGo.AddComponent<SpatialDragHandle>();
            bodyDrag.TargetWindow = win;
            bodyDrag.Kind = SpatialInteractionKind.Move;

            var headerDrag = headerGo.AddComponent<SpatialDragHandle>();
            headerDrag.TargetWindow = win;
            headerDrag.Kind = SpatialInteractionKind.Move;

            // Chrome window buttons (Depth, Rotate, S-, +, M, F, -, X) cleanly spaced
            float x = -12f;
            if (allowClose)
            {
                CreateChromeIconButton(headerGo.transform, sprites, audio, "CloseBtn", "X", NexoraTheme.AccentCoral, new Vector2(x, 0f), () => win.CloseWindow());
                x -= 34f;
            }
            CreateChromeIconButton(headerGo.transform, sprites, audio, "MinBtn", "-", NexoraTheme.TextSecondary, new Vector2(x, 0f), () => win.MinimizeWindow());
            x -= 34f;
            var followBtn = CreateChromeIconButton(headerGo.transform, sprites, audio, "FollowBtn", "F", NexoraTheme.TextSecondary, new Vector2(x, 0f), () => win.ToggleViewFollow());
            x -= 34f;
            UnityEngine.UI.Button maxBtn = null;
            if (hasDepthButtons)
            {
                maxBtn = CreateChromeIconButton(headerGo.transform, sprites, audio, "MaxBtn", "M", NexoraTheme.AccentCyan, new Vector2(x, 0f), () => win.ToggleMaximize());
                x -= 34f;
            }
            CreateChromeIconButton(headerGo.transform, sprites, audio, "ScaleUpBtn", "+", NexoraTheme.AccentCyan, new Vector2(x, 0f), () => win.StepScale(0.12f));
            x -= 34f;
            CreateChromeIconButton(headerGo.transform, sprites, audio, "ScaleDnBtn", "S-", NexoraTheme.TextSecondary, new Vector2(x, 0f), () => win.StepScale(-0.12f));
            x -= 34f;
            var rotBtn = CreateChromeIconButton(headerGo.transform, sprites, audio, "RotateBtn", "R", NexoraTheme.AccentPurple, new Vector2(x, 0f), () => win.ApplySpatialRotationDelta(15f));
            var rotDrag = rotBtn.gameObject.AddComponent<SpatialDragHandle>();
            rotDrag.TargetWindow = win;
            rotDrag.Kind = SpatialInteractionKind.Rotate;

            if (hasDepthButtons)
            {
                x -= 34f;
                CreateChromeIconButton(headerGo.transform, sprites, audio, "PushBtn", "D+", NexoraTheme.ButtonHighlight, new Vector2(x, 0f), () => win.AdjustDistance(0.18f));
                x -= 34f;
                CreateChromeIconButton(headerGo.transform, sprites, audio, "PullBtn", "D-", NexoraTheme.ButtonHighlight, new Vector2(x, 0f), () => win.AdjustDistance(-0.18f));
            }
            win.SetChromeControlIndicators(followBtn.GetComponent<UnityEngine.UI.Image>(), maxBtn != null ? maxBtn.GetComponent<UnityEngine.UI.Image>() : null);

            // Main content area
            var contentGo = CreateUIObject("ContentRoot", go.transform);
            var contentRect = contentGo.GetComponent<RectTransform>();
            contentRect.anchorMin = Vector2.zero;
            contentRect.anchorMax = Vector2.one;
            contentRect.offsetMin = new Vector2(18f, 38f);
            contentRect.offsetMax = new Vector2(-18f, -72f);

            // Bottom spatial grab bar (VisionOS-style pill handle) + corner resize handle
            var grabGo = CreateUIObject("GrabPill", go.transform);
            var grabRect = grabGo.GetComponent<RectTransform>();
            grabRect.anchorMin = new Vector2(0.5f, 0f);
            grabRect.anchorMax = new Vector2(0.5f, 0f);
            grabRect.pivot = new Vector2(0.5f, 0f);
            grabRect.anchoredPosition = new Vector2(0f, 10f);
            grabRect.sizeDelta = new Vector2(Mathf.Min(210f, pixelSize.x * 0.34f), 14f);
            var grabImg = grabGo.AddComponent<UnityEngine.UI.Image>();
            grabImg.sprite = sprites.GlassPill;
            grabImg.type = UnityEngine.UI.Image.Type.Sliced;
            grabImg.color = new Color(0.85f, 0.92f, 1.0f, 0.52f);
            var grabHandle = grabGo.AddComponent<SpatialDragHandle>();
            grabHandle.TargetWindow = win;
            grabHandle.Kind = SpatialInteractionKind.Move;

            var cornerGo = CreateUIObject("ResizeCorner", go.transform);
            var cornerRect = cornerGo.GetComponent<RectTransform>();
            cornerRect.anchorMin = new Vector2(1f, 0f);
            cornerRect.anchorMax = new Vector2(1f, 0f);
            cornerRect.pivot = new Vector2(1f, 0f);
            cornerRect.anchoredPosition = new Vector2(-10f, 10f);
            cornerRect.sizeDelta = new Vector2(28f, 28f);
            var cornerImg = cornerGo.AddComponent<UnityEngine.UI.Image>();
            cornerImg.sprite = sprites.Circle;
            cornerImg.color = new Color(NexoraTheme.AccentCyan.r, NexoraTheme.AccentCyan.g, NexoraTheme.AccentCyan.b, 0.38f);
            var resizeHandle = cornerGo.AddComponent<SpatialDragHandle>();
            resizeHandle.TargetWindow = win;
            resizeHandle.Kind = SpatialInteractionKind.Resize;

            return new ChromeWindowResult
            {
                Window = win,
                ContentRoot = contentRect,
                TitleLabel = titleTmp
            };
        }

        public static UnityEngine.UI.Button CreateChromeIconButton(
            Transform parent,
            ProceduralGlassSprites sprites,
            NexoraAudioSynth audio,
            string name,
            string symbol,
            Color tint,
            Vector2 anchoredRightPos,
            UnityEngine.Events.UnityAction onClick)
        {
            var go = CreateUIObject(name, parent);
            var rect = go.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(1f, 0.5f);
            rect.anchorMax = new Vector2(1f, 0.5f);
            rect.pivot = new Vector2(1f, 0.5f);
            rect.anchoredPosition = anchoredRightPos;
            rect.sizeDelta = new Vector2(28f, 28f);

            var img = go.AddComponent<UnityEngine.UI.Image>();
            img.sprite = sprites.Circle;
            img.color = new Color(tint.r * 0.35f, tint.g * 0.35f, tint.b * 0.35f, 0.85f);

            var btn = go.AddComponent<UnityEngine.UI.Button>();
            ConfigureButtonColors(btn, img.color, new Color(tint.r, tint.g, tint.b, 0.65f));
            btn.onClick.AddListener(() =>
            {
                audio?.PlayTap();
                onClick?.Invoke();
            });

            var tmp = CreateTMP("Label", go.transform, symbol, 13, FontStyles.Bold, Color.white, TextAlignmentOptions.Center);
            StretchFull(tmp.gameObject, Vector2.zero, Vector2.zero);
            tmp.raycastTarget = false;
            return btn;
        }

        public static UnityEngine.UI.Button CreateGlassButton(
            Transform parent,
            ProceduralGlassSprites sprites,
            NexoraAudioSynth audio,
            string name,
            string label,
            Color baseColor,
            float fontSize,
            UnityEngine.Events.UnityAction onClick,
            bool singleLineAutoSize = false)
        {
            var go = CreateUIObject(name, parent);
            var img = go.AddComponent<UnityEngine.UI.Image>();
            img.sprite = sprites.GlassPanel;
            img.type = UnityEngine.UI.Image.Type.Sliced;
            img.color = baseColor;

            var btn = go.AddComponent<UnityEngine.UI.Button>();
            ConfigureButtonColors(btn, baseColor, NexoraTheme.ButtonHighlight);
            btn.onClick.AddListener(() =>
            {
                audio?.PlayTap();
                onClick?.Invoke();
            });

            var tmp = CreateTMP("Label", go.transform, label, fontSize, FontStyles.Bold, NexoraTheme.TextPrimary, TextAlignmentOptions.Center);
            StretchFull(tmp.gameObject, new Vector2(6f, 4f), new Vector2(-6f, -4f));
            if (singleLineAutoSize)
            {
                tmp.textWrappingMode = TextWrappingModes.NoWrap;
                tmp.enableAutoSizing = true;
                tmp.fontSizeMin = 9f;
                tmp.fontSizeMax = fontSize;
            }
            tmp.raycastTarget = false;
            return btn;
        }

        public static UnityEngine.UI.Slider CreateGlassSlider(
            Transform parent,
            ProceduralGlassSprites sprites,
            string name,
            float min,
            float max,
            float initial,
            Color fillColor)
        {
            var root = CreateUIObject(name, parent);
            var rootRect = root.GetComponent<RectTransform>();
            rootRect.sizeDelta = new Vector2(240f, 30f);

            var bg = CreateUIObject("Background", root.transform);
            StretchFull(bg, new Vector2(0f, 10f), new Vector2(0f, -10f));
            var bgImg = bg.AddComponent<UnityEngine.UI.Image>();
            bgImg.sprite = sprites.GlassPill;
            bgImg.type = UnityEngine.UI.Image.Type.Sliced;
            bgImg.color = new Color(0.18f, 0.24f, 0.36f, 0.85f);

            var fillArea = CreateUIObject("Fill Area", root.transform);
            StretchFull(fillArea, new Vector2(6f, 10f), new Vector2(-6f, -10f));
            var fill = CreateUIObject("Fill", fillArea.transform);
            StretchFull(fill, Vector2.zero, Vector2.zero);
            var fillImg = fill.AddComponent<UnityEngine.UI.Image>();
            fillImg.sprite = sprites.GlassPill;
            fillImg.type = UnityEngine.UI.Image.Type.Sliced;
            fillImg.color = fillColor;
            fillImg.raycastTarget = false;

            var handleArea = CreateUIObject("Handle Slide Area", root.transform);
            var hAreaRect = handleArea.GetComponent<RectTransform>();
            hAreaRect.anchorMin = new Vector2(0f, 0.5f);
            hAreaRect.anchorMax = new Vector2(1f, 0.5f);
            hAreaRect.pivot = new Vector2(0.5f, 0.5f);
            hAreaRect.offsetMin = new Vector2(12f, -11f);
            hAreaRect.offsetMax = new Vector2(-12f, 11f);
            var handle = CreateUIObject("Handle", handleArea.transform);
            var handleRect = handle.GetComponent<RectTransform>();
            handleRect.sizeDelta = new Vector2(22f, 0f);
            var handleImg = handle.AddComponent<UnityEngine.UI.Image>();
            handleImg.sprite = sprites.Circle;
            handleImg.color = Color.white;

            var slider = root.AddComponent<UnityEngine.UI.Slider>();
            slider.fillRect = fill.GetComponent<RectTransform>();
            slider.handleRect = handleRect;
            slider.targetGraphic = handleImg;
            slider.minValue = min;
            slider.maxValue = max;
            slider.value = initial;
            return slider;
        }

        public static void ConfigureButtonColors(UnityEngine.UI.Button btn, Color normal, Color highlighted)
        {
            var cb = btn.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = new Color(1.15f, 1.22f, 1.3f, 1f);
            cb.pressedColor = new Color(0.75f, 0.92f, 1f, 1f);
            cb.selectedColor = Color.white;
            cb.disabledColor = new Color(0.55f, 0.55f, 0.6f, 0.55f);
            cb.fadeDuration = 0.08f;
            btn.colors = cb;
            if (btn.targetGraphic is UnityEngine.UI.Image img) img.color = normal;
            _ = highlighted;
        }

        public static GameObject CreateUIObject(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return go;
        }

        public static void StretchFull(GameObject go, Vector2 offsetMin, Vector2 offsetMax)
        {
            var rect = go.GetComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = offsetMin;
            rect.offsetMax = offsetMax;
        }

        public static TextMeshProUGUI CreateTMP(
            string name,
            Transform parent,
            string text,
            float fontSize,
            FontStyles style,
            Color color,
            TextAlignmentOptions alignment)
        {
            var go = CreateUIObject(name, parent);
            var tmp = go.AddComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.fontStyle = style;
            tmp.color = color;
            tmp.alignment = alignment;
            tmp.textWrappingMode = TextWrappingModes.Normal;
            return tmp;
        }

        public static (UnityEngine.UI.ScrollRect scroll, RectTransform content) CreateGlassScrollView(
            Transform parent,
            ProceduralGlassSprites sprites,
            string name,
            bool vertical = true)
        {
            var scrollGo = CreateUIObject(name, parent);
            StretchFull(scrollGo, Vector2.zero, Vector2.zero);
            var bg = scrollGo.AddComponent<UnityEngine.UI.Image>();
            bg.sprite = sprites.GlassPanel;
            bg.type = UnityEngine.UI.Image.Type.Sliced;
            bg.color = new Color(0.04f, 0.06f, 0.12f, 0.35f);

            var scroll = scrollGo.AddComponent<UnityEngine.UI.ScrollRect>();
            scroll.vertical = vertical;
            scroll.horizontal = !vertical;
            scroll.inertia = true;
            scroll.movementType = UnityEngine.UI.ScrollRect.MovementType.Elastic;
            scroll.scrollSensitivity = 28f;

            var viewportGo = CreateUIObject("Viewport", scrollGo.transform);
            StretchFull(viewportGo, Vector2.zero, Vector2.zero);
            var vpImg = viewportGo.AddComponent<UnityEngine.UI.Image>();
            vpImg.color = new Color(0f, 0f, 0f, 0f);
            viewportGo.AddComponent<UnityEngine.UI.RectMask2D>();
            scroll.viewport = viewportGo.GetComponent<RectTransform>();

            var contentGo = CreateUIObject("Content", viewportGo.transform);
            var contentRect = contentGo.GetComponent<RectTransform>();
            if (vertical)
            {
                contentRect.anchorMin = new Vector2(0f, 1f);
                contentRect.anchorMax = new Vector2(1f, 1f);
                contentRect.pivot = new Vector2(0.5f, 1f);
                contentRect.sizeDelta = new Vector2(0f, 0f);
            }
            else
            {
                contentRect.anchorMin = new Vector2(0f, 0f);
                contentRect.anchorMax = new Vector2(0f, 1f);
                contentRect.pivot = new Vector2(0f, 0.5f);
                contentRect.sizeDelta = new Vector2(0f, 0f);
            }
            scroll.content = contentRect;
            return (scroll, contentRect);
        }
    }
}
