using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Nexora.Core;
using Nexora.UI;

namespace Nexora.Apps
{
    /// <summary>
    /// Spatial Image Gallery scanning local PNG/JPG photos (including saved Whiteboard captures)
    /// alongside bundled procedural NEXORA XR spatial artwork with zoom, navigation, and metadata.
    /// </summary>
    public sealed class GalleryApp : MonoBehaviour
    {
        private sealed class GalleryEntry
        {
            public string Title;
            public string SourceTag;
            public string FilePath;
            public Texture2D Texture;
            public bool OwnsTexture;
        }

        private readonly List<GalleryEntry> _entries = new List<GalleryEntry>();
        private readonly List<GameObject> _thumbButtons = new List<GameObject>();

        private RawImage _previewImage;
        private RectTransform _previewRect;
        private Transform _thumbContent;
        private TextMeshProUGUI _titleText;
        private TextMeshProUGUI _metaText;
        private TextMeshProUGUI _zoomLabel;

        private ProceduralGlassSprites _sprites;
        private NexoraAudioSynth _audio;
        private int _currentIndex;
        private float _zoom = 1.0f;
        private float _rotationDeg;
        private bool _slideshowActive;
        private float _slideshowTimer;
        private TextMeshProUGUI _slideshowLabel;

        public int ImageCount => _entries.Count;

        public void BuildUI(RectTransform contentRoot, ProceduralGlassSprites sprites, NexoraAudioSynth audio)
        {
            _sprites = sprites;
            _audio = audio;

            // Main Image Viewport (top 72%)
            var stage = WindowChromeFactory.CreateUIObject("GalleryStage", contentRoot);
            var stageRect = stage.GetComponent<RectTransform>();
            stageRect.anchorMin = new Vector2(0f, 0f);
            stageRect.anchorMax = new Vector2(1f, 1f);
            stageRect.offsetMin = new Vector2(6f, 128f);
            stageRect.offsetMax = new Vector2(-6f, -6f);

            var stageBg = stage.AddComponent<UnityEngine.UI.Image>();
            stageBg.sprite = sprites.GlassPanel;
            stageBg.type = UnityEngine.UI.Image.Type.Sliced;
            stageBg.color = new Color(0.03f, 0.05f, 0.10f, 0.92f);
            stage.AddComponent<RectMask2D>();

            var previewGo = WindowChromeFactory.CreateUIObject("PreviewImage", stage.transform);
            _previewRect = previewGo.GetComponent<RectTransform>();
            _previewRect.anchorMin = Vector2.zero;
            _previewRect.anchorMax = Vector2.one;
            _previewRect.offsetMin = new Vector2(8f, 8f);
            _previewRect.offsetMax = new Vector2(-8f, -44f);
            _previewImage = previewGo.AddComponent<RawImage>();
            _previewImage.color = Color.white;
            _previewImage.raycastTarget = false;

            // Info Overlay
            var infoBar = WindowChromeFactory.CreateUIObject("InfoOverlay", stage.transform);
            var infoRect = infoBar.GetComponent<RectTransform>();
            infoRect.anchorMin = new Vector2(0f, 1f);
            infoRect.anchorMax = new Vector2(1f, 1f);
            infoRect.pivot = new Vector2(0.5f, 1f);
            infoRect.offsetMin = new Vector2(10f, -40f);
            infoRect.offsetMax = new Vector2(-10f, -6f);
            var infoBg = infoBar.AddComponent<UnityEngine.UI.Image>();
            infoBg.sprite = sprites.GlassPill;
            infoBg.type = UnityEngine.UI.Image.Type.Sliced;
            infoBg.color = new Color(0.05f, 0.08f, 0.15f, 0.84f);
            infoBg.raycastTarget = false;

            _titleText = WindowChromeFactory.CreateTMP("ImageTitle", infoBar.transform, "Gallery", 15, FontStyles.Bold, NexoraTheme.TextPrimary, TextAlignmentOptions.MidlineLeft);
            WindowChromeFactory.StretchFull(_titleText.gameObject, new Vector2(16f, 0f), new Vector2(-200f, 0f));
            _titleText.raycastTarget = false;

            _metaText = WindowChromeFactory.CreateTMP("ImageMeta", infoBar.transform, "", 13, FontStyles.Normal, NexoraTheme.AccentCyan, TextAlignmentOptions.MidlineRight);
            WindowChromeFactory.StretchFull(_metaText.gameObject, new Vector2(200f, 0f), new Vector2(-16f, 0f));
            _metaText.raycastTarget = false;

            // Thumbnail Scroll Strip + Control Row at Bottom
            var bottom = WindowChromeFactory.CreateUIObject("GalleryBottom", contentRoot);
            var bRect = bottom.GetComponent<RectTransform>();
            bRect.anchorMin = new Vector2(0f, 0f);
            bRect.anchorMax = new Vector2(1f, 0f);
            bRect.pivot = new Vector2(0.5f, 0f);
            bRect.offsetMin = new Vector2(6f, 4f);
            bRect.offsetMax = new Vector2(-6f, 122f);

            var scrollGo = WindowChromeFactory.CreateUIObject("ThumbScroll", bottom.transform);
            var sRect = scrollGo.GetComponent<RectTransform>();
            sRect.anchorMin = new Vector2(0f, 1f);
            sRect.anchorMax = new Vector2(1f, 1f);
            sRect.pivot = new Vector2(0.5f, 1f);
            sRect.offsetMin = new Vector2(0f, -56f);
            sRect.offsetMax = new Vector2(0f, 0f);
            var scroll = scrollGo.AddComponent<ScrollRect>();
            scroll.vertical = false;
            scroll.horizontal = true;
            scroll.inertia = true;

            var vp = WindowChromeFactory.CreateUIObject("Viewport", scrollGo.transform);
            WindowChromeFactory.StretchFull(vp, Vector2.zero, Vector2.zero);
            vp.AddComponent<UnityEngine.UI.Image>().color = new Color(0f, 0f, 0f, 0f);
            vp.AddComponent<RectMask2D>();
            scroll.viewport = vp.GetComponent<RectTransform>();

            var content = WindowChromeFactory.CreateUIObject("ThumbsContent", vp.transform);
            var cRt = content.GetComponent<RectTransform>();
            cRt.anchorMin = new Vector2(0f, 0f);
            cRt.anchorMax = new Vector2(0f, 1f);
            cRt.pivot = new Vector2(0f, 0.5f);
            cRt.sizeDelta = new Vector2(0f, 0f);
            var hlg = content.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 8f;
            hlg.padding = new RectOffset(4, 4, 2, 2);
            hlg.childControlWidth = false;
            hlg.childControlHeight = true;
            hlg.childForceExpandHeight = true;
            var csf = content.AddComponent<ContentSizeFitter>();
            csf.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            csf.verticalFit = ContentSizeFitter.FitMode.Unconstrained;
            scroll.content = cRt;
            _thumbContent = content.transform;

            var ctrlRow = WindowChromeFactory.CreateUIObject("CtrlRow", bottom.transform);
            var crRect = ctrlRow.GetComponent<RectTransform>();
            crRect.anchorMin = new Vector2(0f, 0f);
            crRect.anchorMax = new Vector2(1f, 0f);
            crRect.pivot = new Vector2(0.5f, 0f);
            crRect.offsetMin = new Vector2(0f, 4f);
            crRect.offsetMax = new Vector2(0f, 52f);
            var ch = ctrlRow.AddComponent<HorizontalLayoutGroup>();
            ch.spacing = 8f;
            ch.childControlWidth = true;
            ch.childControlHeight = true;
            ch.childForceExpandWidth = true;
            ch.childForceExpandHeight = true;

            WindowChromeFactory.CreateGlassButton(ctrlRow.transform, sprites, audio, "PrevImgBtn", "<<", NexoraTheme.ButtonNormal, 14, () => StepImage(-1), singleLineAutoSize: true);
            WindowChromeFactory.CreateGlassButton(ctrlRow.transform, sprites, audio, "ZoomOutBtn", "Z-", NexoraTheme.ButtonNormal, 13, () => AdjustZoom(-0.35f), singleLineAutoSize: true);
            var zoomBtn = WindowChromeFactory.CreateGlassButton(ctrlRow.transform, sprites, audio, "ZoomResetBtn", "100%", NexoraTheme.ButtonNormal, 13, () => SetZoom(1.0f), singleLineAutoSize: true);
            _zoomLabel = zoomBtn.GetComponentInChildren<TextMeshProUGUI>();
            WindowChromeFactory.CreateGlassButton(ctrlRow.transform, sprites, audio, "ZoomInBtn", "Z+", NexoraTheme.ButtonNormal, 13, () => AdjustZoom(0.35f), singleLineAutoSize: true);
            WindowChromeFactory.CreateGlassButton(ctrlRow.transform, sprites, audio, "RotateImgBtn", "Rot 90", NexoraTheme.ButtonNormal, 12, RotateImage90, singleLineAutoSize: true);
            var ssBtn = WindowChromeFactory.CreateGlassButton(ctrlRow.transform, sprites, audio, "SlideshowBtn", "Slide OFF", NexoraTheme.ButtonNormal, 12, ToggleSlideshow, singleLineAutoSize: true);
            _slideshowLabel = ssBtn.GetComponentInChildren<TextMeshProUGUI>();
            WindowChromeFactory.CreateGlassButton(ctrlRow.transform, sprites, audio, "NextImgBtn", ">>", NexoraTheme.ButtonNormal, 14, () => StepImage(1), singleLineAutoSize: true);
            WindowChromeFactory.CreateGlassButton(ctrlRow.transform, sprites, audio, "PickImgBtn", "Pick", new Color(0.16f, 0.56f, 0.78f, 0.92f), 13, PickOrScanImages, singleLineAutoSize: true);

            ScanImages();
        }

        public void ToggleSlideshow()
        {
            _slideshowActive = !_slideshowActive;
            _slideshowTimer = 0f;
            if (_slideshowLabel != null) _slideshowLabel.text = _slideshowActive ? "Slide ON" : "Slide OFF";
        }

        public void RotateImage90()
        {
            _rotationDeg = (_rotationDeg + 90f) % 360f;
            if (_previewRect != null) _previewRect.localRotation = Quaternion.Euler(0f, 0f, -_rotationDeg);
        }

        private void PickOrScanImages()
        {
            if (AndroidSystemBridge.Instance.IsNativePickerSupported)
            {
                AndroidSystemBridge.Instance.OpenSystemFilePicker("image/*", path =>
                {
                    if (!string.IsNullOrEmpty(path) && File.Exists(path))
                    {
                        _entries.Insert(0, new GalleryEntry
                        {
                            Title = Path.GetFileNameWithoutExtension(path),
                            SourceTag = "Picked Photo",
                            FilePath = path,
                            OwnsTexture = true
                        });
                        _currentIndex = 0;
                        _rotationDeg = 0f;
                        RebuildThumbnails();
                        DisplayCurrentImage();
                    }
                    else
                    {
                        RequestPermissionAndScan();
                    }
                });
            }
            else
            {
                RequestPermissionAndScan();
            }
        }

        private void Update()
        {
            if (!_slideshowActive || _entries.Count <= 1) return;
            _slideshowTimer += Time.unscaledDeltaTime;
            if (_slideshowTimer >= 3.5f)
            {
                _slideshowTimer = 0f;
                StepImage(1);
            }
        }

        public void RequestPermissionAndScan()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            const string readImgPerm = "android.permission.READ_MEDIA_IMAGES";
            if (!UnityEngine.Android.Permission.HasUserAuthorizedPermission(readImgPerm))
            {
                var callbacks = new UnityEngine.Android.PermissionCallbacks();
                callbacks.PermissionGranted += _ => ScanImages();
                callbacks.PermissionDenied += _ => ScanImages();
                UnityEngine.Android.Permission.RequestUserPermission(readImgPerm, callbacks);
                return;
            }
#endif
            ScanImages();
        }

        public void ScanImages()
        {
            ClearEntries();

            TryScanImageDirectory(Application.persistentDataPath, "Saved Capture");
#if UNITY_ANDROID && !UNITY_EDITOR
            TryScanImageDirectory("/storage/emulated/0/Pictures", "Pictures");
            TryScanImageDirectory("/storage/emulated/0/DCIM/Camera", "Camera");
            TryScanImageDirectory("/storage/emulated/0/Download", "Downloads");
#endif

            // Built-in procedural NEXORA XR spatial photography
            AddProceduralEntry("Quantum Horizon", "Showcase", 320, 180, (nx, ny) =>
            {
                float wave = Mathf.Sin(nx * 9f) * 0.14f + 0.45f;
                float band = Mathf.Exp(-Mathf.Abs(ny - wave) * 14f);
                return new Color(0.05f + band * 0.25f, 0.10f + band * 0.75f + (1f - ny) * 0.12f, 0.22f + band * 0.95f, 1f);
            });
            AddProceduralEntry("Holo Prism Grid", "Showcase", 320, 180, (nx, ny) =>
            {
                float grid = Mathf.Max(Mathf.Pow(Mathf.Abs(Mathf.Cos(nx * 24f)), 14f), Mathf.Pow(Mathf.Abs(Mathf.Cos(ny * 14f)), 14f));
                return new Color(0.08f + grid * 0.50f, 0.05f + grid * 0.30f, 0.18f + grid * 0.85f + ny * 0.18f, 1f);
            });
            AddProceduralEntry("Solar Corona", "Showcase", 320, 180, (nx, ny) =>
            {
                float d = Vector2.Distance(new Vector2(nx, ny), new Vector2(0.5f, 0.5f));
                float ring = Mathf.Exp(-Mathf.Abs(d - 0.24f) * 18f);
                return new Color(0.08f + ring * 0.95f, 0.06f + ring * 0.65f, 0.14f + ring * 0.25f, 1f);
            });
            AddProceduralEntry("Emerald Aurora", "Showcase", 320, 180, (nx, ny) =>
            {
                float arc = Mathf.Sin(nx * 7f + ny * 3f) * 0.5f + 0.5f;
                return new Color(0.04f + arc * 0.14f, 0.16f + arc * 0.68f * (1f - ny * 0.4f), 0.20f + arc * 0.48f, 1f);
            });

            _currentIndex = 0;
            RebuildThumbnails();
            DisplayCurrentImage();
        }

        private void TryScanImageDirectory(string dir, string tag)
        {
            try
            {
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;
                string[] files = Directory.GetFiles(dir);
                int count = 0;
                foreach (string f in files)
                {
                    if (count >= 12) break;
                    string ext = Path.GetExtension(f).ToLowerInvariant();
                    if (ext == ".png" || ext == ".jpg" || ext == ".jpeg")
                    {
                        _entries.Add(new GalleryEntry
                        {
                            Title = Path.GetFileNameWithoutExtension(f),
                            SourceTag = tag,
                            FilePath = f,
                            Texture = null,
                            OwnsTexture = true
                        });
                        count++;
                    }
                }
            }
            catch (Exception)
            {
                // Android scoped storage restricts unpermitted external directories gracefully
            }
        }

        private void AddProceduralEntry(string title, string tag, int w, int h, Func<float, float, Color> pixelFn)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                float ny = y / (float)h;
                for (int x = 0; x < w; x++)
                {
                    px[y * w + x] = pixelFn(x / (float)w, ny);
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            _entries.Add(new GalleryEntry { Title = title, SourceTag = tag, Texture = tex, OwnsTexture = true });
        }

        private void RebuildThumbnails()
        {
            foreach (var go in _thumbButtons)
            {
                if (go != null) Destroy(go);
            }
            _thumbButtons.Clear();

            for (int i = 0; i < _entries.Count; i++)
            {
                int idx = i;
                var entry = _entries[i];
                Color col = idx == _currentIndex ? new Color(0.18f, 0.56f, 0.80f, 0.92f) : NexoraTheme.ButtonNormal;
                var btn = WindowChromeFactory.CreateGlassButton(_thumbContent, _sprites, _audio, $"Thumb_{i}", entry.Title, col, 13, () =>
                {
                    _currentIndex = idx;
                    _zoom = 1.0f;
                    RebuildThumbnails();
                    DisplayCurrentImage();
                });
                btn.gameObject.AddComponent<LayoutElement>().preferredWidth = 144f;
                _thumbButtons.Add(btn.gameObject);
            }
        }

        public void StepImage(int delta)
        {
            if (_entries.Count == 0) return;
            _currentIndex = (_currentIndex + delta + _entries.Count) % _entries.Count;
            _zoom = 1.0f;
            _rotationDeg = 0f;
            if (_previewRect != null) _previewRect.localRotation = Quaternion.identity;
            RebuildThumbnails();
            DisplayCurrentImage();
        }

        private void AdjustZoom(float delta) => SetZoom(_zoom + delta);

        private void SetZoom(float z)
        {
            _zoom = Mathf.Clamp(z, 1.0f, 3.0f);
            if (_previewRect != null) _previewRect.localScale = new Vector3(_zoom, _zoom, 1f);
            if (_zoomLabel != null) _zoomLabel.text = $"{Mathf.RoundToInt(_zoom * 100)}%";
        }

        private void DisplayCurrentImage()
        {
            if (_entries.Count == 0) return;
            var entry = _entries[_currentIndex];
            if (entry.Texture == null && !string.IsNullOrEmpty(entry.FilePath) && File.Exists(entry.FilePath))
            {
                byte[] bytes = File.ReadAllBytes(entry.FilePath);
                var loaded = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (loaded.LoadImage(bytes))
                {
                    entry.Texture = loaded;
                }
                else
                {
                    Destroy(loaded);
                }
            }

            if (_previewImage != null) _previewImage.texture = entry.Texture;
            if (_titleText != null) _titleText.text = $"{_currentIndex + 1}/{_entries.Count} · {entry.Title}";
            if (_metaText != null && entry.Texture != null)
            {
                _metaText.text = $"{entry.SourceTag} · {entry.Texture.width}x{entry.Texture.height}";
            }
            SetZoom(_zoom);
        }

        private void ClearEntries()
        {
            foreach (var e in _entries)
            {
                if (e.OwnsTexture && e.Texture != null) Destroy(e.Texture);
            }
            _entries.Clear();
        }

        private void OnDestroy()
        {
            ClearEntries();
        }
    }
}
