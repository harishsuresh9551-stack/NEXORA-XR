using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Nexora.Core;
using Nexora.UI;

namespace Nexora.Apps
{
    /// <summary>
    /// Multi-tab Stereo-Safe Spatial Web Browser backed by AndroidWebViewTextureBridge.
    /// Renders real Chromium pages into Unity Textures so VR left/right eyes render websites seamlessly
    /// without Android View overlays blocking stereoscopic vision.
    /// </summary>
    public sealed class SpatialBrowserApp : MonoBehaviour
    {
        private sealed class BrowserTabState
        {
            public string Title;
            public string Url;
            public AndroidWebViewTextureBridge Bridge;
            public GameObject TabChipGo;
            public Image TabBg;
            public TextMeshProUGUI TabLabel;
        }

        private const int MaxTabs = 4;

        private readonly List<string> _history = new List<string>(12);
        private readonly List<BrowserTabState> _tabs = new List<BrowserTabState>(MaxTabs);
        private readonly List<(string title, string url)> _bookmarks = new List<(string, string)>
        {
            ("Google", "https://www.google.com"),
            ("NEXORA GitHub", "https://github.com/harishsuresh9551-stack/NEXORA-XR"),
            ("Wikipedia", "https://www.wikipedia.org"),
            ("ARCore", "https://developers.google.com/ar"),
            ("MediaPipe", "https://developers.google.com/mediapipe"),
            ("Unity Docs", "https://docs.unity3d.com")
        };

        private Transform _tabStrip;
        private Transform _bookmarkStrip;
        private TMP_InputField _urlInput;
        private TextMeshProUGUI _statusText;
        private RawImage _webViewport;
        private SpatialWebSurfaceInput _surfaceInput;
        private ProceduralGlassSprites _sprites;
        private NexoraAudioSynth _audio;

        private int _activeTabIndex;
        private bool _activeTabStarted;
        private bool _fullscreenMode;
        private TextMeshProUGUI _fullBtnLabel;
        private Action _onToggleMaximize;
        private Action<TMP_InputField, Action<string>> _onRequestKeyboard;
        private Action _onWebSurfaceInteracted;

        public IReadOnlyList<string> History => _history;
        public int TabCount => _tabs.Count;
        public int ActiveTabIndex => _activeTabIndex;
        public TMP_InputField UrlInputField => _urlInput;
        public AndroidWebViewTextureBridge ActiveBridge => _activeTabIndex >= 0 && _activeTabIndex < _tabs.Count ? _tabs[_activeTabIndex].Bridge : null;

        public void BuildUI(
            RectTransform contentRoot,
            ProceduralGlassSprites sprites,
            NexoraAudioSynth audio,
            Action onToggleMaximize = null,
            Action<TMP_InputField, Action<string>> onRequestKeyboard = null,
            Action onWebSurfaceInteracted = null)
        {
            _sprites = sprites;
            _audio = audio;
            _onToggleMaximize = onToggleMaximize;
            _onRequestKeyboard = onRequestKeyboard;
            _onWebSurfaceInteracted = onWebSurfaceInteracted;

            // 1. Multi-tab strip
            var tabsBar = WindowChromeFactory.CreateUIObject("TabsRow", contentRoot);
            var trRt = tabsBar.GetComponent<RectTransform>();
            trRt.anchorMin = new Vector2(0f, 1f); trRt.anchorMax = new Vector2(1f, 1f); trRt.pivot = new Vector2(0.5f, 1f);
            trRt.offsetMin = new Vector2(8f, -38f); trRt.offsetMax = new Vector2(-8f, -4f);

            var tabsContainer = WindowChromeFactory.CreateUIObject("TabsContainer", tabsBar.transform);
            WindowChromeFactory.StretchFull(tabsContainer, Vector2.zero, new Vector2(-68f, 0f));
            var th = tabsContainer.AddComponent<HorizontalLayoutGroup>();
            th.spacing = 6f; th.childControlWidth = true; th.childControlHeight = true; th.childForceExpandWidth = true; th.childForceExpandHeight = true;
            _tabStrip = tabsContainer.transform;

            var newTabBtn = WindowChromeFactory.CreateGlassButton(tabsBar.transform, sprites, audio, "NewTabBtn", "+ Tab", new Color(0.14f, 0.44f, 0.66f, 0.94f), 12, () => AddTab("https://www.google.com", "Google", selectNow: true));
            var ntRt = newTabBtn.GetComponent<RectTransform>();
            ntRt.anchorMin = new Vector2(1f, 0f); ntRt.anchorMax = new Vector2(1f, 1f); ntRt.pivot = new Vector2(1f, 0.5f);
            ntRt.anchoredPosition = Vector2.zero; ntRt.sizeDelta = new Vector2(62f, 0f);

            // 2. Navigation + URL / Google Search bar
            var navBar = WindowChromeFactory.CreateUIObject("NavBar", contentRoot);
            var br = navBar.GetComponent<RectTransform>();
            br.anchorMin = new Vector2(0f, 1f); br.anchorMax = new Vector2(1f, 1f); br.pivot = new Vector2(0.5f, 1f);
            br.offsetMin = new Vector2(8f, -80f); br.offsetMax = new Vector2(-8f, -42f);

            var backBtn = WindowChromeFactory.CreateGlassButton(navBar.transform, sprites, audio, "BackBtn", "<", NexoraTheme.ButtonNormal, 14, () => { EnsureActiveTabLoaded(); ActiveBridge?.GoBack(); });
            var bRt = backBtn.GetComponent<RectTransform>();
            bRt.anchorMin = new Vector2(0f, 0f); bRt.anchorMax = new Vector2(0f, 1f); bRt.pivot = new Vector2(0f, 0.5f);
            bRt.anchoredPosition = Vector2.zero; bRt.sizeDelta = new Vector2(36f, 0f);

            var fwdBtn = WindowChromeFactory.CreateGlassButton(navBar.transform, sprites, audio, "FwdBtn", ">", NexoraTheme.ButtonNormal, 14, () => { EnsureActiveTabLoaded(); ActiveBridge?.GoForward(); });
            var fRt = fwdBtn.GetComponent<RectTransform>();
            fRt.anchorMin = new Vector2(0f, 0f); fRt.anchorMax = new Vector2(0f, 1f); fRt.pivot = new Vector2(0f, 0.5f);
            fRt.anchoredPosition = new Vector2(40f, 0f); fRt.sizeDelta = new Vector2(36f, 0f);

            var relBtn = WindowChromeFactory.CreateGlassButton(navBar.transform, sprites, audio, "ReloadBtn", "Ref", NexoraTheme.ButtonNormal, 12, () => { EnsureActiveTabLoaded(); ActiveBridge?.Reload(); });
            var rRt = relBtn.GetComponent<RectTransform>();
            rRt.anchorMin = new Vector2(0f, 0f); rRt.anchorMax = new Vector2(0f, 1f); rRt.pivot = new Vector2(0f, 0.5f);
            rRt.anchoredPosition = new Vector2(80f, 0f); rRt.sizeDelta = new Vector2(42f, 0f);

            var inGo = WindowChromeFactory.CreateUIObject("UrlField", navBar.transform);
            WindowChromeFactory.StretchFull(inGo, new Vector2(128f, 0f), new Vector2(-248f, 0f));
            var inBg = inGo.AddComponent<UnityEngine.UI.Image>();
            inBg.sprite = sprites.GlassPanel; inBg.type = UnityEngine.UI.Image.Type.Sliced;
            inBg.color = new Color(0.05f, 0.08f, 0.14f, 0.92f);

            var vp = WindowChromeFactory.CreateUIObject("Viewport", inGo.transform);
            WindowChromeFactory.StretchFull(vp, new Vector2(10f, 4f), new Vector2(-10f, -4f));
            vp.AddComponent<RectMask2D>();
            var ph = WindowChromeFactory.CreateTMP("Placeholder", vp.transform, "URL or Google Search...", 13, FontStyles.Italic, NexoraTheme.TextMuted, TextAlignmentOptions.MidlineLeft);
            WindowChromeFactory.StretchFull(ph.gameObject, Vector2.zero, Vector2.zero);
            var txt = WindowChromeFactory.CreateTMP("Text", vp.transform, "https://www.google.com", 13, FontStyles.Normal, NexoraTheme.TextPrimary, TextAlignmentOptions.MidlineLeft);
            WindowChromeFactory.StretchFull(txt.gameObject, Vector2.zero, Vector2.zero);

            _urlInput = inGo.AddComponent<TMP_InputField>();
            _urlInput.textViewport = vp.GetComponent<RectTransform>();
            _urlInput.textComponent = txt;
            _urlInput.placeholder = ph;
            _urlInput.text = "https://www.google.com";
            _urlInput.onSubmit.AddListener(q => Navigate(q));

            var goBtn = WindowChromeFactory.CreateGlassButton(navBar.transform, sprites, audio, "OpenUrlBtn", "Go", new Color(0.16f, 0.56f, 0.78f, 0.94f), 13, () => Navigate(_urlInput.text));
            var gr = goBtn.GetComponent<RectTransform>();
            gr.anchorMin = new Vector2(1f, 0f); gr.anchorMax = new Vector2(1f, 1f); gr.pivot = new Vector2(1f, 0.5f);
            gr.anchoredPosition = new Vector2(-186f, 0f); gr.sizeDelta = new Vector2(56f, 0f);

            var kbBtn = WindowChromeFactory.CreateGlassButton(navBar.transform, sprites, audio, "BrowserKbBtn", "KB", new Color(0.18f, 0.38f, 0.62f, 0.92f), 12, () => _onRequestKeyboard?.Invoke(_urlInput, q => Navigate(q)));
            var kr = kbBtn.GetComponent<RectTransform>();
            kr.anchorMin = new Vector2(1f, 0f); kr.anchorMax = new Vector2(1f, 1f); kr.pivot = new Vector2(1f, 0.5f);
            kr.anchoredPosition = new Vector2(-136f, 0f); kr.sizeDelta = new Vector2(44f, 0f);

            WindowChromeFactory.CreateGlassButton(navBar.transform, sprites, audio, "BookmarkAddBtn", "+BM", NexoraTheme.ButtonNormal, 11, AddCurrentBookmark);
            var bmr = navBar.transform.GetChild(navBar.transform.childCount - 1).GetComponent<RectTransform>();
            bmr.anchorMin = new Vector2(1f, 0f); bmr.anchorMax = new Vector2(1f, 1f); bmr.pivot = new Vector2(1f, 0.5f);
            bmr.anchoredPosition = new Vector2(-84f, 0f); bmr.sizeDelta = new Vector2(46f, 0f);

            var fullBtn = WindowChromeFactory.CreateGlassButton(navBar.transform, sprites, audio, "FullWebBtn", "Full", new Color(0.28f, 0.26f, 0.58f, 0.90f), 12, () =>
            {
                _fullscreenMode = !_fullscreenMode;
                if (_fullBtnLabel != null) _fullBtnLabel.text = _fullscreenMode ? "Norm" : "Full";
                _onToggleMaximize?.Invoke();
            });
            var flRt = fullBtn.GetComponent<RectTransform>();
            flRt.anchorMin = new Vector2(1f, 0f); flRt.anchorMax = new Vector2(1f, 1f); flRt.pivot = new Vector2(1f, 0.5f);
            flRt.anchoredPosition = Vector2.zero; flRt.sizeDelta = new Vector2(78f, 0f);
            _fullBtnLabel = fullBtn.GetComponentInChildren<TextMeshProUGUI>();

            // 3. Bookmarks Bar
            var bmBar = WindowChromeFactory.CreateUIObject("BookmarksStrip", contentRoot);
            var bmRt = bmBar.GetComponent<RectTransform>();
            bmRt.anchorMin = new Vector2(0f, 1f); bmRt.anchorMax = new Vector2(1f, 1f); bmRt.pivot = new Vector2(0.5f, 1f);
            bmRt.offsetMin = new Vector2(8f, -114f); bmRt.offsetMax = new Vector2(-8f, -84f);
            var bh = bmBar.AddComponent<HorizontalLayoutGroup>();
            bh.spacing = 6f; bh.childControlWidth = true; bh.childControlHeight = true; bh.childForceExpandWidth = true; bh.childForceExpandHeight = true;
            _bookmarkStrip = bmBar.transform;
            RebuildBookmarks();

            // 4. Stereo-Safe Offscreen WebView Texture Viewport
            var viewCard = WindowChromeFactory.CreateUIObject("WebViewportCard", contentRoot);
            WindowChromeFactory.StretchFull(viewCard, new Vector2(8f, 30f), new Vector2(-8f, -120f));
            var vBg = viewCard.AddComponent<UnityEngine.UI.Image>();
            vBg.sprite = sprites.GlassPanel; vBg.type = UnityEngine.UI.Image.Type.Sliced;
            vBg.color = new Color(0.03f, 0.05f, 0.11f, 0.96f);

            var rawGo = WindowChromeFactory.CreateUIObject("WebRawSurface", viewCard.transform);
            WindowChromeFactory.StretchFull(rawGo, new Vector2(3f, 3f), new Vector2(-3f, -3f));
            _webViewport = rawGo.AddComponent<RawImage>();
            _webViewport.color = Color.white;
            _webViewport.uvRect = new Rect(0f, 1f, 1f, -1f);
            _surfaceInput = rawGo.AddComponent<SpatialWebSurfaceInput>();

            _statusText = WindowChromeFactory.CreateTMP("BrowserStatus", contentRoot, "Stereo Chromium WebView ready · Open tab or Google search.", 11, FontStyles.Normal, NexoraTheme.AccentCyan, TextAlignmentOptions.MidlineLeft);
            var sRt = _statusText.rectTransform;
            sRt.anchorMin = new Vector2(0f, 0f); sRt.anchorMax = new Vector2(1f, 0f); sRt.pivot = new Vector2(0.5f, 0f);
            sRt.offsetMin = new Vector2(10f, 4f); sRt.offsetMax = new Vector2(-10f, 24f);
            _statusText.raycastTarget = false;

            // Default tab ready (lazy-initializes native Android WebView when first opened or navigated)
            AddTab("https://www.google.com", "Google", selectNow: true, initializeBridgeNow: false);
        }

        public void EnsureActiveTabLoaded()
        {
            if (_tabs.Count == 0) return;
            var tab = _tabs[Mathf.Clamp(_activeTabIndex, 0, _tabs.Count - 1)];
            if (tab.Bridge == null)
            {
                tab.Bridge = gameObject.AddComponent<AndroidWebViewTextureBridge>();
                tab.Bridge.PageMetadataChanged += (u, t, loading) => OnTabMetaChanged(tab, u, t, loading);
                tab.Bridge.Initialize(960, 540, tab.Url);
            }
            _activeTabStarted = true;
            BindActiveTabToViewport();
        }

        public void AddTab(string url, string title, bool selectNow, bool initializeBridgeNow = true)
        {
            if (_tabs.Count >= MaxTabs)
            {
                Navigate(url, launchExternal: true);
                return;
            }

            var tab = new BrowserTabState
            {
                Title = string.IsNullOrEmpty(title) ? "Tab" : title,
                Url = string.IsNullOrEmpty(url) ? "https://www.google.com" : url
            };

            if (initializeBridgeNow)
            {
                tab.Bridge = gameObject.AddComponent<AndroidWebViewTextureBridge>();
                tab.Bridge.PageMetadataChanged += (u, t, loading) => OnTabMetaChanged(tab, u, t, loading);
                tab.Bridge.Initialize(960, 540, tab.Url);
                _activeTabStarted = true;
            }

            _tabs.Add(tab);
            RebuildTabStrip();
            if (selectNow) SelectTab(_tabs.Count - 1);
        }

        public void SelectTab(int index)
        {
            if (index < 0 || index >= _tabs.Count) return;
            _activeTabIndex = index;
            var tab = _tabs[index];
            if (_urlInput != null) _urlInput.SetTextWithoutNotify(tab.Url);
            if (_activeTabStarted && tab.Bridge == null)
            {
                EnsureActiveTabLoaded();
            }
            else
            {
                BindActiveTabToViewport();
            }
            RefreshTabHighlights();
        }

        public void CloseTab(int index)
        {
            if (_tabs.Count <= 1 || index < 0 || index >= _tabs.Count) return;
            var tab = _tabs[index];
            if (tab.Bridge != null) Destroy(tab.Bridge);
            _tabs.RemoveAt(index);
            _activeTabIndex = Mathf.Clamp(_activeTabIndex, 0, _tabs.Count - 1);
            RebuildTabStrip();
            SelectTab(_activeTabIndex);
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
            if (_history.Count > 12) _history.RemoveAt(_history.Count - 1);

            if (_tabs.Count > 0)
            {
                var tab = _tabs[_activeTabIndex];
                tab.Url = resolved;
                if (launchExternal)
                {
                    EnsureActiveTabLoaded();
                    tab.Bridge?.LoadUrl(resolved);
                }
            }
            if (_statusText != null) _statusText.text = launchExternal ? $"Loading {resolved}..." : $"Queued {resolved}";
        }

        private void AddCurrentBookmark()
        {
            string url = _urlInput != null ? _urlInput.text.Trim() : CurrentTabUrl();
            if (string.IsNullOrEmpty(url)) return;
            string shortTitle = Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.Host.Replace("www.", "") : "Bookmark";
            if (_bookmarks.Count >= 8) _bookmarks.RemoveAt(_bookmarks.Count - 1);
            _bookmarks.Insert(0, (shortTitle, url));
            RebuildBookmarks();
            if (_statusText != null) _statusText.text = $"Bookmarked: {shortTitle}";
        }

        private string CurrentTabUrl() => _activeTabIndex >= 0 && _activeTabIndex < _tabs.Count ? _tabs[_activeTabIndex].Url : "https://www.google.com";

        private void BindActiveTabToViewport()
        {
            var tab = _activeTabIndex >= 0 && _activeTabIndex < _tabs.Count ? _tabs[_activeTabIndex] : null;
            if (_webViewport != null) _webViewport.texture = tab?.Bridge?.OutputTexture;
            _surfaceInput?.Bind(tab?.Bridge, _onWebSurfaceInteracted);
        }

        private void RebuildBookmarks()
        {
            if (_bookmarkStrip == null || _sprites == null) return;
            for (int i = _bookmarkStrip.childCount - 1; i >= 0; i--) Destroy(_bookmarkStrip.GetChild(i).gameObject);
            int limit = Mathf.Min(6, _bookmarks.Count);
            for (int i = 0; i < limit; i++)
            {
                var bm = _bookmarks[i];
                string url = bm.url;
                WindowChromeFactory.CreateGlassButton(_bookmarkStrip, _sprites, _audio, $"Bm_{i}", bm.title, NexoraTheme.ButtonNormal, 11, () => Navigate(url));
            }
        }

        private void RebuildTabStrip()
        {
            if (_tabStrip == null || _sprites == null) return;
            for (int i = _tabStrip.childCount - 1; i >= 0; i--) Destroy(_tabStrip.GetChild(i).gameObject);

            for (int i = 0; i < _tabs.Count; i++)
            {
                int idx = i;
                var tab = _tabs[i];
                var btn = WindowChromeFactory.CreateGlassButton(_tabStrip, _sprites, _audio, $"Tab_{i}", tab.Title, NexoraTheme.ButtonNormal, 11, () => SelectTab(idx));
                tab.TabChipGo = btn.gameObject;
                tab.TabBg = btn.GetComponent<Image>();
                tab.TabLabel = btn.GetComponentInChildren<TextMeshProUGUI>();
            }
            RefreshTabHighlights();
        }

        private void RefreshTabHighlights()
        {
            for (int i = 0; i < _tabs.Count; i++)
            {
                if (_tabs[i].TabBg != null)
                {
                    _tabs[i].TabBg.color = i == _activeTabIndex
                        ? new Color(0.14f, 0.48f, 0.72f, 0.96f)
                        : NexoraTheme.ButtonNormal;
                }
            }
        }

        private void OnTabMetaChanged(BrowserTabState tab, string url, string title, bool loading)
        {
            if (!string.IsNullOrEmpty(url)) tab.Url = url;
            if (!string.IsNullOrEmpty(title))
            {
                tab.Title = title.Length > 14 ? title.Substring(0, 14) + "…" : title;
                if (tab.TabLabel != null) tab.TabLabel.text = tab.Title;
            }
            if (_tabs.IndexOf(tab) == _activeTabIndex)
            {
                if (_urlInput != null && !string.IsNullOrEmpty(url)) _urlInput.SetTextWithoutNotify(url);
                if (_statusText != null) _statusText.text = loading ? $"Loading {url}..." : $"{tab.Title} · {url}";
            }
        }
    }
}
