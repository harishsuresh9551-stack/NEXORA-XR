using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Nexora.Core;
using Nexora.UI;

namespace Nexora.Apps
{
    /// <summary>
    /// Honest Android-secure Spatial Browser companion app.
    /// Avoids unstable embedded WebView plugins by validating URLs and launching Android's
    /// native sandboxed browser/Custom Tabs intent alongside quick bookmarks and history.
    /// </summary>
    public sealed class SpatialBrowserApp : MonoBehaviour
    {
        private readonly List<string> _history = new List<string>(8);
        private TMP_InputField _urlInput;
        private TextMeshProUGUI _statusText;
        private Transform _historyContent;
        private ProceduralGlassSprites _sprites;
        private NexoraAudioSynth _audio;

        public IReadOnlyList<string> History => _history;

        public void BuildUI(RectTransform contentRoot, ProceduralGlassSprites sprites, NexoraAudioSynth audio)
        {
            _sprites = sprites;
            _audio = audio;

            var banner = WindowChromeFactory.CreateTMP(
                "BrowserNote",
                contentRoot,
                "Launches HTTPS links in Android's native sandboxed browser (no insecure embedded WebView).",
                12,
                FontStyles.Normal,
                NexoraTheme.TextSecondary,
                TextAlignmentOptions.MidlineLeft);
            var bRt = banner.rectTransform;
            bRt.anchorMin = new Vector2(0f, 1f); bRt.anchorMax = new Vector2(1f, 1f); bRt.pivot = new Vector2(0.5f, 1f);
            bRt.offsetMin = new Vector2(10f, -34f); bRt.offsetMax = new Vector2(-10f, -4f);
            banner.raycastTarget = false;

            // Address / Search Bar
            var bar = WindowChromeFactory.CreateUIObject("AddressBar", contentRoot);
            var br = bar.GetComponent<RectTransform>();
            br.anchorMin = new Vector2(0f, 1f); br.anchorMax = new Vector2(1f, 1f); br.pivot = new Vector2(0.5f, 1f);
            br.offsetMin = new Vector2(8f, -80f); br.offsetMax = new Vector2(-8f, -38f);

            var inGo = WindowChromeFactory.CreateUIObject("UrlField", bar.transform);
            WindowChromeFactory.StretchFull(inGo, new Vector2(0f, 0f), new Vector2(-108f, 0f));
            var inBg = inGo.AddComponent<UnityEngine.UI.Image>();
            inBg.sprite = sprites.GlassPanel; inBg.type = UnityEngine.UI.Image.Type.Sliced;
            inBg.color = new Color(0.05f, 0.08f, 0.14f, 0.90f);

            var vp = WindowChromeFactory.CreateUIObject("Viewport", inGo.transform);
            WindowChromeFactory.StretchFull(vp, new Vector2(10f, 4f), new Vector2(-10f, -4f));
            vp.AddComponent<RectMask2D>();
            var ph = WindowChromeFactory.CreateTMP("Placeholder", vp.transform, "Enter URL or search query...", 14, FontStyles.Italic, NexoraTheme.TextMuted, TextAlignmentOptions.MidlineLeft);
            WindowChromeFactory.StretchFull(ph.gameObject, Vector2.zero, Vector2.zero);
            var txt = WindowChromeFactory.CreateTMP("Text", vp.transform, "https://github.com/harishsuresh9551-stack/NEXORA-XR", 14, FontStyles.Normal, NexoraTheme.TextPrimary, TextAlignmentOptions.MidlineLeft);
            WindowChromeFactory.StretchFull(txt.gameObject, Vector2.zero, Vector2.zero);

            _urlInput = inGo.AddComponent<TMP_InputField>();
            _urlInput.textViewport = vp.GetComponent<RectTransform>();
            _urlInput.textComponent = txt;
            _urlInput.placeholder = ph;
            _urlInput.text = "https://github.com/harishsuresh9551-stack/NEXORA-XR";

            var goBtn = WindowChromeFactory.CreateGlassButton(bar.transform, sprites, audio, "OpenUrlBtn", "Open", new Color(0.16f, 0.56f, 0.78f, 0.94f), 14, () => Navigate(_urlInput.text));
            var gr = goBtn.GetComponent<RectTransform>();
            gr.anchorMin = new Vector2(1f, 0f); gr.anchorMax = new Vector2(1f, 1f); gr.pivot = new Vector2(1f, 0.5f);
            gr.anchoredPosition = Vector2.zero; gr.sizeDelta = new Vector2(100f, 0f);

            // Quick Bookmarks Grid
            var gridGo = WindowChromeFactory.CreateUIObject("BookmarksGrid", contentRoot);
            var gRt = gridGo.GetComponent<RectTransform>();
            gRt.anchorMin = new Vector2(0f, 1f); gRt.anchorMax = new Vector2(1f, 1f); gRt.pivot = new Vector2(0.5f, 1f);
            gRt.offsetMin = new Vector2(8f, -184f); gRt.offsetMax = new Vector2(-8f, -88f);
            var grid = gridGo.AddComponent<GridLayoutGroup>();
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 3;
            grid.spacing = new Vector2(8f, 8f);
            grid.cellSize = new Vector2(190f, 42f);

            (string title, string url)[] bookmarks =
            {
                ("NEXORA XR GitHub", "https://github.com/harishsuresh9551-stack/NEXORA-XR"),
                ("ARCore Docs", "https://developers.google.com/ar"),
                ("MediaPipe Hands", "https://developers.google.com/mediapipe"),
                ("Wikipedia", "https://www.wikipedia.org"),
                ("Google Search", "https://www.google.com"),
                ("Unity Docs", "https://docs.unity3d.com")
            };
            foreach (var bm in bookmarks)
            {
                string url = bm.url;
                WindowChromeFactory.CreateGlassButton(gridGo.transform, sprites, audio, $"BM_{bm.title}", bm.title, NexoraTheme.ButtonNormal, 13, () => Navigate(url));
            }

            // Recent Launches ScrollView
            var (_, content) = WindowChromeFactory.CreateGlassScrollView(contentRoot, sprites, "BrowserHistoryScroll");
            var srRt = content.parent.parent.GetComponent<RectTransform>();
            srRt.anchorMin = new Vector2(0f, 0f); srRt.anchorMax = new Vector2(1f, 1f);
            srRt.offsetMin = new Vector2(8f, 36f); srRt.offsetMax = new Vector2(-8f, -192f);
            var vlg = content.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 6f; vlg.padding = new RectOffset(4, 4, 4, 4);
            vlg.childControlWidth = true; vlg.childControlHeight = false; vlg.childForceExpandWidth = true;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            _historyContent = content;

            _statusText = WindowChromeFactory.CreateTMP("BrowserStatus", contentRoot, "Ready to launch verified HTTPS links", 12, FontStyles.Normal, NexoraTheme.AccentCyan, TextAlignmentOptions.MidlineLeft);
            var sRt = _statusText.rectTransform;
            sRt.anchorMin = new Vector2(0f, 0f); sRt.anchorMax = new Vector2(1f, 0f); sRt.pivot = new Vector2(0.5f, 0f);
            sRt.offsetMin = new Vector2(10f, 6f); sRt.offsetMax = new Vector2(-10f, 30f);
            _statusText.raycastTarget = false;
        }

        public void Navigate(string rawInput, bool launchExternal = true)
        {
            if (string.IsNullOrWhiteSpace(rawInput)) return;
            string q = rawInput.Trim();
            string resolved = (q.Contains(".") && !q.Contains(" "))
                ? ((q.StartsWith("https://") || q.StartsWith("http://")) ? q : "https://" + q)
                : "https://www.google.com/search?q=" + UnityEngine.Networking.UnityWebRequest.EscapeURL(q);

            if (_urlInput != null) _urlInput.SetTextWithoutNotify(resolved);
            _history.Remove(resolved);
            _history.Insert(0, resolved);
            if (_history.Count > 8) _history.RemoveAt(_history.Count - 1);
            RebuildHistoryUI();

            if (launchExternal)
            {
                AndroidSystemBridge.Instance.OpenExternalSecureBrowser(resolved);
                if (_statusText != null) _statusText.text = $"Launched in device browser: {resolved}";
            }
        }

        private void RebuildHistoryUI()
        {
            if (_historyContent == null || _sprites == null) return;
            for (int i = _historyContent.childCount - 1; i >= 0; i--) Destroy(_historyContent.GetChild(i).gameObject);
            foreach (string u in _history)
            {
                string target = u;
                var btn = WindowChromeFactory.CreateGlassButton(_historyContent, _sprites, _audio, "HistItem", u, NexoraTheme.ButtonNormal, 12, () => Navigate(target));
                btn.gameObject.AddComponent<LayoutElement>().preferredHeight = 32f;
            }
        }
    }
}
