using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Nexora.Core;

namespace Nexora.Core
{
    public interface ISpatialScrollSurface
    {
        void ApplyAirScroll(Vector2 scrollDelta, Vector2 screenPos, Camera rayCam);
    }

    /// <summary>
    /// Managed Unity bridge to NexoraOffscreenWebViewPlugin (real Android Chromium WebView
    /// rendered offscreen into a Unity Texture2D so stereo VR/MR eye cameras display websites cleanly).
    /// Renders an informative live status card in Editor Preview where Android JNI WebView does not exist.
    /// </summary>
    public sealed class AndroidWebViewTextureBridge : MonoBehaviour
    {
        private const string JavaClass = "com.harishsaikrishnan.nexora.NexoraOffscreenWebViewPlugin";

        private int _webId;
        private int _width = 960;
        private int _height = 540;
        private Texture2D _texture;
        private byte[] _rgbaBytes;
        private string _currentUrl = "https://www.google.com";
        private string _currentTitle = "Spatial Web";
        private bool _isLoading;
        private float _metaPollTimer;
        private bool _initialized;

#if UNITY_ANDROID && !UNITY_EDITOR
        private AndroidJavaClass _pluginClass;
#endif

        public Texture2D OutputTexture => _texture;
        public string CurrentUrl => _currentUrl;
        public string CurrentTitle => _currentTitle;
        public bool IsLoading => _isLoading;
        public bool IsLiveNativeWebView => _webId > 0 && Application.platform == RuntimePlatform.Android && !Application.isEditor;
        public int TextureWidth => _width;
        public int TextureHeight => _height;

        public event Action<string, string, bool> PageMetadataChanged;

        public void Initialize(int width, int height, string initialUrl)
        {
            _width = Mathf.Clamp(width, 256, 1280);
            _height = Mathf.Clamp(height, 256, 720);
            if (!string.IsNullOrWhiteSpace(initialUrl)) _currentUrl = initialUrl;

            EnsureTexture();
            PaintPreviewSurface("Spatial Web Ready", _currentUrl);

#if UNITY_ANDROID && !UNITY_EDITOR
            if (_webId <= 0)
            {
                try
                {
                    _pluginClass = new AndroidJavaClass(JavaClass);
                    using var up = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                    AndroidJavaObject activity = up.GetStatic<AndroidJavaObject>("currentActivity");
                    _webId = _pluginClass.CallStatic<int>("createWebView", activity, _width, _height, _currentUrl);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[NEXORA WebView] Native offscreen WebView init failed: {ex.Message}");
                }
            }
#endif
            _initialized = true;
        }

        private void EnsureTexture()
        {
            if (_texture != null && _texture.width == _width && _texture.height == _height) return;
            if (_texture != null)
            {
                if (Application.isPlaying) Destroy(_texture);
                else DestroyImmediate(_texture);
            }
            _texture = new Texture2D(_width, _height, TextureFormat.RGBA32, false)
            {
                name = "NexoraWebViewTexture",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            _rgbaBytes = new byte[_width * _height * 4];
        }

        private void Update()
        {
            if (!_initialized) return;

#if UNITY_ANDROID && !UNITY_EDITOR
            if (_webId > 0 && _pluginClass != null)
            {
                if (_pluginClass.CallStatic<bool>("hasNewFrame", _webId))
                {
                    sbyte[] raw = _pluginClass.CallStatic<sbyte[]>("consumeLatestFrame", _webId);
                    if (raw != null && raw.Length == _rgbaBytes.Length)
                    {
                        Buffer.BlockCopy(raw, 0, _rgbaBytes, 0, raw.Length);
                        _texture.LoadRawTextureData(_rgbaBytes);
                        _texture.Apply(false, false);
                    }
                }

                _metaPollTimer += Time.unscaledDeltaTime;
                if (_metaPollTimer >= 0.35f)
                {
                    _metaPollTimer = 0f;
                    string u = _pluginClass.CallStatic<string>("getCurrentUrl", _webId);
                    string t = _pluginClass.CallStatic<string>("getCurrentTitle", _webId);
                    bool loading = _pluginClass.CallStatic<bool>("isLoading", _webId);
                    if (u != _currentUrl || t != _currentTitle || loading != _isLoading)
                    {
                        if (!string.IsNullOrEmpty(u)) _currentUrl = u;
                        if (!string.IsNullOrEmpty(t)) _currentTitle = t;
                        _isLoading = loading;
                        PageMetadataChanged?.Invoke(_currentUrl, _currentTitle, _isLoading);
                    }
                }
            }
#endif
        }

        private void OnDestroy()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (_webId > 0 && _pluginClass != null)
            {
                try { _pluginClass.CallStatic("destroyWebView", _webId); } catch { }
                _pluginClass.Dispose();
                _pluginClass = null;
            }
#endif
            _webId = 0;
            if (_texture != null)
            {
                if (Application.isPlaying) Destroy(_texture);
                else DestroyImmediate(_texture);
                _texture = null;
            }
        }

        public void LoadUrl(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return;
            _currentUrl = url;
            _isLoading = true;
#if UNITY_ANDROID && !UNITY_EDITOR
            if (_webId > 0 && _pluginClass != null)
            {
                _pluginClass.CallStatic("loadUrl", _webId, url);
            }
#else
            PaintPreviewSurface("Editor Spatial Browser Preview", url);
            _isLoading = false;
#endif
            PageMetadataChanged?.Invoke(_currentUrl, _currentTitle, _isLoading);
        }

        public void GoBack()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (_webId > 0 && _pluginClass != null) _pluginClass.CallStatic("goBack", _webId);
#endif
        }

        public void GoForward()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (_webId > 0 && _pluginClass != null) _pluginClass.CallStatic("goForward", _webId);
#endif
        }

        public void Reload()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (_webId > 0 && _pluginClass != null) _pluginClass.CallStatic("reload", _webId);
#endif
        }

        public void EvaluateJavascript(string js)
        {
            if (string.IsNullOrEmpty(js)) return;
#if UNITY_ANDROID && !UNITY_EDITOR
            if (_webId > 0 && _pluginClass != null) _pluginClass.CallStatic("evaluateJavascript", _webId, js);
#endif
        }

        public void DispatchNormalizedTouch(int androidMotionAction, Vector2 uvTopLeft)
        {
            float x = Mathf.Clamp01(uvTopLeft.x) * _width;
            float y = Mathf.Clamp01(uvTopLeft.y) * _height;
#if UNITY_ANDROID && !UNITY_EDITOR
            if (_webId > 0 && _pluginClass != null)
            {
                _pluginClass.CallStatic("dispatchTouch", _webId, androidMotionAction, x, y);
            }
#endif
        }

        public void DispatchNormalizedScroll(Vector2 uvTopLeft, float deltaX, float deltaY)
        {
            float x = Mathf.Clamp01(uvTopLeft.x) * _width;
            float y = Mathf.Clamp01(uvTopLeft.y) * _height;
#if UNITY_ANDROID && !UNITY_EDITOR
            if (_webId > 0 && _pluginClass != null)
            {
                _pluginClass.CallStatic("dispatchScroll", _webId, x, y, deltaX, deltaY);
            }
#endif
        }

        public void InjectText(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
#if UNITY_ANDROID && !UNITY_EDITOR
            if (_webId > 0 && _pluginClass != null)
            {
                _pluginClass.CallStatic("injectText", _webId, text);
            }
#endif
        }

        public void InjectAndroidKeyCode(int androidKeyCode)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (_webId > 0 && _pluginClass != null)
            {
                _pluginClass.CallStatic("injectKeyCode", _webId, androidKeyCode);
            }
#endif
        }

        private void PaintPreviewSurface(string headline, string url)
        {
            if (_texture == null || _rgbaBytes == null) return;
            // Clean dark glass gradient backdrop for Editor & pre-first-frame native WebView startup
            for (int y = 0; y < _height; y++)
            {
                float ny = y / (float)Mathf.Max(1, _height - 1);
                byte r = (byte)(12 + ny * 10);
                byte g = (byte)(18 + ny * 16);
                byte b = (byte)(34 + ny * 26);
                for (int x = 0; x < _width; x++)
                {
                    int idx = (y * _width + x) * 4;
                    _rgbaBytes[idx] = r;
                    _rgbaBytes[idx + 1] = g;
                    _rgbaBytes[idx + 2] = b;
                    _rgbaBytes[idx + 3] = 255;
                }
            }
            _texture.LoadRawTextureData(_rgbaBytes);
            _texture.Apply(false, false);
            _currentTitle = headline;
        }
    }

    /// <summary>
    /// Attaches to a RawImage displaying AndroidWebViewTextureBridge and forwards pointer/hand-pinch
    /// clicks, drags, and two-finger scrolls directly into the Android Chromium WebView.
    /// </summary>
    public sealed class SpatialWebSurfaceInput : MonoBehaviour,
        IPointerDownHandler, IDragHandler, IPointerUpHandler, IScrollHandler, ISpatialScrollSurface
    {
        private const int MotionActionDown = 0;
        private const int MotionActionUp = 1;
        private const int MotionActionMove = 2;

        private RectTransform _rect;
        private AndroidWebViewTextureBridge _bridge;
        private Action _onSurfaceInteracted;
        private bool _pointerDown;

        public void Bind(AndroidWebViewTextureBridge bridge, Action onSurfaceInteracted = null)
        {
            _rect = GetComponent<RectTransform>();
            _bridge = bridge;
            _onSurfaceInteracted = onSurfaceInteracted;
        }

        public bool TryPointerToTopLeftUv(Vector2 screenPos, Camera eventCam, out Vector2 uvTopLeft)
        {
            uvTopLeft = new Vector2(0.5f, 0.5f);
            if (_rect == null) _rect = GetComponent<RectTransform>();
            if (_rect == null) return false;

            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_rect, screenPos, eventCam, out Vector2 local))
            {
                return false;
            }
            Rect r = _rect.rect;
            if (r.width <= 1f || r.height <= 1f) return false;
            float u = Mathf.Clamp01((local.x - r.x) / r.width);
            float vBottomUp = Mathf.Clamp01((local.y - r.y) / r.height);
            uvTopLeft = new Vector2(u, 1f - vBottomUp);
            return true;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            _onSurfaceInteracted?.Invoke();
            if (_bridge == null || !TryPointerToTopLeftUv(eventData.position, eventData.pressEventCamera ?? eventData.enterEventCamera, out Vector2 uv))
                return;
            _pointerDown = true;
            _bridge.DispatchNormalizedTouch(MotionActionDown, uv);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!_pointerDown || _bridge == null) return;
            if (TryPointerToTopLeftUv(eventData.position, eventData.pressEventCamera ?? eventData.enterEventCamera, out Vector2 uv))
            {
                _bridge.DispatchNormalizedTouch(MotionActionMove, uv);
            }
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (!_pointerDown || _bridge == null) return;
            _pointerDown = false;
            if (TryPointerToTopLeftUv(eventData.position, eventData.pressEventCamera ?? eventData.enterEventCamera, out Vector2 uv))
            {
                _bridge.DispatchNormalizedTouch(MotionActionUp, uv);
            }
        }

        public void OnScroll(PointerEventData eventData)
        {
            if (_bridge == null) return;
            if (TryPointerToTopLeftUv(eventData.position, eventData.enterEventCamera, out Vector2 uv))
            {
                _bridge.DispatchNormalizedScroll(uv, eventData.scrollDelta.x * 3.5f, eventData.scrollDelta.y * 3.5f);
            }
        }

        public void ApplyAirScroll(Vector2 scrollDelta, Vector2 screenPos, Camera rayCam)
        {
            if (_bridge == null) return;
            TryPointerToTopLeftUv(screenPos, rayCam, out Vector2 uv);
            _bridge.DispatchNormalizedScroll(uv, -scrollDelta.x * 16f, scrollDelta.y * 16f);
        }
    }
}
