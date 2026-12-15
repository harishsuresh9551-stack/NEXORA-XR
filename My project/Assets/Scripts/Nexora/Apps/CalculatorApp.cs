using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Nexora.Core;
using Nexora.UI;

namespace Nexora.Apps
{
    public static class CalculatorEvaluator
    {
        public static bool TryEvaluate(string expr, out double result)
        {
            result = 0.0;
            if (string.IsNullOrWhiteSpace(expr)) return false;

            try
            {
                string clean = expr.Replace("×", "*").Replace("÷", "/").Replace("−", "-").Replace(" ", "");
                int idx = 0;
                result = ParseExpression(clean, ref idx);
                return idx == clean.Length && !double.IsNaN(result) && !double.IsInfinity(result);
            }
            catch
            {
                return false;
            }
        }

        private static double ParseExpression(string s, ref int i)
        {
            double left = ParseTerm(s, ref i);
            while (i < s.Length)
            {
                char op = s[i];
                if (op != '+' && op != '-') break;
                i++;
                double right = ParseTerm(s, ref i);
                left = op == '+' ? left + right : left - right;
            }
            return left;
        }

        private static double ParseTerm(string s, ref int i)
        {
            double left = ParseFactor(s, ref i);
            while (i < s.Length)
            {
                char op = s[i];
                if (op != '*' && op != '/' && op != '%') break;
                i++;
                double right = ParseFactor(s, ref i);
                if (op == '*') left *= right;
                else if (op == '/')
                {
                    if (Math.Abs(right) < 1e-12) throw new DivideByZeroException();
                    left /= right;
                }
                else
                {
                    left %= right;
                }
            }
            return left;
        }

        private static double ParseFactor(string s, ref int i)
        {
            if (i < s.Length && s[i] == '-')
            {
                i++;
                return -ParseFactor(s, ref i);
            }
            if (i < s.Length && s[i] == '+')
            {
                i++;
                return ParseFactor(s, ref i);
            }
            if (i < s.Length && s[i] == '(')
            {
                i++;
                double inner = ParseExpression(s, ref i);
                if (i >= s.Length || s[i] != ')') throw new FormatException("Unclosed parenthesis");
                i++;
                return inner;
            }
            if (s.Length - i >= 5 && string.Compare(s, i, "sqrt(", 0, 5, StringComparison.OrdinalIgnoreCase) == 0)
            {
                i += 5;
                double val = ParseExpression(s, ref i);
                if (i >= s.Length || s[i] != ')') throw new FormatException("Unclosed sqrt");
                i++;
                if (val < 0.0) throw new ArgumentOutOfRangeException(nameof(val));
                return Math.Sqrt(val);
            }

            int start = i;
            bool sawDot = false;
            while (i < s.Length && (char.IsDigit(s[i]) || (!sawDot && s[i] == '.')))
            {
                if (s[i] == '.') sawDot = true;
                i++;
            }

            if (i == start) throw new FormatException("Missing number");
            return double.Parse(s.Substring(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture);
        }

        public static string FormatResult(double value)
        {
            if (Math.Abs(value - Math.Round(value)) < 1e-10 && Math.Abs(value) < 1e14)
            {
                return ((long)Math.Round(value)).ToString(CultureInfo.InvariantCulture);
            }
            return value.ToString("G10", CultureInfo.InvariantCulture);
        }
    }

    /// <summary>
    /// Functional spatial Calculator with live expression parsing, sign toggle, percentage, backspace, and equation history.
    /// </summary>
    public sealed class CalculatorApp : MonoBehaviour
    {
        private readonly List<string> _history = new List<string>(4);
        private TextMeshProUGUI _exprText;
        private TextMeshProUGUI _displayText;
        private TextMeshProUGUI _historyText;

        private string _expression = "";
        private string _displayValue = "0";
        private bool _justEvaluated;

        public void BuildUI(RectTransform contentRoot, ProceduralGlassSprites sprites, NexoraAudioSynth audio)
        {
            // Display Card
            var dispCard = WindowChromeFactory.CreateUIObject("DisplayCard", contentRoot);
            var dRect = dispCard.GetComponent<RectTransform>();
            dRect.anchorMin = new Vector2(0f, 1f);
            dRect.anchorMax = new Vector2(1f, 1f);
            dRect.pivot = new Vector2(0.5f, 1f);
            dRect.offsetMin = new Vector2(6f, -110f);
            dRect.offsetMax = new Vector2(-6f, -6f);
            var dBg = dispCard.AddComponent<UnityEngine.UI.Image>();
            dBg.sprite = sprites.GlassPanel;
            dBg.type = UnityEngine.UI.Image.Type.Sliced;
            dBg.color = new Color(0.03f, 0.05f, 0.10f, 0.90f);
            dBg.raycastTarget = false;

            _historyText = WindowChromeFactory.CreateTMP("History", dispCard.transform, "", 12, FontStyles.Normal, NexoraTheme.TextMuted, TextAlignmentOptions.TopRight);
            WindowChromeFactory.StretchFull(_historyText.gameObject, new Vector2(14f, 68f), new Vector2(-14f, -6f));
            _historyText.raycastTarget = false;

            _exprText = WindowChromeFactory.CreateTMP("Expression", dispCard.transform, "", 15, FontStyles.Normal, NexoraTheme.AccentCyan, TextAlignmentOptions.MidlineRight);
            WindowChromeFactory.StretchFull(_exprText.gameObject, new Vector2(14f, 40f), new Vector2(-14f, -34f));
            _exprText.raycastTarget = false;

            _displayText = WindowChromeFactory.CreateTMP("Display", dispCard.transform, "0", 34, FontStyles.Bold, NexoraTheme.TextPrimary, TextAlignmentOptions.BottomRight);
            WindowChromeFactory.StretchFull(_displayText.gameObject, new Vector2(14f, 4f), new Vector2(-14f, -58f));
            _displayText.raycastTarget = false;

            // Scientific Expression Strip
            var sciStrip = WindowChromeFactory.CreateUIObject("SciStrip", contentRoot);
            var sciRect = sciStrip.GetComponent<RectTransform>();
            sciRect.anchorMin = new Vector2(0f, 1f);
            sciRect.anchorMax = new Vector2(1f, 1f);
            sciRect.pivot = new Vector2(0.5f, 1f);
            sciRect.offsetMin = new Vector2(6f, -156f);
            sciRect.offsetMax = new Vector2(-6f, -116f);
            var sciHlg = sciStrip.AddComponent<HorizontalLayoutGroup>();
            sciHlg.spacing = 8f;
            sciHlg.childControlWidth = true;
            sciHlg.childControlHeight = true;
            sciHlg.childForceExpandWidth = true;
            sciHlg.childForceExpandHeight = true;

            foreach (var sciKey in new[] { "(", ")", "sqrt(", "x^2" })
            {
                string cap = sciKey;
                string label = cap == "sqrt(" ? "sqrt" : cap;
                WindowChromeFactory.CreateGlassButton(sciStrip.transform, sprites, audio, $"Sci_{label}", label, new Color(0.14f, 0.22f, 0.38f, 0.88f), 15, () => PressScientific(cap));
            }

            // Keypad Grid (4x5) sized cleanly inside 420x560 window
            var gridGo = WindowChromeFactory.CreateUIObject("KeypadGrid", contentRoot);
            WindowChromeFactory.StretchFull(gridGo, new Vector2(6f, 6f), new Vector2(-6f, -162f));
            var grid = gridGo.AddComponent<GridLayoutGroup>();
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 4;
            grid.spacing = new Vector2(8f, 7f);
            grid.cellSize = new Vector2(86f, 50f);

            string[] keys =
            {
                "C", "DEL", "%", "÷",
                "7", "8", "9", "×",
                "4", "5", "6", "-",
                "1", "2", "3", "+",
                "±", "0", ".", "="
            };

            foreach (string key in keys)
            {
                Color btnColor = key == "="
                    ? new Color(0.18f, 0.62f, 0.85f, 0.95f)
                    : (key == "C" ? new Color(0.55f, 0.20f, 0.28f, 0.85f)
                    : (IsOperator(key) || key == "%" || key == "DEL" || key == "±"
                        ? new Color(0.18f, 0.25f, 0.44f, 0.90f)
                        : NexoraTheme.ButtonNormal));

                string captured = key;
                float fontSz = captured == "DEL" ? 16f : 21f;
                WindowChromeFactory.CreateGlassButton(gridGo.transform, sprites, audio, $"Key_{captured}", captured, btnColor, fontSz, () => PressKey(captured));
            }
        }

        public void PressScientific(string token)
        {
            if (token == "x^2")
            {
                if (CalculatorEvaluator.TryEvaluate(_expression.Length > 0 ? _expression : _displayValue, out double val))
                {
                    string sq = CalculatorEvaluator.FormatResult(val * val);
                    _history.Insert(0, $"({val})^2 = {sq}");
                    if (_history.Count > 3) _history.RemoveAt(_history.Count - 1);
                    _expression = sq;
                    _displayValue = sq;
                    _justEvaluated = true;
                    RefreshDisplay();
                }
                return;
            }

            if (_justEvaluated)
            {
                _expression = "";
                _justEvaluated = false;
            }
            _expression += token;
            _displayValue = _expression;
            RefreshDisplay();
        }

        public void PressKey(string key)
        {
            if (key == "C")
            {
                _expression = "";
                _displayValue = "0";
                _justEvaluated = false;
                RefreshDisplay();
                return;
            }

            if (key == "DEL" || key == "⌫")
            {
                if (_expression.Length > 0)
                {
                    _expression = _expression.Substring(0, _expression.Length - 1);
                }
                _displayValue = string.IsNullOrEmpty(_expression) ? "0" : _expression;
                _justEvaluated = false;
                RefreshDisplay();
                return;
            }

            if (key == "±")
            {
                if (CalculatorEvaluator.TryEvaluate(_expression.Length > 0 ? _expression : _displayValue, out double val))
                {
                    string negated = CalculatorEvaluator.FormatResult(-val);
                    _expression = negated;
                    _displayValue = negated;
                    RefreshDisplay();
                }
                return;
            }

            if (key == "=")
            {
                if (string.IsNullOrWhiteSpace(_expression)) return;
                if (CalculatorEvaluator.TryEvaluate(_expression, out double result))
                {
                    string formatted = CalculatorEvaluator.FormatResult(result);
                    _history.Insert(0, $"{_expression} = {formatted}");
                    if (_history.Count > 3) _history.RemoveAt(_history.Count - 1);
                    _displayValue = formatted;
                    _expression = formatted;
                    _justEvaluated = true;
                }
                else
                {
                    _displayValue = "Error";
                    _justEvaluated = true;
                }
                RefreshDisplay();
                return;
            }

            bool isOp = IsOperator(key) || key == "%";
            if (_justEvaluated && !isOp)
            {
                _expression = "";
            }
            _justEvaluated = false;

            if (isOp && _expression.Length == 0)
            {
                _expression = _displayValue == "Error" ? "0" : _displayValue;
            }

            if (isOp && _expression.Length > 0 && (IsOperator(_expression[^1].ToString()) || _expression[^1] == '%'))
            {
                _expression = _expression.Substring(0, _expression.Length - 1) + key;
            }
            else
            {
                _expression += key;
            }

            _displayValue = _expression;
            RefreshDisplay();
        }

        private void RefreshDisplay()
        {
            if (_exprText != null) _exprText.text = _expression;
            if (_displayText != null) _displayText.text = _displayValue;
            if (_historyText != null) _historyText.text = string.Join("  |  ", _history);
        }

        private static bool IsOperator(string s) => s == "+" || s == "-" || s == "×" || s == "÷";
    }
}
