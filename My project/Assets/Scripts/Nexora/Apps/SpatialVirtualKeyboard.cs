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
    /// Floating 3D QWERTY Spatial Virtual Keyboard engineered for hand-pinch and head-gaze typing in VR/AR.
    /// Supports Shift/Caps, Numbers & Symbols, Space, Backspace, Enter/Go, quick URL suffixes (.com / https://),
    /// and routing into Spatial Browser URL bar, active WebView pages, YouTube search, or Notes.
    /// </summary>
    public sealed class SpatialVirtualKeyboard : MonoBehaviour
    {
        public enum TargetReceiver
        {
            BrowserUrl,
            WebPageInput,
            YouTubeSearch,
            NotesBody,
            CustomField
        }

        private static readonly string[] LettersRow1 = { "q", "w", "e", "r", "t", "y", "u", "i", "o", "p" };
        private static readonly string[] LettersRow2 = { "a", "s", "d", "f", "g", "h", "j", "k", "l" };
        private static readonly string[] LettersRow3 = { "SHIFT", "z", "x", "c", "v", "b", "n", "m", "BACK" };
        private static readonly string[] LettersRow4 = { "123", "https://", "SPACE", ".com", "CLEAR", "ENTER" };

        private static readonly string[] SymbolsRow1 = { "1", "2", "3", "4", "5", "6", "7", "8", "9", "0" };
        private static readonly string[] SymbolsRow2 = { "@", "#", "/", ":", "-", "_", "?", "&", "=" };
        private static readonly string[] SymbolsRow3 = { "ABC", "+", "(", ")", "!", "*", "'", ".", "BACK" };
        private static readonly string[] SymbolsRow4 = { "ABC", "www.", "SPACE", ".org", "CLEAR", "ENTER" };

        private readonly List<(Button btn, TextMeshProUGUI label, string letterKey, string symbolKey)> _keyBindings =
            new List<(Button, TextMeshProUGUI, string, string)>();

        private TextMeshProUGUI _targetBadge;
        private TextMeshProUGUI _previewLabel;
        private TargetReceiver _targetMode = TargetReceiver.BrowserUrl;
        private TMP_InputField _boundField;
        private AndroidWebViewTextureBridge _boundWebBridge;
        private Action<string> _onSubmitCallback;
        private Func<(TargetReceiver mode, AndroidWebViewTextureBridge web, TMP_InputField field, Action<string> onSubmit)> _targetResolver;

        private bool _shift;
        private bool _symbols;
        private string _buffer = string.Empty;

        public bool IsShiftActive => _shift;
        public bool IsSymbolsMode => _symbols;
        public TargetReceiver ActiveTarget => _targetMode;
        public string PreviewBuffer => _buffer;

        public void BuildUI(
            RectTransform contentRoot,
            ProceduralGlassSprites sprites,
            NexoraAudioSynth audio,
            Func<(TargetReceiver mode, AndroidWebViewTextureBridge web, TMP_InputField field, Action<string> onSubmit)> targetResolver = null)
        {
            _targetResolver = targetResolver;

            // Top target selector & live text preview bar
            var headerRow = WindowChromeFactory.CreateUIObject("KbHeaderBar", contentRoot);
            var hRt = headerRow.GetComponent<RectTransform>();
            hRt.anchorMin = new Vector2(0f, 1f); hRt.anchorMax = new Vector2(1f, 1f); hRt.pivot = new Vector2(0.5f, 1f);
            hRt.offsetMin = new Vector2(8f, -44f); hRt.offsetMax = new Vector2(-8f, -6f);

            var targetBtn = WindowChromeFactory.CreateGlassButton(headerRow.transform, sprites, audio, "KbTargetBtn", "Target: Browser URL", new Color(0.16f, 0.36f, 0.58f, 0.94f), 13, CycleTargetMode);
            var tbRt = targetBtn.GetComponent<RectTransform>();
            tbRt.anchorMin = new Vector2(0f, 0f); tbRt.anchorMax = new Vector2(0f, 1f); tbRt.pivot = new Vector2(0f, 0.5f);
            tbRt.anchoredPosition = Vector2.zero; tbRt.sizeDelta = new Vector2(195f, 0f);
            _targetBadge = targetBtn.GetComponentInChildren<TextMeshProUGUI>();

            var prevBox = WindowChromeFactory.CreateUIObject("KbPreviewBox", headerRow.transform);
            WindowChromeFactory.StretchFull(prevBox, new Vector2(204f, 0f), Vector2.zero);
            var prevBg = prevBox.AddComponent<UnityEngine.UI.Image>();
            prevBg.sprite = sprites.GlassPanel; prevBg.type = UnityEngine.UI.Image.Type.Sliced;
            prevBg.color = new Color(0.04f, 0.07f, 0.13f, 0.92f);

            _previewLabel = WindowChromeFactory.CreateTMP("KbPreviewText", prevBox.transform, "Pinch keys in air to type...", 14, FontStyles.Normal, NexoraTheme.TextPrimary, TextAlignmentOptions.MidlineLeft);
            WindowChromeFactory.StretchFull(_previewLabel.gameObject, new Vector2(12f, 2f), new Vector2(-12f, -2f));
            _previewLabel.textWrappingMode = TextWrappingModes.NoWrap;
            _previewLabel.overflowMode = TextOverflowModes.Ellipsis;
            _previewLabel.raycastTarget = false;

            // 4 large key rows designed for stereo VR comfort & pinch accuracy
            var gridRoot = WindowChromeFactory.CreateUIObject("KeyRows", contentRoot);
            WindowChromeFactory.StretchFull(gridRoot, new Vector2(8f, 8f), new Vector2(-8f, -52f));
            var vlg = gridRoot.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 7f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = true;

            BuildRow(gridRoot.transform, sprites, audio, "Row1", LettersRow1, SymbolsRow1);
            BuildRow(gridRoot.transform, sprites, audio, "Row2", LettersRow2, SymbolsRow2);
            BuildRow(gridRoot.transform, sprites, audio, "Row3", LettersRow3, SymbolsRow3);
            BuildRow(gridRoot.transform, sprites, audio, "Row4", LettersRow4, SymbolsRow4);

            RefreshKeyLabels();
        }

        private void BuildRow(Transform parent, ProceduralGlassSprites sprites, NexoraAudioSynth audio, string name, string[] letters, string[] symbols)
        {
            var rowGo = WindowChromeFactory.CreateUIObject(name, parent);
            var hlg = rowGo.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 6f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;

            int count = Mathf.Max(letters.Length, symbols.Length);
            for (int i = 0; i < count; i++)
            {
                string lKey = i < letters.Length ? letters[i] : string.Empty;
                string sKey = i < symbols.Length ? symbols[i] : lKey;
                bool isSpecial = lKey.Length > 1 && lKey != ".com" && lKey != "https://";
                Color keyCol = lKey == "ENTER"
                    ? new Color(0.14f, 0.56f, 0.78f, 0.94f)
                    : (isSpecial ? new Color(0.14f, 0.21f, 0.36f, 0.92f) : NexoraTheme.ButtonNormal);

                int idx = _keyBindings.Count;
                var btn = WindowChromeFactory.CreateGlassButton(rowGo.transform, sprites, audio, $"Key_{lKey}", lKey, keyCol, 15, () => HandleKeyPressed(idx));
                var le = btn.gameObject.AddComponent<LayoutElement>();
                if (lKey == "SPACE") le.flexibleWidth = 2.6f;
                else if (lKey == "ENTER" || lKey == "SHIFT" || lKey == "BACK" || lKey == "https://") le.flexibleWidth = 1.45f;
                else le.flexibleWidth = 1.0f;

                var lbl = btn.GetComponentInChildren<TextMeshProUGUI>();
                _keyBindings.Add((btn, lbl, lKey, sKey));
            }
        }

        public void SetTarget(TargetReceiver mode, AndroidWebViewTextureBridge webBridge, TMP_InputField field, Action<string> onSubmit = null)
        {
            _targetMode = mode;
            _boundWebBridge = webBridge;
            _boundField = field;
            _onSubmitCallback = onSubmit;
            if (_boundField != null)
            {
                _buffer = _boundField.text ?? string.Empty;
            }
            else if (mode == TargetReceiver.WebPageInput)
            {
                _buffer = string.Empty;
            }
            UpdateHeaderVisuals();
        }

        public void CycleTargetMode()
        {
            _targetMode = (TargetReceiver)(((int)_targetMode + 1) % 4);
            if (_targetResolver != null)
            {
                var resolved = _targetResolver.Invoke();
                _targetMode = resolved.mode;
                _boundWebBridge = resolved.web;
                _boundField = resolved.field;
                _onSubmitCallback = resolved.onSubmit;
                if (_boundField != null) _buffer = _boundField.text ?? string.Empty;
            }
            UpdateHeaderVisuals();
        }

        private void HandleKeyPressed(int bindingIdx)
        {
            if (bindingIdx < 0 || bindingIdx >= _keyBindings.Count) return;
            var (_, _, lKey, sKey) = _keyBindings[bindingIdx];
            string token = _symbols ? sKey : lKey;
            TypeKey(token);
        }

        public void TypeKey(string token)
        {
            if (string.IsNullOrEmpty(token)) return;

            if (token == "SHIFT")
            {
                _shift = !_shift;
                RefreshKeyLabels();
                return;
            }
            if (token == "123")
            {
                _symbols = true;
                RefreshKeyLabels();
                return;
            }
            if (token == "ABC")
            {
                _symbols = false;
                RefreshKeyLabels();
                return;
            }

            if (token == "BACK")
            {
                if (_buffer.Length > 0) _buffer = _buffer.Substring(0, _buffer.Length - 1);
                if (_targetMode == TargetReceiver.WebPageInput)
                {
                    _boundWebBridge?.InjectAndroidKeyCode(67); // KEYCODE_DEL
                }
                else if (_boundField != null)
                {
                    _boundField.SetTextWithoutNotify(_buffer);
                    _boundField.onValueChanged?.Invoke(_buffer);
                }
                UpdateHeaderVisuals();
                return;
            }

            if (token == "CLEAR")
            {
                _buffer = string.Empty;
                if (_boundField != null)
                {
                    _boundField.SetTextWithoutNotify(string.Empty);
                    _boundField.onValueChanged?.Invoke(string.Empty);
                }
                UpdateHeaderVisuals();
                return;
            }

            if (token == "ENTER")
            {
                if (_targetMode == TargetReceiver.WebPageInput)
                {
                    _boundWebBridge?.InjectAndroidKeyCode(66); // KEYCODE_ENTER
                }
                else if (_targetMode == TargetReceiver.NotesBody)
                {
                    AppendString("\n");
                    return;
                }
                else
                {
                    _onSubmitCallback?.Invoke(_buffer);
                }
                UpdateHeaderVisuals();
                return;
            }

            string textToType = token == "SPACE"
                ? " "
                : (token.Length == 1 && !_symbols && _shift ? token.ToUpperInvariant() : token);

            AppendString(textToType);

            if (token.Length == 1 && _shift && !_symbols)
            {
                _shift = false;
                RefreshKeyLabels();
            }
        }

        private void AppendString(string addition)
        {
            _buffer += addition;
            if (_targetMode == TargetReceiver.WebPageInput)
            {
                _boundWebBridge?.InjectText(addition);
            }
            else if (_boundField != null)
            {
                _boundField.SetTextWithoutNotify(_buffer);
                _boundField.onValueChanged?.Invoke(_buffer);
            }
            UpdateHeaderVisuals();
        }

        private void RefreshKeyLabels()
        {
            foreach (var (_, lbl, lKey, sKey) in _keyBindings)
            {
                if (lbl == null) continue;
                string raw = _symbols ? sKey : lKey;
                lbl.text = raw switch
                {
                    "SHIFT" => _shift ? "SHIFT*" : "Shift",
                    "BACK" => "Back",
                    "SPACE" => "Space",
                    "ENTER" => "Go / Enter",
                    "CLEAR" => "Clear",
                    _ => (!_symbols && _shift && raw.Length == 1) ? raw.ToUpperInvariant() : raw
                };
            }
        }

        private void UpdateHeaderVisuals()
        {
            if (_targetBadge != null)
            {
                _targetBadge.text = _targetMode switch
                {
                    TargetReceiver.WebPageInput => "Target: Web Input",
                    TargetReceiver.YouTubeSearch => "Target: YouTube",
                    TargetReceiver.NotesBody => "Target: Notes",
                    TargetReceiver.CustomField => "Target: Field",
                    _ => "Target: Browser URL"
                };
            }
            if (_previewLabel != null)
            {
                _previewLabel.text = string.IsNullOrEmpty(_buffer)
                    ? "Pinch keys in air to type..."
                    : _buffer;
            }
        }
    }
}
