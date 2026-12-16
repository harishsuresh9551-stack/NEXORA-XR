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
    /// Spatial PDF & Document Viewer:
    /// - Uses native Android PdfRenderer (API 21+) to rasterize local .pdf files cleanly with zero external C++ plugin conflicts.
    /// - Supports scanning local .txt/.md/.pdf files plus a bundled multi-page NEXORA XR Spatial Guide.
    /// </summary>
    public sealed class DocumentReaderApp : MonoBehaviour
    {
        private sealed class DocEntry
        {
            public string Title;
            public string FilePath;
            public bool IsPdf;
            public string[] TextPages;
            public int PageCount;
        }

        private readonly List<DocEntry> _docs = new List<DocEntry>();
        private TextMeshProUGUI _docTitleText;
        private TextMeshProUGUI _pageBadgeText;
        private TextMeshProUGUI _zoomLabel;
        private TextMeshProUGUI _bodyText;
        private RawImage _pdfPageImage;
        private RectTransform _pdfRect;

        private int _docIndex;
        private int _pageIndex;
        private float _zoom = 1.0f;
        private Texture2D _renderedPdfTex;

        public int DocumentCount => _docs.Count;

        public void BuildUI(RectTransform contentRoot, ProceduralGlassSprites sprites, NexoraAudioSynth audio)
        {
            // Top Doc & Page Controls Bar
            var topBar = WindowChromeFactory.CreateUIObject("DocControls", contentRoot);
            var topRect = topBar.GetComponent<RectTransform>();
            topRect.anchorMin = new Vector2(0f, 1f);
            topRect.anchorMax = new Vector2(1f, 1f);
            topRect.pivot = new Vector2(0.5f, 1f);
            topRect.offsetMin = new Vector2(6f, -52f);
            topRect.offsetMax = new Vector2(-6f, -4f);
            var h = topBar.AddComponent<HorizontalLayoutGroup>();
            h.spacing = 6f;
            h.childControlWidth = true;
            h.childControlHeight = true;
            h.childForceExpandWidth = true;
            h.childForceExpandHeight = true;

            WindowChromeFactory.CreateGlassButton(topBar.transform, sprites, audio, "PrevDocBtn", "< Doc", NexoraTheme.ButtonNormal, 13, () => StepDoc(-1), singleLineAutoSize: true);
            WindowChromeFactory.CreateGlassButton(topBar.transform, sprites, audio, "NextDocBtn", "Doc >", NexoraTheme.ButtonNormal, 13, () => StepDoc(1), singleLineAutoSize: true);
            WindowChromeFactory.CreateGlassButton(topBar.transform, sprites, audio, "PrevPageBtn", "< Page", NexoraTheme.ButtonNormal, 13, () => StepPage(-1), singleLineAutoSize: true);
            WindowChromeFactory.CreateGlassButton(topBar.transform, sprites, audio, "NextPageBtn", "Page >", NexoraTheme.ButtonNormal, 13, () => StepPage(1), singleLineAutoSize: true);
            WindowChromeFactory.CreateGlassButton(topBar.transform, sprites, audio, "ZoomOutDoc", "Z-", NexoraTheme.ButtonNormal, 13, () => SetZoom(_zoom - 0.2f), singleLineAutoSize: true);
            var zBtn = WindowChromeFactory.CreateGlassButton(topBar.transform, sprites, audio, "ZoomResetDoc", "100%", NexoraTheme.ButtonNormal, 13, () => SetZoom(1.0f), singleLineAutoSize: true);
            _zoomLabel = zBtn.GetComponentInChildren<TextMeshProUGUI>();
            WindowChromeFactory.CreateGlassButton(topBar.transform, sprites, audio, "ZoomInDoc", "Z+", NexoraTheme.ButtonNormal, 13, () => SetZoom(_zoom + 0.2f), singleLineAutoSize: true);
            WindowChromeFactory.CreateGlassButton(topBar.transform, sprites, audio, "PickPdfBtn", "Pick PDF", NexoraTheme.ButtonNormal, 13, PickOrScanPdf, singleLineAutoSize: true);
            WindowChromeFactory.CreateGlassButton(topBar.transform, sprites, audio, "RescanDocBtn", "Scan", new Color(0.16f, 0.56f, 0.78f, 0.92f), 13, ScanDocuments, singleLineAutoSize: true);

            // Title & Page Header
            var subHeader = WindowChromeFactory.CreateUIObject("DocSubHeader", contentRoot);
            var subRect = subHeader.GetComponent<RectTransform>();
            subRect.anchorMin = new Vector2(0f, 1f);
            subRect.anchorMax = new Vector2(1f, 1f);
            subRect.pivot = new Vector2(0.5f, 1f);
            subRect.offsetMin = new Vector2(6f, -86f);
            subRect.offsetMax = new Vector2(-6f, -56f);
            var sBg = subHeader.AddComponent<UnityEngine.UI.Image>();
            sBg.sprite = sprites.GlassPill;
            sBg.type = UnityEngine.UI.Image.Type.Sliced;
            sBg.color = NexoraTheme.GlassSurfaceCard;
            sBg.raycastTarget = false;

            _docTitleText = WindowChromeFactory.CreateTMP("DocTitle", subHeader.transform, "Manual", 14, FontStyles.Bold, NexoraTheme.TextPrimary, TextAlignmentOptions.MidlineLeft);
            WindowChromeFactory.StretchFull(_docTitleText.gameObject, new Vector2(14f, 0f), new Vector2(-130f, 0f));
            _docTitleText.raycastTarget = false;

            _pageBadgeText = WindowChromeFactory.CreateTMP("PageBadge", subHeader.transform, "Page 1/1", 13, FontStyles.Bold, NexoraTheme.AccentCyan, TextAlignmentOptions.MidlineRight);
            WindowChromeFactory.StretchFull(_pageBadgeText.gameObject, new Vector2(140f, 0f), new Vector2(-14f, 0f));
            _pageBadgeText.raycastTarget = false;

            // Scrollable Viewport (supports both native Android PDF pages & scrollable text pages)
            var scrollGo = WindowChromeFactory.CreateUIObject("DocScroll", contentRoot);
            WindowChromeFactory.StretchFull(scrollGo, new Vector2(6f, 6f), new Vector2(-6f, -92f));
            var docBg = scrollGo.AddComponent<UnityEngine.UI.Image>();
            docBg.sprite = sprites.GlassPanel;
            docBg.type = UnityEngine.UI.Image.Type.Sliced;
            docBg.color = new Color(0.03f, 0.05f, 0.10f, 0.92f);

            var scroll = scrollGo.AddComponent<ScrollRect>();
            scroll.vertical = true;
            scroll.horizontal = true;
            scroll.inertia = true;

            var vp = WindowChromeFactory.CreateUIObject("Viewport", scrollGo.transform);
            WindowChromeFactory.StretchFull(vp, new Vector2(8f, 8f), new Vector2(-8f, -8f));
            var vpImg = vp.AddComponent<UnityEngine.UI.Image>();
            vpImg.color = new Color(0f, 0f, 0f, 0f);
            vpImg.raycastTarget = true;
            vp.AddComponent<RectMask2D>();
            scroll.viewport = vp.GetComponent<RectTransform>();

            var content = WindowChromeFactory.CreateUIObject("DocContent", vp.transform);
            var contentRt = content.GetComponent<RectTransform>();
            contentRt.anchorMin = new Vector2(0f, 1f);
            contentRt.anchorMax = new Vector2(1f, 1f);
            contentRt.pivot = new Vector2(0.5f, 1f);
            contentRt.sizeDelta = new Vector2(0f, 440f);
            scroll.content = contentRt;

            _bodyText = WindowChromeFactory.CreateTMP("TextContent", content.transform, "", 16, FontStyles.Normal, NexoraTheme.TextPrimary, TextAlignmentOptions.TopLeft);
            WindowChromeFactory.StretchFull(_bodyText.gameObject, new Vector2(16f, 14f), new Vector2(-16f, -14f));
            _bodyText.raycastTarget = false;

            var pdfGo = WindowChromeFactory.CreateUIObject("PdfRasterView", content.transform);
            _pdfRect = pdfGo.GetComponent<RectTransform>();
            WindowChromeFactory.StretchFull(pdfGo, new Vector2(10f, 10f), new Vector2(-10f, -10f));
            _pdfPageImage = pdfGo.AddComponent<RawImage>();
            _pdfPageImage.raycastTarget = false;
            pdfGo.SetActive(false);

            ScanDocuments();
        }

        public void PickOrScanPdf()
        {
            if (AndroidSystemBridge.Instance.IsNativePickerSupported)
            {
                AndroidSystemBridge.Instance.OpenSystemFilePicker("application/pdf", path =>
                {
                    if (!string.IsNullOrEmpty(path) && File.Exists(path))
                    {
                        int pages = QueryAndroidPdfPageCount(path);
                        _docs.Insert(0, new DocEntry
                        {
                            Title = Path.GetFileName(path),
                            FilePath = path,
                            IsPdf = true,
                            PageCount = Math.Max(1, pages)
                        });
                        _docIndex = 0;
                        _pageIndex = 0;
                        DisplayCurrentPage();
                    }
                    else
                    {
                        ScanDocuments();
                    }
                });
            }
            else
            {
                ScanDocuments();
            }
        }

        public void ScanDocuments()
        {
            _docs.Clear();

            TryScanFolder(Application.persistentDataPath);
#if UNITY_ANDROID && !UNITY_EDITOR
            TryScanFolder("/storage/emulated/0/Download");
            TryScanFolder("/storage/emulated/0/Documents");
#endif

            _docs.Add(new DocEntry
            {
                Title = "NEXORA XR Reference Manual",
                IsPdf = false,
                PageCount = 4,
                TextPages = new[]
                {
                    "NEXORA XR — Spatial Computing Workspace\nDesigned by HARISH SAI KRISHNAN\n\nPage 1 · Mixed Reality Architecture\n\n• Fullscreen live smartphone rear-camera passthrough over URP 17.7.\n• 6DoF World-Anchored spatial hubs track physical room translation and orientation using Google ARCore.\n• Horizontal & vertical plane detection surfaces tables, desks, and walls cleanly.",
                    "Page 2 · Spatial Window & Depth Controls\n\n• Drag any floating window using its header bar or bottom Vision-style grab pill.\n• Pinch with two fingers to zoom smoothly between 55% and 185%.\n• Twist two fingers or tap [R] to orient windows along your spatial arc.\n• Use [D-] and [D+] chrome buttons or Settings to adjust viewing distance (0.9m – 2.6m).",
                    "Page 3 · Integrated Productivity Suite\n\n• Curved Media Player: Watch bundled or local Android videos with Speed, Scrubber, Audio & Cinema Expand.\n• Image Gallery & Whiteboard: Sketch freehand notes or diagrams, save PNG captures, and inspect photos in space.\n• Document Reader: Reads local .txt/.md and uses Android OS PdfRenderer natively for .pdf documents.\n• Interactive 3D Viewer, Notes, Scientific Calculator, World Clock & Calendar.",
                    "Page 4 · Diagnostics, Privacy & Input\n\n• Diagnostics monitors real frame rates, ARSession state, plane count, and anchor telemetry without fabricated values.\n• Modular Hand-Tracking Pipeline (ISpatialHandTracker + One-Euro Pinch Hysteresis Filter) is integrated and ready for camera-frame providers, with reliable touchscreen fallback."
                }
            });

            _docs.Add(new DocEntry
            {
                Title = "AR Gestures & File Support Guide",
                IsPdf = false,
                PageCount = 2,
                TextPages = new[]
                {
                    "AR Gestures & File Support Guide\n\nPage 1 · Android PDF, Video & Photo Storage\n\n• Place .pdf, .md, or .txt documents inside Download, Documents, or App Storage to inspect them here.\n• Android 5+ devices render local .pdf pages natively via android.graphics.pdf.PdfRenderer.\n• Place .mp4/.webm videos in Movies/Download and .png/.jpg photos in Pictures/DCIM for the Media Player and Image Gallery.",
                    "Page 2 · Touchscreen & Modular Hand Input\n\n• 1-Finger Drag: Move windows across space (header or grab pill).\n• 2-Finger Pinch: Scale any window cleanly.\n• 2-Finger Twist / [R]: Rotate or straighten orientation.\n• [D-] / [D+] & Settings Slider: Adjust workspace distance smoothly.\n• Modular Hand Adapter: One-Euro scalar filter + palm-normalized pinch hysteresis yields gracefully to touch input."
                }
            });

            _docIndex = 0;
            _pageIndex = 0;
            DisplayCurrentPage();
        }

        private void TryScanFolder(string folder)
        {
            try
            {
                if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return;
                string[] files = Directory.GetFiles(folder);
                int count = 0;
                foreach (string f in files)
                {
                    if (count >= 10) break;
                    string ext = Path.GetExtension(f).ToLowerInvariant();
                    if (ext == ".pdf")
                    {
                        int pages = QueryAndroidPdfPageCount(f);
                        _docs.Add(new DocEntry
                        {
                            Title = Path.GetFileName(f),
                            FilePath = f,
                            IsPdf = true,
                            PageCount = Math.Max(1, pages)
                        });
                        count++;
                    }
                    else if (ext == ".txt" || ext == ".md")
                    {
                        string text = File.ReadAllText(f);
                        var pages = SplitIntoPages(text, 900);
                        _docs.Add(new DocEntry
                        {
                            Title = Path.GetFileName(f),
                            FilePath = f,
                            IsPdf = false,
                            TextPages = pages,
                            PageCount = pages.Length
                        });
                        count++;
                    }
                }
            }
            catch (Exception)
            {
                // Ignore restricted Android external folders cleanly
            }
        }

        public void StepDoc(int delta)
        {
            if (_docs.Count == 0) return;
            _docIndex = (_docIndex + delta + _docs.Count) % _docs.Count;
            _pageIndex = 0;
            DisplayCurrentPage();
        }

        public void StepPage(int delta)
        {
            if (_docs.Count == 0) return;
            var doc = _docs[_docIndex];
            _pageIndex = Mathf.Clamp(_pageIndex + delta, 0, Mathf.Max(0, doc.PageCount - 1));
            DisplayCurrentPage();
        }

        private void SetZoom(float z)
        {
            _zoom = Mathf.Clamp(z, 0.75f, 2.0f);
            if (_zoomLabel != null) _zoomLabel.text = $"{Mathf.RoundToInt(_zoom * 100)}%";
            if (_bodyText != null) _bodyText.fontSize = 16f * _zoom;
            if (_pdfRect != null) _pdfRect.localScale = new Vector3(_zoom, _zoom, 1f);
        }

        private void DisplayCurrentPage()
        {
            if (_docs.Count == 0) return;
            var doc = _docs[_docIndex];
            if (_docTitleText != null) _docTitleText.text = $"{_docIndex + 1}/{_docs.Count} · {doc.Title}";
            if (_pageBadgeText != null) _pageBadgeText.text = $"Page {_pageIndex + 1} / {doc.PageCount}";

            if (doc.IsPdf)
            {
                _bodyText.gameObject.SetActive(false);
                _pdfPageImage.gameObject.SetActive(true);
                if (!TryRenderAndroidPdfPage(doc.FilePath, _pageIndex))
                {
                    _pdfPageImage.gameObject.SetActive(false);
                    _bodyText.gameObject.SetActive(true);
                    _bodyText.text = $"PDF Document: {doc.Title}\n\nAndroid OS PdfRenderer renders pages directly on Android 5.0+ devices.";
                }
            }
            else
            {
                _pdfPageImage.gameObject.SetActive(false);
                _bodyText.gameObject.SetActive(true);
                _bodyText.text = (doc.TextPages != null && _pageIndex < doc.TextPages.Length) ? doc.TextPages[_pageIndex] : string.Empty;
            }
            SetZoom(_zoom);
        }

        private static string[] SplitIntoPages(string content, int charsPerPage)
        {
            if (string.IsNullOrEmpty(content)) return new[] { "(Empty document)" };
            var list = new List<string>();
            for (int i = 0; i < content.Length; i += charsPerPage)
            {
                list.Add(content.Substring(i, Mathf.Min(charsPerPage, content.Length - i)));
            }
            return list.ToArray();
        }

        private static int QueryAndroidPdfPageCount(string path)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using var file = new AndroidJavaObject("java.io.File", path);
                using var pfdClass = new AndroidJavaClass("android.os.ParcelFileDescriptor");
                int mode = pfdClass.GetStatic<int>("MODE_READ_ONLY");
                using var pfd = pfdClass.CallStatic<AndroidJavaObject>("open", file, mode);
                using var renderer = new AndroidJavaObject("android.graphics.pdf.PdfRenderer", pfd);
                int count = renderer.Call<int>("getPageCount");
                renderer.Call("close");
                pfd.Call("close");
                return count;
            }
            catch
            {
                return 1;
            }
#else
            _ = path;
            return 1;
#endif
        }

        private bool TryRenderAndroidPdfPage(string path, int pageIdx)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using var file = new AndroidJavaObject("java.io.File", path);
                using var pfdClass = new AndroidJavaClass("android.os.ParcelFileDescriptor");
                int mode = pfdClass.GetStatic<int>("MODE_READ_ONLY");
                using var pfd = pfdClass.CallStatic<AndroidJavaObject>("open", file, mode);
                using var renderer = new AndroidJavaObject("android.graphics.pdf.PdfRenderer", pfd);
                int count = renderer.Call<int>("getPageCount");
                int safeIdx = Mathf.Clamp(pageIdx, 0, Mathf.Max(0, count - 1));
                using var page = renderer.Call<AndroidJavaObject>("openPage", safeIdx);

                int w = Mathf.Clamp(page.Call<int>("getWidth") * 2, 400, 1280);
                int h = Mathf.Clamp(page.Call<int>("getHeight") * 2, 400, 1600);

                using var cfgClass = new AndroidJavaClass("android.graphics.Bitmap$Config");
                var argb8888 = cfgClass.GetStatic<AndroidJavaObject>("ARGB_8888");
                using var bmpClass = new AndroidJavaClass("android.graphics.Bitmap");
                using var bitmap = bmpClass.CallStatic<AndroidJavaObject>("createBitmap", w, h, argb8888);
                bitmap.Call("eraseColor", unchecked((int)0xFFFFFFFF));
                page.Call("render", bitmap, null, null, 1);

                using var stream = new AndroidJavaObject("java.io.ByteArrayOutputStream");
                using var fmtClass = new AndroidJavaClass("android.graphics.Bitmap$CompressFormat");
                var pngFmt = fmtClass.GetStatic<AndroidJavaObject>("PNG");
                bitmap.Call<bool>("compress", pngFmt, 95, stream);
                byte[] bytes = stream.Call<byte[]>("toByteArray");

                page.Call("close");
                renderer.Call("close");
                pfd.Call("close");

                if (_renderedPdfTex == null) _renderedPdfTex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                _renderedPdfTex.LoadImage(bytes);
                _pdfPageImage.texture = _renderedPdfTex;
                return true;
            }
            catch
            {
                return false;
            }
#else
            _ = path;
            _ = pageIdx;
            return false;
#endif
        }

        private void OnDestroy()
        {
            if (_renderedPdfTex != null) Destroy(_renderedPdfTex);
        }
    }
}
