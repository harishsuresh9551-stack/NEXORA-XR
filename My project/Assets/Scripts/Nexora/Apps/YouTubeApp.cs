using System;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Nexora.Core;
using Nexora.UI;

namespace Nexora.Apps
{
    /// <summary>
    /// Dedicated Spatial YouTube window backed by an offscreen Android Chromium WebView texture.
    /// Renders YouTube cleanly inside stereoscopic 3D VR/AR eyes with virtual keyboard search,
    /// category shortcuts, gesture scrolling/pinch selection, and HTML5 playback controls.
    /// Respects official web player playback, ads, and creator embedding restrictions.
    /// </summary>
    public sealed class YouTubeApp : MonoBehaviour
    {
        public const string DefaultYouTubeUrl = "https://m.youtube.com";

        private AndroidWebViewTextureBridge _webBridge;
        private RawImage _viewportImage;
        private SpatialWebSurfaceInput _surfaceInput;
        private TMP_InputField _searchInput;
        private TextMeshProUGUI _statusLabel;
        private TextMeshProUGUI _cinemaBtnLabel;
        private bool _webInitialized;
        private bool _isPlayingHint;
        private bool _isCinemaExpanded;
        private string _pendingUrl = DefaultYouTubeUrl;
        private Action _onToggleCinemaExpand;
        private Action<TMP_InputField, Action<string>> _onRequestKeyboard;

        public string CurrentUrl => _webBridge != null ? _webBridge.CurrentUrl : _pendingUrl;
        public TMP_InputField SearchInputField => _searchInput;
        public AndroidWebViewTextureBridge WebBridge => _webBridge;

        public void BuildUI(
            RectTransform contentRoot,
            ProceduralGlassSprites sprites,
            NexoraAudioSynth audio,
            Action onToggleCinemaExpand = null,
            Action<TMP_InputField, Action<string>> onRequestKeyboard = null)
        {
            _onToggleCinemaExpand = onToggleCinemaExpand;
            _onRequestKeyboard = onRequestKeyboard;

            _webBridge = gameObject.AddComponent<AndroidWebViewTextureBridge>();
            _webBridge.PageMetadataChanged += OnPageMetaChanged;

            // Search & Quick Nav Row
            var topBar = WindowChromeFactory.CreateUIObject("YtTopBar", contentRoot);
            var tRt = topBar.GetComponent<RectTransform>();
            tRt.anchorMin = new Vector2(0f, 1f); tRt.anchorMax = new Vector2(1f, 1f); tRt.pivot = new Vector2(0.5f, 1f);
            tRt.offsetMin = new Vector2(8f, -46f); tRt.offsetMax = new Vector2(-8f, -6f);

            var backBtn = WindowChromeFactory.CreateGlassButton(topBar.transform, sprites, audio, "YtBackBtn", "<", NexoraTheme.ButtonNormal, 14, () => { EnsureWebReady(); _webBridge.GoBack(); });
            var bRt = backBtn.GetComponent<RectTransform>();
            bRt.anchorMin = new Vector2(0f, 0f); bRt.anchorMax = new Vector2(0f, 1f); bRt.pivot = new Vector2(0f, 0.5f);
            bRt.anchoredPosition = Vector2.zero; bRt.sizeDelta = new Vector2(38f, 0f);

            var homeBtn = WindowChromeFactory.CreateGlassButton(topBar.transform, sprites, audio, "YtHomeBtn", "Home", NexoraTheme.ButtonNormal, 12, () => OpenUrl(DefaultYouTubeUrl));
            var hRt = homeBtn.GetComponent<RectTransform>();
            hRt.anchorMin = new Vector2(0f, 0f); hRt.anchorMax = new Vector2(0f, 1f); hRt.pivot = new Vector2(0f, 0.5f);
            hRt.anchoredPosition = new Vector2(44f, 0f); hRt.sizeDelta = new Vector2(62f, 0f);

            var inGo = WindowChromeFactory.CreateUIObject("YtSearchField", topBar.transform);
            WindowChromeFactory.StretchFull(inGo, new Vector2(112f, 0f), new Vector2(-246f, 0f));
            var inBg = inGo.AddComponent<UnityEngine.UI.Image>();
            inBg.sprite = sprites.GlassPanel; inBg.type = UnityEngine.UI.Image.Type.Sliced;
            inBg.color = new Color(0.05f, 0.08f, 0.14f, 0.92f);

            var vp = WindowChromeFactory.CreateUIObject("Viewport", inGo.transform);
            WindowChromeFactory.StretchFull(vp, new Vector2(10f, 4f), new Vector2(-10f, -4f));
            vp.AddComponent<RectMask2D>();
            var ph = WindowChromeFactory.CreateTMP("Placeholder", vp.transform, "Search YouTube...", 14, FontStyles.Italic, NexoraTheme.TextMuted, TextAlignmentOptions.MidlineLeft);
            WindowChromeFactory.StretchFull(ph.gameObject, Vector2.zero, Vector2.zero);
            var txt = WindowChromeFactory.CreateTMP("Text", vp.transform, "", 14, FontStyles.Normal, NexoraTheme.TextPrimary, TextAlignmentOptions.MidlineLeft);
            WindowChromeFactory.StretchFull(txt.gameObject, Vector2.zero, Vector2.zero);

            _searchInput = inGo.AddComponent<TMP_InputField>();
            _searchInput.textViewport = vp.GetComponent<RectTransform>();
            _searchInput.textComponent = txt;
            _searchInput.placeholder = ph;
            _searchInput.onSubmit.AddListener(SearchYouTube);

            var searchBtn = WindowChromeFactory.CreateGlassButton(topBar.transform, sprites, audio, "YtSearchBtn", "Search", new Color(0.76f, 0.14f, 0.22f, 0.94f), 13, () => SearchYouTube(_searchInput.text));
            var sRt = searchBtn.GetComponent<RectTransform>();
            sRt.anchorMin = new Vector2(1f, 0f); sRt.anchorMax = new Vector2(1f, 1f); sRt.pivot = new Vector2(1f, 0.5f);
            sRt.anchoredPosition = new Vector2(-162f, 0f); sRt.sizeDelta = new Vector2(78f, 0f);

            var kbBtn = WindowChromeFactory.CreateGlassButton(topBar.transform, sprites, audio, "YtKbBtn", "KB", new Color(0.16f, 0.42f, 0.68f, 0.92f), 13, () => _onRequestKeyboard?.Invoke(_searchInput, SearchYouTube));
            var kbRt = kbBtn.GetComponent<RectTransform>();
            kbRt.anchorMin = new Vector2(1f, 0f); kbRt.anchorMax = new Vector2(1f, 1f); kbRt.pivot = new Vector2(1f, 0.5f);
            kbRt.anchoredPosition = new Vector2(-108f, 0f); kbRt.sizeDelta = new Vector2(48f, 0f);

            var cinBtn = WindowChromeFactory.CreateGlassButton(topBar.transform, sprites, audio, "YtCinemaBtn", "Cinema", new Color(0.32f, 0.26f, 0.62f, 0.94f), 12, () =>
            {
                _isCinemaExpanded = !_isCinemaExpanded;
                if (_cinemaBtnLabel != null) _cinemaBtnLabel.text = _isCinemaExpanded ? "Exit Cin" : "Cinema";
                _onToggleCinemaExpand?.Invoke();
            });
            var cRt = cinBtn.GetComponent<RectTransform>();
            cRt.anchorMin = new Vector2(1f, 0f); cRt.anchorMax = new Vector2(1f, 1f); cRt.pivot = new Vector2(1f, 0.5f);
            cRt.anchoredPosition = Vector2.zero; cRt.sizeDelta = new Vector2(102f, 0f);
            _cinemaBtnLabel = cinBtn.GetComponentInChildren<TextMeshProUGUI>();

            // Quick Categories Strip
            var catBar = WindowChromeFactory.CreateUIObject("YtCategoryStrip", contentRoot);
            var catRt = catBar.GetComponent<RectTransform>();
            catRt.anchorMin = new Vector2(0f, 1f); catRt.anchorMax = new Vector2(1f, 1f); catRt.pivot = new Vector2(0.5f, 1f);
            catRt.offsetMin = new Vector2(8f, -84f); catRt.offsetMax = new Vector2(-8f, -52f);
            var ch = catBar.AddComponent<HorizontalLayoutGroup>();
            ch.spacing = 6f; ch.childControlWidth = true; ch.childControlHeight = true; ch.childForceExpandWidth = true; ch.childForceExpandHeight = true;

            (string label, string queryOrUrl)[] chips =
            {
                ("Trending", "https://m.youtube.com/feed/trending"),
                ("Spatial Tech", "spatial computing mixed reality"),
                ("Science", "space exploration documentary 4k"),
                ("Music", "ambient synthwave live mix"),
                ("Coding", "unity xr development"),
                ("4K Nature", "4k hdr wildlife planet earth")
            };
            foreach (var c in chips)
            {
                string q = c.queryOrUrl;
                WindowChromeFactory.CreateGlassButton(catBar.transform, sprites, audio, $"Cat_{c.label}", c.label, NexoraTheme.ButtonNormal, 11, () =>
                {
                    if (q.StartsWith("http")) OpenUrl(q); else SearchYouTube(q);
                });
            }

            // Live Offscreen WebView Video Surface
            var viewCard = WindowChromeFactory.CreateUIObject("YtWebViewportCard", contentRoot);
            WindowChromeFactory.StretchFull(viewCard, new Vector2(8f, 68f), new Vector2(-8f, -90f));
            var vBg = viewCard.AddComponent<UnityEngine.UI.Image>();
            vBg.sprite = sprites.GlassPanel; vBg.type = UnityEngine.UI.Image.Type.Sliced;
            vBg.color = new Color(0.03f, 0.05f, 0.10f, 0.96f);

            var rawGo = WindowChromeFactory.CreateUIObject("YtSurface", viewCard.transform);
            WindowChromeFactory.StretchFull(rawGo, new Vector2(3f, 3f), new Vector2(-3f, -3f));
            _viewportImage = rawGo.AddComponent<RawImage>();
            _viewportImage.color = Color.white;
            _viewportImage.uvRect = new Rect(0f, 1f, 1f, -1f);
            _surfaceInput = rawGo.AddComponent<SpatialWebSurfaceInput>();

            // HTML5 Video Playback Control Bar
            var ctrlBar = WindowChromeFactory.CreateUIObject("YtMediaCtrlBar", contentRoot);
            var ctRt = ctrlBar.GetComponent<RectTransform>();
            ctRt.anchorMin = new Vector2(0f, 0f); ctRt.anchorMax = new Vector2(1f, 0f); ctRt.pivot = new Vector2(0.5f, 0f);
            ctRt.offsetMin = new Vector2(8f, 26f); ctRt.offsetMax = new Vector2(-8f, 62f);
            var ctrlH = ctrlBar.AddComponent<HorizontalLayoutGroup>();
            ctrlH.spacing = 6f; ctrlH.childControlWidth = true; ctrlH.childControlHeight = true; ctrlH.childForceExpandWidth = true; ctrlH.childForceExpandHeight = true;

            WindowChromeFactory.CreateGlassButton(ctrlBar.transform, sprites, audio, "YtPlayPause", "Play / Pause", new Color(0.16f, 0.56f, 0.78f, 0.94f), 12, ToggleVideoPlayPause);
            WindowChromeFactory.CreateGlassButton(ctrlBar.transform, sprites, audio, "YtBack10", "-10s", NexoraTheme.ButtonNormal, 12, () => SeekRelativeSeconds(-10));
            WindowChromeFactory.CreateGlassButton(ctrlBar.transform, sprites, audio, "YtFwd10", "+10s", NexoraTheme.ButtonNormal, 12, () => SeekRelativeSeconds(10));
            WindowChromeFactory.CreateGlassButton(ctrlBar.transform, sprites, audio, "YtMuteBtn", "Mute / Unmute", NexoraTheme.ButtonNormal, 12, ToggleMute);
            WindowChromeFactory.CreateGlassButton(ctrlBar.transform, sprites, audio, "YtReloadBtn", "Reload", NexoraTheme.ButtonNormal, 12, () => { EnsureWebReady(); _webBridge.Reload(); });

            _statusLabel = WindowChromeFactory.CreateTMP(
                "YtStatusFooter",
                contentRoot,
                "Official YouTube web player · Follows playback & creator rules · Pinch thumbnail to play.",
                11,
                FontStyles.Normal,
                NexoraTheme.TextMuted,
                TextAlignmentOptions.MidlineLeft);
            var stRt = _statusLabel.rectTransform;
            stRt.anchorMin = new Vector2(0f, 0f); stRt.anchorMax = new Vector2(1f, 0f); stRt.pivot = new Vector2(0.5f, 0f);
            stRt.offsetMin = new Vector2(10f, 4f); stRt.offsetMax = new Vector2(-10f, 24f);
            _statusLabel.raycastTarget = false;
        }

        public void EnsureWebReady()
        {
            if (_webInitialized || _webBridge == null) return;
            _webInitialized = true;
            _webBridge.Initialize(960, 540, _pendingUrl);
            if (_viewportImage != null) _viewportImage.texture = _webBridge.OutputTexture;
            _surfaceInput?.Bind(_webBridge, () => _onRequestKeyboard?.Invoke(null, null));
        }

        public void OpenUrl(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return;
            _pendingUrl = url;
            EnsureWebReady();
            _webBridge.LoadUrl(url);
        }

        public void SearchYouTube(string query)
        {
            if (string.IsNullOrWhiteSpace(query))
            {
                OpenUrl(DefaultYouTubeUrl);
                return;
            }
            string trimmed = query.Trim();
            if (_searchInput != null) _searchInput.SetTextWithoutNotify(trimmed);
            string url = "https://m.youtube.com/results?search_query=" + UnityEngine.Networking.UnityWebRequest.EscapeURL(trimmed);
            OpenUrl(url);
        }

        public void ToggleVideoPlayPause()
        {
            EnsureWebReady();
            _isPlayingHint = !_isPlayingHint;
            _webBridge.EvaluateJavascript("(function(){var v=document.querySelector('video');if(v){if(v.paused)v.play();else v.pause();}})();");
        }

        public void SeekRelativeSeconds(int seconds)
        {
            EnsureWebReady();
            _webBridge.EvaluateJavascript($"(function(){{var v=document.querySelector('video');if(v)v.currentTime=Math.max(0,(v.currentTime||0)+({seconds}));}})();");
        }

        public void ToggleMute()
        {
            EnsureWebReady();
            _webBridge.EvaluateJavascript("(function(){var v=document.querySelector('video');if(v)v.muted=!v.muted;})();");
        }

        private void OnPageMetaChanged(string url, string title, bool loading)
        {
            if (_statusLabel == null) return;
            string prefix = loading ? "Loading" : "Live";
            string shownTitle = string.IsNullOrEmpty(title) ? url : title;
            _statusLabel.text = $"{prefix}: {shownTitle}";
        }
    }
}
