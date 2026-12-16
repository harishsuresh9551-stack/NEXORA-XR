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
    /// Fast pixel-interpolated spatial whiteboard supporting smooth strokes, Pen/Highlighter/Rainbow/Eraser,
    /// Shape tools (Free/Line/Circle/Rect), brush sizes, palette swatches, Undo/Redo, and transparent PNG export.
    /// </summary>
    public sealed class WhiteboardApp : MonoBehaviour
    {
        public enum BrushMode
        {
            Pen,
            Highlighter,
            Rainbow,
            Eraser
        }

        public enum ShapeTool
        {
            Free,
            Line,
            Circle,
            Rect
        }

        private const int CanvasWidth = 768;
        private const int CanvasHeight = 448;
        private const int MaxUndoSteps = 10;

        private readonly List<Color32[]> _undoStack = new List<Color32[]>(MaxUndoSteps);
        private readonly List<Color32[]> _redoStack = new List<Color32[]>(MaxUndoSteps);
        private readonly Color32 _opaqueSlateBg = new Color32(10, 16, 32, 240);
        private readonly Color32 _clearBg = new Color32(0, 0, 0, 0);

        private Texture2D _boardTex;
        private Color32[] _pixels;
        private Color32[] _shapePreviewSnapshot;
        private UnityEngine.UI.Image _canvasBackdropImg;
        private TextMeshProUGUI _statusText;
        private TextMeshProUGUI _shapeBtnLabel;
        private TextMeshProUGUI _bgBtnLabel;
        private Color _brushColor = NexoraTheme.AccentCyan;
        private int _brushRadius = 4;
        private BrushMode _brushMode = BrushMode.Pen;
        private ShapeTool _shapeTool = ShapeTool.Free;
        private bool _transparentCanvas = true;
        private float _rainbowHue;
        private Vector2 _shapeStartUv;
        private Vector2 _lastUv;
        private bool _isDrawing;
        private Action _onSnapshotSaved;

        public Texture2D BoardTexture => _boardTex;
        public BrushMode ActiveBrushMode => _brushMode;
        public ShapeTool ActiveShapeTool => _shapeTool;
        public bool IsTransparentCanvas => _transparentCanvas;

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

            WindowChromeFactory.CreateGlassButton(bar.transform, sprites, audio, "ToolPen", "Pen", new Color(0.16f, 0.56f, 0.78f, 0.92f), 12, () => SetBrushMode(BrushMode.Pen), singleLineAutoSize: true);
            WindowChromeFactory.CreateGlassButton(bar.transform, sprites, audio, "ToolGlow", "Glow", NexoraTheme.ButtonNormal, 12, () => SetBrushMode(BrushMode.Highlighter), singleLineAutoSize: true);
            WindowChromeFactory.CreateGlassButton(bar.transform, sprites, audio, "ToolRainbow", "Rain", new Color(0.42f, 0.30f, 0.68f, 0.90f), 12, () => SetBrushMode(BrushMode.Rainbow), singleLineAutoSize: true);
            WindowChromeFactory.CreateGlassButton(bar.transform, sprites, audio, "ToolErase", "Eraser", NexoraTheme.ButtonNormal, 12, () => SetBrushMode(BrushMode.Eraser), singleLineAutoSize: true);
            var shapeBtn = WindowChromeFactory.CreateGlassButton(bar.transform, sprites, audio, "ToolShape", "Free", NexoraTheme.ButtonNormal, 12, () => CycleShapeTool(), singleLineAutoSize: true);
            _shapeBtnLabel = shapeBtn.GetComponentInChildren<TextMeshProUGUI>();
            WindowChromeFactory.CreateGlassButton(bar.transform, sprites, audio, "SizeS", "S", NexoraTheme.ButtonNormal, 12, () => _brushRadius = 3, singleLineAutoSize: true);
            WindowChromeFactory.CreateGlassButton(bar.transform, sprites, audio, "SizeM", "M", NexoraTheme.ButtonNormal, 12, () => _brushRadius = 6, singleLineAutoSize: true);
            WindowChromeFactory.CreateGlassButton(bar.transform, sprites, audio, "SizeL", "L", NexoraTheme.ButtonNormal, 12, () => _brushRadius = 11, singleLineAutoSize: true);
            WindowChromeFactory.CreateGlassButton(bar.transform, sprites, audio, "BoardUndo", "Undo", NexoraTheme.ButtonNormal, 12, Undo, singleLineAutoSize: true);
            WindowChromeFactory.CreateGlassButton(bar.transform, sprites, audio, "BoardRedo", "Redo", NexoraTheme.ButtonNormal, 12, Redo, singleLineAutoSize: true);
            var bgBtn = WindowChromeFactory.CreateGlassButton(bar.transform, sprites, audio, "BoardBg", "ClearBG", NexoraTheme.ButtonNormal, 12, ToggleTransparentCanvas, singleLineAutoSize: true);
            _bgBtnLabel = bgBtn.GetComponentInChildren<TextMeshProUGUI>();
            WindowChromeFactory.CreateGlassButton(bar.transform, sprites, audio, "BoardClear", "Clear", new Color(0.52f, 0.18f, 0.24f, 0.85f), 12, ClearWithUndo, singleLineAutoSize: true);
            WindowChromeFactory.CreateGlassButton(bar.transform, sprites, audio, "BoardSave", "Save PNG", new Color(0.18f, 0.58f, 0.42f, 0.90f), 12, () => SaveSnapshotPng(), singleLineAutoSize: true);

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
                    if (_brushMode == BrushMode.Eraser || _brushMode == BrushMode.Rainbow)
                    {
                        _brushMode = BrushMode.Pen;
                    }
                });
            }

            // Drawing Surface (soft frosted backdrop behind alpha=0 transparent RGBA texture)
            var backdropGo = WindowChromeFactory.CreateUIObject("DrawBackdrop", contentRoot);
            WindowChromeFactory.StretchFull(backdropGo, new Vector2(6f, 28f), new Vector2(-6f, -92f));
            _canvasBackdropImg = backdropGo.AddComponent<UnityEngine.UI.Image>();
            _canvasBackdropImg.sprite = sprites.GlassPanel;
            _canvasBackdropImg.type = UnityEngine.UI.Image.Type.Sliced;
            _canvasBackdropImg.color = new Color(0.04f, 0.06f, 0.13f, 0.52f);
            _canvasBackdropImg.raycastTarget = false;

            var canvasGo = WindowChromeFactory.CreateUIObject("DrawSurface", contentRoot);
            WindowChromeFactory.StretchFull(canvasGo, new Vector2(6f, 28f), new Vector2(-6f, -92f));

            _boardTex = new Texture2D(CanvasWidth, CanvasHeight, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            _pixels = new Color32[CanvasWidth * CanvasHeight];
            _shapePreviewSnapshot = new Color32[CanvasWidth * CanvasHeight];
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

        public void SetBrushMode(BrushMode mode)
        {
            _brushMode = mode;
            if (_statusText != null) _statusText.text = $"Tool: {mode} · {_shapeTool}";
        }

        public ShapeTool CycleShapeTool()
        {
            _shapeTool = (ShapeTool)(((int)_shapeTool + 1) % 4);
            if (_shapeBtnLabel != null) _shapeBtnLabel.text = _shapeTool.ToString();
            if (_statusText != null) _statusText.text = $"Tool: {_brushMode} · {_shapeTool}";
            return _shapeTool;
        }

        public void ToggleTransparentCanvas()
        {
            SetTransparentCanvas(!_transparentCanvas);
        }

        public void SetTransparentCanvas(bool transparent)
        {
            _transparentCanvas = transparent;
            if (_bgBtnLabel != null) _bgBtnLabel.text = transparent ? "ClearBG" : "SlateBG";
            if (_canvasBackdropImg != null)
            {
                _canvasBackdropImg.color = transparent
                    ? new Color(0.04f, 0.06f, 0.13f, 0.52f)
                    : new Color(0.04f, 0.06f, 0.13f, 0.94f);
            }
            if (_statusText != null)
            {
                _statusText.text = transparent ? "Transparent PNG canvas active" : "Dark slate canvas active";
            }
        }

        public void BeginStrokeUv(Vector2 uv) => OnStrokeBegan(uv);
        public void MoveStrokeUv(Vector2 uv) => OnStrokeMoved(uv);
        public void EndStrokeUv() => _isDrawing = false;

        private void OnStrokeBegan(Vector2 uv)
        {
            _redoStack.Clear();
            PushUndoSnapshot();
            _lastUv = uv;
            _shapeStartUv = uv;
            _isDrawing = true;
            if (_shapeTool == ShapeTool.Free)
            {
                PaintSegment(uv, uv);
            }
            else if (_pixels != null && _shapePreviewSnapshot != null)
            {
                Array.Copy(_pixels, _shapePreviewSnapshot, _pixels.Length);
                PaintShape(_shapeStartUv, uv);
            }
        }

        private void OnStrokeMoved(Vector2 uv)
        {
            if (!_isDrawing) return;
            if (_shapeTool == ShapeTool.Free)
            {
                PaintSegment(_lastUv, uv);
                _lastUv = uv;
            }
            else if (_pixels != null && _shapePreviewSnapshot != null)
            {
                Array.Copy(_shapePreviewSnapshot, _pixels, _pixels.Length);
                PaintShape(_shapeStartUv, uv);
            }
        }

        public void PaintShape(Vector2 startUv, Vector2 endUv)
        {
            if (_boardTex == null) return;
            switch (_shapeTool)
            {
                case ShapeTool.Line:
                    PaintSegment(startUv, endUv);
                    break;
                case ShapeTool.Rect:
                    Vector2 c1 = new Vector2(endUv.x, startUv.y);
                    Vector2 c2 = new Vector2(startUv.x, endUv.y);
                    PaintSegment(startUv, c1, applyTexture: false);
                    PaintSegment(c1, endUv, applyTexture: false);
                    PaintSegment(endUv, c2, applyTexture: false);
                    PaintSegment(c2, startUv, applyTexture: true);
                    break;
                case ShapeTool.Circle:
                    float rx = Mathf.Abs(endUv.x - startUv.x) * 0.5f;
                    float ry = Mathf.Abs(endUv.y - startUv.y) * 0.5f;
                    Vector2 center = (startUv + endUv) * 0.5f;
                    const int segs = 36;
                    Vector2 prev = center + new Vector2(rx, 0f);
                    for (int i = 1; i <= segs; i++)
                    {
                        float a = (i / (float)segs) * Mathf.PI * 2f;
                        Vector2 next = center + new Vector2(Mathf.Cos(a) * rx, Mathf.Sin(a) * ry);
                        PaintSegment(prev, next, applyTexture: i == segs);
                        prev = next;
                    }
                    break;
                default:
                    PaintSegment(startUv, endUv);
                    break;
            }
        }

        public void PaintSegment(Vector2 uv0, Vector2 uv1, bool applyTexture = true)
        {
            if (_boardTex == null) return;
            Vector2 p0 = new Vector2(uv0.x * (CanvasWidth - 1), uv0.y * (CanvasHeight - 1));
            Vector2 p1 = new Vector2(uv1.x * (CanvasWidth - 1), uv1.y * (CanvasHeight - 1));

            bool isHighlighter = _brushMode == BrushMode.Highlighter;
            bool isEraser = _brushMode == BrushMode.Eraser;
            int rad = isHighlighter ? _brushRadius * 2 : _brushRadius;
            float dist = Vector2.Distance(p0, p1);
            int steps = Mathf.Max(1, Mathf.CeilToInt(dist / Mathf.Max(1f, rad * 0.35f)));
            Color32 activeBg = _transparentCanvas ? _clearBg : _opaqueSlateBg;
            float alpha = isEraser ? 1.0f : (isHighlighter ? 0.36f : 1.0f);

            for (int s = 0; s <= steps; s++)
            {
                Vector2 pt = Vector2.Lerp(p0, p1, s / (float)steps);
                Color paintCol;
                if (isEraser)
                {
                    paintCol = activeBg;
                }
                else if (_brushMode == BrushMode.Rainbow)
                {
                    _rainbowHue = (_rainbowHue + 0.014f) % 1.0f;
                    paintCol = Color.HSVToRGB(_rainbowHue, 0.88f, 1.0f);
                }
                else
                {
                    paintCol = _brushColor;
                }
                StampDisc(Mathf.RoundToInt(pt.x), Mathf.RoundToInt(pt.y), rad, paintCol, alpha, isEraser);
            }

            if (applyTexture)
            {
                _boardTex.SetPixels32(_pixels);
                _boardTex.Apply(false, false);
            }
        }

        private void StampDisc(int cx, int cy, int r, Color col, float alpha, bool eraseToBg)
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
                        if (eraseToBg || alpha >= 0.99f)
                        {
                            _pixels[row + x] = src;
                        }
                        else
                        {
                            Color32 dst = _pixels[row + x];
                            byte outA = (byte)Mathf.Clamp(Mathf.Max(dst.a, Mathf.RoundToInt(alpha * 255f)), 0, 255);
                            _pixels[row + x] = new Color32(
                                (byte)Mathf.Lerp(dst.r, src.r, alpha),
                                (byte)Mathf.Lerp(dst.g, src.g, alpha),
                                (byte)Mathf.Lerp(dst.b, src.b, alpha),
                                outA);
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
            Color32 bg = _transparentCanvas ? _clearBg : _opaqueSlateBg;
            for (int i = 0; i < _pixels.Length; i++) _pixels[i] = bg;
            _boardTex.SetPixels32(_pixels);
            _boardTex.Apply(false, false);
        }

        private void OnDestroy()
        {
            if (_boardTex != null) Destroy(_boardTex);
        }
    }
}
