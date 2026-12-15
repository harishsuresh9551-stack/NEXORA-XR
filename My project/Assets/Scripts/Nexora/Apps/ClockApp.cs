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
    /// Live spatial Clock application featuring Real-Time World Clock (12h/24h), Stopwatch with Laps, and Countdown Timer.
    /// </summary>
    public sealed class ClockApp : MonoBehaviour
    {
        private enum TabMode { Clock, Stopwatch, Timer }

        private TabMode _tab = TabMode.Clock;
        private NexoraAudioSynth _audio;

        private GameObject _clockPanel;
        private GameObject _stopwatchPanel;
        private GameObject _timerPanel;

        // World Clock
        private TextMeshProUGUI _timeBigText;
        private TextMeshProUGUI _dateText;
        private TextMeshProUGUI _formatBtnLabel;
        private bool _use24Hour;

        // Stopwatch
        private TextMeshProUGUI _swTimeText;
        private TextMeshProUGUI _swLapsText;
        private TextMeshProUGUI _swStartLabel;
        private readonly List<string> _laps = new List<string>(8);
        private bool _swRunning;
        private float _swElapsed;

        // Timer
        private TextMeshProUGUI _timerDisplayText;
        private TextMeshProUGUI _timerStartLabel;
        private float _timerDuration = 180f;
        private float _timerRemaining = 180f;
        private bool _timerRunning;
        private float _clockSecondCheck;

        public void BuildUI(RectTransform contentRoot, ProceduralGlassSprites sprites, NexoraAudioSynth audio)
        {
            _audio = audio;
            _use24Hour = PlayerPrefs.GetInt(NexoraTheme.PrefClock24Hour, 0) == 1;

            // Top Tab Strip
            var tabs = WindowChromeFactory.CreateUIObject("ClockTabs", contentRoot);
            var tabRect = tabs.GetComponent<RectTransform>();
            tabRect.anchorMin = new Vector2(0f, 1f);
            tabRect.anchorMax = new Vector2(1f, 1f);
            tabRect.pivot = new Vector2(0.5f, 1f);
            tabRect.offsetMin = new Vector2(6f, -52f);
            tabRect.offsetMax = new Vector2(-6f, -6f);
            var hlg = tabs.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 8f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;

            WindowChromeFactory.CreateGlassButton(tabs.transform, sprites, audio, "TabClock", "World Clock", NexoraTheme.ButtonNormal, 15, () => SwitchTab(TabMode.Clock));
            WindowChromeFactory.CreateGlassButton(tabs.transform, sprites, audio, "TabStopwatch", "Stopwatch", NexoraTheme.ButtonNormal, 15, () => SwitchTab(TabMode.Stopwatch));
            WindowChromeFactory.CreateGlassButton(tabs.transform, sprites, audio, "TabTimer", "Timer", NexoraTheme.ButtonNormal, 15, () => SwitchTab(TabMode.Timer));

            // 1. World Clock Panel
            _clockPanel = CreateTabContainer("ClockView", contentRoot, sprites);
            _timeBigText = WindowChromeFactory.CreateTMP("LiveTime", _clockPanel.transform, "12:00:00", 54, FontStyles.Bold, NexoraTheme.AccentCyan, TextAlignmentOptions.Center);
            WindowChromeFactory.StretchFull(_timeBigText.gameObject, new Vector2(12f, 110f), new Vector2(-12f, -30f));
            _timeBigText.raycastTarget = false;

            _dateText = WindowChromeFactory.CreateTMP("LiveDate", _clockPanel.transform, "", 18, FontStyles.Normal, NexoraTheme.TextSecondary, TextAlignmentOptions.Center);
            WindowChromeFactory.StretchFull(_dateText.gameObject, new Vector2(12f, 64f), new Vector2(-12f, -146f));
            _dateText.raycastTarget = false;

            var fmtBtn = WindowChromeFactory.CreateGlassButton(_clockPanel.transform, sprites, audio, "Toggle24HBtn", _use24Hour ? "Switch to 12-Hour" : "Switch to 24-Hour", NexoraTheme.ButtonNormal, 15, Toggle24Hour);
            var fmtRect = fmtBtn.GetComponent<RectTransform>();
            fmtRect.anchorMin = new Vector2(0.22f, 0f);
            fmtRect.anchorMax = new Vector2(0.78f, 0f);
            fmtRect.pivot = new Vector2(0.5f, 0f);
            fmtRect.offsetMin = new Vector2(0f, 16f);
            fmtRect.offsetMax = new Vector2(0f, 62f);
            _formatBtnLabel = fmtBtn.GetComponentInChildren<TextMeshProUGUI>();

            // 2. Stopwatch Panel
            _stopwatchPanel = CreateTabContainer("StopwatchView", contentRoot, sprites);
            _swTimeText = WindowChromeFactory.CreateTMP("SwTime", _stopwatchPanel.transform, "00:00.00", 48, FontStyles.Bold, NexoraTheme.TextPrimary, TextAlignmentOptions.Center);
            WindowChromeFactory.StretchFull(_swTimeText.gameObject, new Vector2(12f, 150f), new Vector2(-12f, -20f));
            _swTimeText.raycastTarget = false;

            _swLapsText = WindowChromeFactory.CreateTMP("SwLaps", _stopwatchPanel.transform, "Tap Start to measure intervals", 14, FontStyles.Normal, NexoraTheme.TextSecondary, TextAlignmentOptions.Top);
            WindowChromeFactory.StretchFull(_swLapsText.gameObject, new Vector2(18f, 70f), new Vector2(-18f, -110f));
            _swLapsText.raycastTarget = false;

            var swRow = CreateBottomButtonRow(_stopwatchPanel.transform);
            var swStart = WindowChromeFactory.CreateGlassButton(swRow.transform, sprites, audio, "SwStartBtn", "Start", new Color(0.16f, 0.56f, 0.78f, 0.92f), 15, ToggleStopwatch);
            _swStartLabel = swStart.GetComponentInChildren<TextMeshProUGUI>();
            WindowChromeFactory.CreateGlassButton(swRow.transform, sprites, audio, "SwLapBtn", "Lap", NexoraTheme.ButtonNormal, 15, RecordLap);
            WindowChromeFactory.CreateGlassButton(swRow.transform, sprites, audio, "SwResetBtn", "Reset", NexoraTheme.ButtonNormal, 15, ResetStopwatch);

            // 3. Countdown Timer Panel
            _timerPanel = CreateTabContainer("TimerView", contentRoot, sprites);
            _timerDisplayText = WindowChromeFactory.CreateTMP("TimerReadout", _timerPanel.transform, "03:00", 54, FontStyles.Bold, NexoraTheme.AccentPurple, TextAlignmentOptions.Center);
            WindowChromeFactory.StretchFull(_timerDisplayText.gameObject, new Vector2(12f, 146f), new Vector2(-12f, -14f));
            _timerDisplayText.raycastTarget = false;

            var presetRow = WindowChromeFactory.CreateUIObject("TimerPresets", _timerPanel.transform);
            var pRect = presetRow.GetComponent<RectTransform>();
            pRect.anchorMin = new Vector2(0f, 0f);
            pRect.anchorMax = new Vector2(1f, 0f);
            pRect.offsetMin = new Vector2(14f, 74f);
            pRect.offsetMax = new Vector2(-14f, 120f);
            var ph = presetRow.AddComponent<HorizontalLayoutGroup>();
            ph.spacing = 6f;
            ph.childControlWidth = true;
            ph.childControlHeight = true;
            ph.childForceExpandWidth = true;
            ph.childForceExpandHeight = true;

            WindowChromeFactory.CreateGlassButton(presetRow.transform, sprites, audio, "Preset1m", "1m", NexoraTheme.ButtonNormal, 14, () => SetTimerPreset(60f));
            WindowChromeFactory.CreateGlassButton(presetRow.transform, sprites, audio, "Preset3m", "3m", NexoraTheme.ButtonNormal, 14, () => SetTimerPreset(180f));
            WindowChromeFactory.CreateGlassButton(presetRow.transform, sprites, audio, "Preset5m", "5m", NexoraTheme.ButtonNormal, 14, () => SetTimerPreset(300f));
            WindowChromeFactory.CreateGlassButton(presetRow.transform, sprites, audio, "Minus30s", "-30s", NexoraTheme.ButtonNormal, 14, () => AdjustTimer(-30f));
            WindowChromeFactory.CreateGlassButton(presetRow.transform, sprites, audio, "Plus30s", "+30s", NexoraTheme.ButtonNormal, 14, () => AdjustTimer(30f));

            var tRow = CreateBottomButtonRow(_timerPanel.transform);
            var tStart = WindowChromeFactory.CreateGlassButton(tRow.transform, sprites, audio, "TimerStartBtn", "Start", new Color(0.16f, 0.56f, 0.78f, 0.92f), 15, ToggleTimer);
            _timerStartLabel = tStart.GetComponentInChildren<TextMeshProUGUI>();
            WindowChromeFactory.CreateGlassButton(tRow.transform, sprites, audio, "TimerResetBtn", "Reset", NexoraTheme.ButtonNormal, 15, ResetTimer);

            SwitchTab(TabMode.Clock);
            UpdateClockText();
            UpdateTimerText();
        }

        private void Update()
        {
            if (Time.unscaledTime - _clockSecondCheck >= 0.25f)
            {
                _clockSecondCheck = Time.unscaledTime;
                UpdateClockText();
            }

            if (_swRunning)
            {
                _swElapsed += Time.unscaledDeltaTime;
                if (_swTimeText != null)
                {
                    int mins = (int)(_swElapsed / 60f);
                    float secs = _swElapsed % 60f;
                    _swTimeText.text = $"{mins:00}:{secs:00.00}";
                }
            }

            if (_timerRunning)
            {
                _timerRemaining -= Time.unscaledDeltaTime;
                if (_timerRemaining <= 0f)
                {
                    _timerRemaining = 0f;
                    _timerRunning = false;
                    if (_timerStartLabel != null) _timerStartLabel.text = "Start";
                    if (_timerDisplayText != null) _timerDisplayText.color = NexoraTheme.AccentEmerald;
                    _audio?.PlayTimerAlarm();
                }
                UpdateTimerText();
            }
        }

        private void SwitchTab(TabMode mode)
        {
            _tab = mode;
            if (_clockPanel != null) _clockPanel.SetActive(_tab == TabMode.Clock);
            if (_stopwatchPanel != null) _stopwatchPanel.SetActive(_tab == TabMode.Stopwatch);
            if (_timerPanel != null) _timerPanel.SetActive(_tab == TabMode.Timer);
        }

        private void Toggle24Hour()
        {
            _use24Hour = !_use24Hour;
            PlayerPrefs.SetInt(NexoraTheme.PrefClock24Hour, _use24Hour ? 1 : 0);
            PlayerPrefs.Save();
            if (_formatBtnLabel != null) _formatBtnLabel.text = _use24Hour ? "Switch to 12-Hour" : "Switch to 24-Hour";
            UpdateClockText();
        }

        private void UpdateClockText()
        {
            DateTime now = DateTime.Now;
            if (_timeBigText != null)
            {
                _timeBigText.text = _use24Hour ? now.ToString("HH:mm:ss") : now.ToString("hh:mm:ss tt");
            }
            if (_dateText != null)
            {
                _dateText.text = $"{now:dddd, MMMM dd, yyyy} · {TimeZoneInfo.Local.StandardName}";
            }
        }

        private void ToggleStopwatch()
        {
            _swRunning = !_swRunning;
            if (_swStartLabel != null) _swStartLabel.text = _swRunning ? "Pause" : "Start";
        }

        private void RecordLap()
        {
            int mins = (int)(_swElapsed / 60f);
            float secs = _swElapsed % 60f;
            _laps.Insert(0, $"Lap {_laps.Count + 1}: {mins:00}:{secs:00.00}");
            if (_laps.Count > 4) _laps.RemoveAt(_laps.Count - 1);
            if (_swLapsText != null) _swLapsText.text = string.Join("\n", _laps);
        }

        private void ResetStopwatch()
        {
            _swRunning = false;
            _swElapsed = 0f;
            _laps.Clear();
            if (_swTimeText != null) _swTimeText.text = "00:00.00";
            if (_swLapsText != null) _swLapsText.text = "Tap Start to measure intervals";
            if (_swStartLabel != null) _swStartLabel.text = "Start";
        }

        private void SetTimerPreset(float seconds)
        {
            _timerRunning = false;
            _timerDuration = seconds;
            _timerRemaining = seconds;
            if (_timerStartLabel != null) _timerStartLabel.text = "Start";
            if (_timerDisplayText != null) _timerDisplayText.color = NexoraTheme.AccentPurple;
            UpdateTimerText();
        }

        private void AdjustTimer(float delta)
        {
            _timerDuration = Mathf.Max(15f, _timerRemaining + delta);
            _timerRemaining = _timerDuration;
            UpdateTimerText();
        }

        private void ToggleTimer()
        {
            if (_timerRemaining <= 0f) _timerRemaining = _timerDuration;
            _timerRunning = !_timerRunning;
            if (_timerStartLabel != null) _timerStartLabel.text = _timerRunning ? "Pause" : "Start";
            if (_timerDisplayText != null) _timerDisplayText.color = _timerRunning ? NexoraTheme.AccentCyan : NexoraTheme.AccentPurple;
        }

        private void ResetTimer()
        {
            _timerRunning = false;
            _timerRemaining = _timerDuration;
            if (_timerStartLabel != null) _timerStartLabel.text = "Start";
            if (_timerDisplayText != null) _timerDisplayText.color = NexoraTheme.AccentPurple;
            UpdateTimerText();
        }

        private void UpdateTimerText()
        {
            if (_timerDisplayText == null) return;
            int total = Mathf.CeilToInt(_timerRemaining);
            _timerDisplayText.text = $"{total / 60:00}:{total % 60:00}";
        }

        private static GameObject CreateTabContainer(string name, RectTransform contentRoot, ProceduralGlassSprites sprites)
        {
            var go = WindowChromeFactory.CreateUIObject(name, contentRoot);
            WindowChromeFactory.StretchFull(go, new Vector2(6f, 6f), new Vector2(-6f, -60f));
            var img = go.AddComponent<UnityEngine.UI.Image>();
            img.sprite = sprites.GlassPanel;
            img.type = UnityEngine.UI.Image.Type.Sliced;
            img.color = NexoraTheme.GlassSurfaceCard;
            img.raycastTarget = false;
            return go;
        }

        private static GameObject CreateBottomButtonRow(Transform parent)
        {
            var row = WindowChromeFactory.CreateUIObject("ActionRow", parent);
            var rect = row.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0f, 0f);
            rect.anchorMax = new Vector2(1f, 0f);
            rect.offsetMin = new Vector2(14f, 14f);
            rect.offsetMax = new Vector2(-14f, 62f);
            var hlg = row.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 10f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;
            return row;
        }
    }
}
