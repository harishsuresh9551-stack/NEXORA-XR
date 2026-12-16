using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using TMPro;
using Nexora.Core;
using Nexora.UI;

namespace Nexora.Apps
{
    public sealed class WhiteboardDrawingSurface : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        public Action<Vector2> StrokeBegan;
        public Action<Vector2> StrokeMoved;
        public Action StrokeEnded;

        private RectTransform _rect;

        private void Awake() => _rect = GetComponent<RectTransform>();

        public void OnPointerDown(PointerEventData eventData)
        {
            if (TryNormalizePoint(eventData, out Vector2 uv)) StrokeBegan?.Invoke(uv);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (TryNormalizePoint(eventData, out Vector2 uv)) StrokeMoved?.Invoke(uv);
        }

        public void OnPointerUp(PointerEventData eventData) => StrokeEnded?.Invoke();

        public bool TryScreenPointToUv(Vector2 screenPos, Camera uiCam, out Vector2 uv)
        {
            uv = Vector2.zero;
            if (_rect == null) return false;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_rect, screenPos, uiCam, out Vector2 local)) return false;
            Rect r = _rect.rect;
            uv.x = Mathf.Clamp01((local.x - r.xMin) / Mathf.Max(1f, r.width));
            uv.y = Mathf.Clamp01((local.y - r.yMin) / Mathf.Max(1f, r.height));
            return r.Contains(local);
        }

        private bool TryNormalizePoint(PointerEventData eventData, out Vector2 uv)
        {
            uv = Vector2.zero;
            if (_rect == null) return false;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_rect, eventData.position, eventData.pressEventCamera, out Vector2 local))
            {
                return false;
            }
            Rect r = _rect.rect;
            uv.x = Mathf.Clamp01((local.x - r.xMin) / Mathf.Max(1f, r.width));
            uv.y = Mathf.Clamp01((local.y - r.yMin) / Mathf.Max(1f, r.height));
            return true;
        }
    }

    /// <summary>
    /// Fast pixel-interpolated spatial whiteboard supporting smooth strokes, Pen/Highlighter/Eraser,
    /// brush sizes, palette swatches, Undo snapshots, Clear, and PNG export to local storage.
    /// </summary>
    public sealed class WhiteboardApp : MonoBehaviour
    {
        private const int CanvasWidth = 768;
        private const int CanvasHeight = 448;
        private const int MaxUndoSteps = 10;

        private readonly List<Color32[]> _undoStack = new List<Color32[]>(MaxUndoSteps);
        private readonly List<Color32[]> _redoStack = new List<Color32[]>(MaxUndoSteps);
        private readonly Color32 _boardBg = new Color32(10, 16, 32, 240);

        private Texture2D _boardTex;
        private Color32[] _pixels;
        private TextMeshProUGUI _statusText;
        private Color _brushColor = NexoraTheme.AccentCyan;
        private int _brushRadius = 4;
        private bool _isHighlighter;
        private bool _isEraser;
        private Vector2 _lastUv;
        private bool _isDrawing;
        private Action _onSnapshotSaved;

        public Texture2D BoardTexture => _boardTex;

        public void BuildUI(RectTransform contentRoot, ProceduralGlassSprites sprites, NexoraAudioSynth audio, Action onSnapshotSaved = null)
        {
            _onSnapshotSaved = onSnapshotSaved;

            // Top Toolbar Row
            var bar = WindowChromeFactory.CreateUIObject("BoardToolbar", contentRoot);
            var barRect = bar.GetComponent<RectTransform>();
            barRect.anchorMin = new Vector2(0f, 1f);
            barRect.anchorMax = new Vector2(1f, 1f);
            barRect.pivot = new Vector2(0.5f, 1f);
            barRect.offsetMin = new Vector2(6f, -48f);
            barRect.offsetMax = new Vector2(-6f, -4f);
            var h = bar.AddComponent<HorizontalLayoutGroup>();
            h.spacing = 6f;
            h.childControlWidth = true;
            h.childControlHeight = true;
            h.childForceExpandWidth = true;
            h.childForceExpandHeight = true;

            WindowChromeFactory.CreateGlassButton(bar.transform, sprites, audio, "ToolPen", "Pen", new Color(0.16f, 0.56f, 0.78f, 0.92f), 13, () => SetMode(false, false));
            WindowChromeFactory.CreateGlassButton(bar.transform, sprites, audio, "ToolGlow", "Glow", NexoraTheme.ButtonNormal, 13, () => SetMode(true, false));
            WindowChromeFactory.CreateGlassButton(bar.transform, sprites, audio, "ToolErase", "Eraser", NexoraTheme.ButtonNormal, 13, () => SetMode(false, true));
            WindowChromeFactory.CreateGlassButton(bar.transform, sprites, audio, "SizeS", "S", NexoraTheme.ButtonNormal, 13, () => _brushRadius = 3);
            WindowChromeFactory.CreateGlassButton(bar.transform, sprites, audio, "SizeM", "M", NexoraTheme.ButtonNormal, 13, () => _brushRadius = 6);
            WindowChromeFactory.CreateGlassButton(bar.transform, sprites, audio, "SizeL", "L", NexoraTheme.ButtonNormal, 13, () => _brushRadius = 11);
            WindowChromeFactory.CreateGlassButton(bar.transform, sprites, audio, "BoardUndo", "Undo", NexoraTheme.ButtonNormal, 13, Undo);
            WindowChromeFactory.CreateGlassButton(bar.transform, sprites, audio, "BoardRedo", "Redo", NexoraTheme.ButtonNormal, 13, Redo);
            WindowChromeFactory.CreateGlassButton(bar.transform, sprites, audio, "BoardClear", "Clear", new Color(0.52f, 0.18f, 0.24f, 0.85f), 13, ClearWithUndo);
            WindowChromeFactory.CreateGlassButton(bar.transform, sprites, audio, "BoardSave", "Save PNG", new Color(0.18f, 0.58f, 0.42f, 0.90f), 13, () => SaveSnapshotPng());

            // Color Palette Row
            var pal = WindowChromeFactory.CreateUIObject("BoardPalette", contentRoot);
            var palRect = pal.GetComponent<RectTransform>();
            palRect.anchorMin = new Vector2(0f, 1f);
            palRect.anchorMax = new Vector2(1f, 1f);
            palRect.pivot = new Vector2(0.5f, 1f);
            palRect.offsetMin = new Vector2(6f, -86f);
            palRect.offsetMax = new Vector2(-6f, -52f);
            var ph = pal.AddComponent<HorizontalLayoutGroup>();
            ph.spacing = 8f;
            ph.childControlWidth = true;
            ph.childControlHeight = true;
            ph.childForceExpandWidth = true;
            ph.childForceExpandHeight = true;

            Color[] palette =
            {
                NexoraTheme.AccentCyan, NexoraTheme.AccentPurple, NexoraTheme.AccentEmerald,
                NexoraTheme.AccentAmber, NexoraTheme.AccentCoral, Color.white
            };
            string[] names = { "Cyan", "Violet", "Mint", "Gold", "Coral", "White" };
            for (int i = 0; i < palette.Length; i++)
            {
                Color c = palette[i];
                WindowChromeFactory.CreateGlassButton(pal.transform, sprites, audio, $"Color_{names[i]}", names[i], new Color(c.r * 0.72f, c.g * 0.72f, c.b * 0.72f, 0.92f), 13, () =>
                {
                    _brushColor = c;
                    _isEraser = false;
                });
            }

            // Drawing Surface
            var canvasGo = WindowChromeFactory.CreateUIObject("DrawSurface", contentRoot);
            WindowChromeFactory.StretchFull(canvasGo, new Vector2(6f, 28f), new Vector2(-6f, -92f));

            _boardTex = new Texture2D(CanvasWidth, CanvasHeight, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            _pixels = new Color32[CanvasWidth * CanvasHeight];
            FillBackground();

            var raw = canvasGo.AddComponent<RawImage>();
            raw.texture = _boardTex;
            raw.raycastTarget = true;

            var surface = canvasGo.AddComponent<WhiteboardDrawingSurface>();
            surface.StrokeBegan = OnStrokeBegan;
            surface.StrokeMoved = OnStrokeMoved;
            surface.StrokeEnded = () => _isDrawing = false;

            _statusText = WindowChromeFactory.CreateTMP("BoardStatus", contentRoot, "Touch & drag inside board to sketch", 12, FontStyles.Normal, NexoraTheme.TextSecondary, TextAlignmentOptions.MidlineLeft);
            var stRect = _statusText.rectTransform;
            stRect.anchorMin = new Vector2(0f, 0f);
            stRect.anchorMax = new Vector2(1f, 0f);
            stRect.pivot = new Vector2(0.5f, 0f);
            stRect.offsetMin = new Vector2(10f, 4f);
            stRect.offsetMax = new Vector2(-10f, 24f);
            _statusText.raycastTarget = false;
        }

        private void SetMode(bool highlighter, bool eraser)
        {
            _isHighlighter = highlighter;
            _isEraser = eraser;
        }

        public void BeginStrokeUv(Vector2 uv) => OnStrokeBegan(uv);
        public void MoveStrokeUv(Vector2 uv) => OnStrokeMoved(uv);
        public void EndStrokeUv() => _isDrawing = false;

        private void OnStrokeBegan(Vector2 uv)
        {
            _redoStack.Clear();
            PushUndoSnapshot();
            _lastUv = uv;
            _isDrawing = true;
            PaintSegment(uv, uv);
        }

        private void OnStrokeMoved(Vector2 uv)
        {
            if (!_isDrawing) return;
            PaintSegment(_lastUv, uv);
            _lastUv = uv;
        }

        public void PaintSegment(Vector2 uv0, Vector2 uv1)
        {
            if (_boardTex == null) return;
            Vector2 p0 = new Vector2(uv0.x * (CanvasWidth - 1), uv0.y * (CanvasHeight - 1));
            Vector2 p1 = new Vector2(uv1.x * (CanvasWidth - 1), uv1.y * (CanvasHeight - 1));

            int rad = _isHighlighter ? _brushRadius * 2 : _brushRadius;
            float dist = Vector2.Distance(p0, p1);
            int steps = Mathf.Max(1, Mathf.CeilToInt(dist / Mathf.Max(1f, rad * 0.35f)));

            Color paintCol = _isEraser ? (Color)_boardBg : _brushColor;
            float alpha = _isEraser ? 1.0f : (_isHighlighter ? 0.32f : 0.96f);

            for (int s = 0; s <= steps; s++)
            {
                Vector2 pt = Vector2.Lerp(p0, p1, s / (float)steps);
                StampDisc(Mathf.RoundToInt(pt.x), Mathf.RoundToInt(pt.y), rad, paintCol, alpha);
            }

            _boardTex.SetPixels32(_pixels);
            _boardTex.Apply(false, false);
        }

        private void StampDisc(int cx, int cy, int r, Color col, float alpha)
        {
            int r2 = r * r;
            int minX = Mathf.Max(0, cx - r);
            int maxX = Mathf.Min(CanvasWidth - 1, cx + r);
            int minY = Mathf.Max(0, cy - r);
            int maxY = Mathf.Min(CanvasHeight - 1, cy + r);

            Color32 src = col;
            for (int y = minY; y <= maxY; y++)
            {
                int dy = y - cy;
                int row = y * CanvasWidth;
                for (int x = minX; x <= maxX; x++)
                {
                    int dx = x - cx;
                    if (dx * dx + dy * dy <= r2)
                    {
                        if (alpha >= 0.95f)
                        {
                            _pixels[row + x] = src;
                        }
                        else
                        {
                            Color32 dst = _pixels[row + x];
                            _pixels[row + x] = new Color32(
                                (byte)Mathf.Lerp(dst.r, src.r, alpha),
                                (byte)Mathf.Lerp(dst.g, src.g, alpha),
                                (byte)Mathf.Lerp(dst.b, src.b, alpha),
                                255);
                        }
                    }
                }
            }
        }

        public void PushUndoSnapshot()
        {
            if (_pixels == null) return;
            var snap = new Color32[_pixels.Length];
            Array.Copy(_pixels, snap, _pixels.Length);
            _undoStack.Add(snap);
            if (_undoStack.Count > MaxUndoSteps) _undoStack.RemoveAt(0);
        }

        public void Undo()
        {
            if (_undoStack.Count == 0 || _boardTex == null) return;
            var cur = new Color32[_pixels.Length];
            Array.Copy(_pixels, cur, _pixels.Length);
            _redoStack.Add(cur);
            if (_redoStack.Count > MaxUndoSteps) _redoStack.RemoveAt(0);

            var snap = _undoStack[_undoStack.Count - 1];
            _undoStack.RemoveAt(_undoStack.Count - 1);
            Array.Copy(snap, _pixels, _pixels.Length);
            _boardTex.SetPixels32(_pixels);
            _boardTex.Apply(false, false);
            if (_statusText != null) _statusText.text = "Undo applied";
        }

        public void Redo()
        {
            if (_redoStack.Count == 0 || _boardTex == null) return;
            PushUndoSnapshot();
            var snap = _redoStack[_redoStack.Count - 1];
            _redoStack.RemoveAt(_redoStack.Count - 1);
            Array.Copy(snap, _pixels, _pixels.Length);
            _boardTex.SetPixels32(_pixels);
            _boardTex.Apply(false, false);
            if (_statusText != null) _statusText.text = "Redo applied";
        }

        public void ClearWithUndo()
        {
            PushUndoSnapshot();
            FillBackground();
            if (_statusText != null) _statusText.text = "Board cleared";
        }

        public string SaveSnapshotPng()
        {
            if (_boardTex == null) return string.Empty;
            string name = $"Nexora_Board_{DateTime.Now:yyyyMMdd_HHmmss}.png";
            string fullPath = Path.Combine(Application.persistentDataPath, name);
            try
            {
                byte[] bytes = ImageConversion.EncodeToPNG(_boardTex);
                File.WriteAllBytes(fullPath, bytes);
                if (_statusText != null) _statusText.text = $"Saved {name}";
                _onSnapshotSaved?.Invoke();
                return fullPath;
            }
            catch (Exception)
            {
                if (_statusText != null) _statusText.text = "Could not save PNG";
                return string.Empty;
            }
        }

        private void FillBackground()
        {
            for (int i = 0; i < _pixels.Length; i++) _pixels[i] = _boardBg;
            _boardTex.SetPixels32(_pixels);
            _boardTex.Apply(false, false);
        }

        private void OnDestroy()
        {
            if (_boardTex != null) Destroy(_boardTex);
        }
    }
}
