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
    /// JSON-backed Calendar event persistence store under persistentDataPath/nexora_events.json.
    /// </summary>
    public sealed class CalendarStore
    {
        [Serializable]
        public sealed class CalendarEvent
        {
            public string dateIso;
            public string title;
        }

        [Serializable]
        private sealed class CalendarDocument
        {
            public List<CalendarEvent> events = new List<CalendarEvent>();
        }

        private readonly string _filePath;
        public List<CalendarEvent> Events { get; } = new List<CalendarEvent>();

        public CalendarStore(string storageFolder)
        {
            _filePath = Path.Combine(storageFolder, "nexora_events.json");
            LoadOrCreateDefault();
        }

        public void LoadOrCreateDefault()
        {
            Events.Clear();
            try
            {
                if (File.Exists(_filePath))
                {
                    string json = File.ReadAllText(_filePath);
                    var doc = JsonUtility.FromJson<CalendarDocument>(json);
                    if (doc?.events != null) Events.AddRange(doc.events);
                    return;
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[NEXORA XR] Failed reading calendar store: {ex.Message}");
            }

            string todayIso = DateTime.Now.ToString("yyyy-MM-dd");
            Events.Add(new CalendarEvent { dateIso = todayIso, title = "NEXORA XR Spatial Workspace Session" });
            Save();
        }

        public void AddEvent(string dateIso, string title)
        {
            if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(dateIso)) return;
            Events.Add(new CalendarEvent { dateIso = dateIso, title = title.Trim() });
            Save();
        }

        public void ClearDay(string dateIso)
        {
            Events.RemoveAll(e => string.Equals(e.dateIso, dateIso, StringComparison.Ordinal));
            Save();
        }

        public List<CalendarEvent> GetForDay(string dateIso)
        {
            var list = new List<CalendarEvent>();
            for (int i = 0; i < Events.Count; i++)
            {
                if (string.Equals(Events[i].dateIso, dateIso, StringComparison.Ordinal))
                    list.Add(Events[i]);
            }
            return list;
        }

        public bool HasEventsOnDay(string dateIso)
        {
            for (int i = 0; i < Events.Count; i++)
            {
                if (string.Equals(Events[i].dateIso, dateIso, StringComparison.Ordinal)) return true;
            }
            return false;
        }

        public void Save()
        {
            try
            {
                string dir = Path.GetDirectoryName(_filePath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                var doc = new CalendarDocument { events = new List<CalendarEvent>(Events) };
                File.WriteAllText(_filePath, JsonUtility.ToJson(doc, true));
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[NEXORA XR] Failed saving calendar store: {ex.Message}");
            }
        }
    }

    /// <summary>
    /// Live spatial Clock & Calendar application featuring World Clock (12h/24h), Stopwatch with Laps, Timer, and Persistent Calendar.
    /// </summary>
    public sealed class ClockApp : MonoBehaviour
    {
        private enum TabMode { Clock, Stopwatch, Timer, Calendar }

        private TabMode _tab = TabMode.Clock;
        private NexoraAudioSynth _audio;

        private GameObject _clockPanel;
        private GameObject _stopwatchPanel;
        private GameObject _timerPanel;
        private GameObject _calendarPanel;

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

        // Calendar
        private CalendarStore _calendarStore;
        private DateTime _viewMonth;
        private DateTime _selectedDate;
        private TextMeshProUGUI _calMonthLabel;
        private TextMeshProUGUI _calDayEventsLabel;
        private TMP_InputField _calInput;
        private readonly UnityEngine.UI.Image[] _calCellBg = new UnityEngine.UI.Image[42];
        private readonly TextMeshProUGUI[] _calCellText = new TextMeshProUGUI[42];
        private readonly DateTime[] _calCellDate = new DateTime[42];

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

            WindowChromeFactory.CreateGlassButton(tabs.transform, sprites, audio, "TabClock", "Clock", NexoraTheme.ButtonNormal, 14, () => SwitchTab(TabMode.Clock));
            WindowChromeFactory.CreateGlassButton(tabs.transform, sprites, audio, "TabStopwatch", "Stopwatch", NexoraTheme.ButtonNormal, 14, () => SwitchTab(TabMode.Stopwatch));
            WindowChromeFactory.CreateGlassButton(tabs.transform, sprites, audio, "TabTimer", "Timer", NexoraTheme.ButtonNormal, 14, () => SwitchTab(TabMode.Timer));
            WindowChromeFactory.CreateGlassButton(tabs.transform, sprites, audio, "TabCalendar", "Calendar", NexoraTheme.ButtonNormal, 14, () => SwitchTab(TabMode.Calendar));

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

            // 4. Calendar Panel
            BuildCalendarPanel(contentRoot, sprites, audio);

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

        public void OpenCalendarTab() => SwitchTab(TabMode.Calendar);

        private void SwitchTab(TabMode mode)
        {
            _tab = mode;
            if (_clockPanel != null) _clockPanel.SetActive(_tab == TabMode.Clock);
            if (_stopwatchPanel != null) _stopwatchPanel.SetActive(_tab == TabMode.Stopwatch);
            if (_timerPanel != null) _timerPanel.SetActive(_tab == TabMode.Timer);
            if (_calendarPanel != null) _calendarPanel.SetActive(_tab == TabMode.Calendar);
            if (_tab == TabMode.Calendar) RefreshCalendarGrid();
        }

        private void BuildCalendarPanel(RectTransform contentRoot, ProceduralGlassSprites sprites, NexoraAudioSynth audio)
        {
            _calendarStore = new CalendarStore(Application.persistentDataPath);
            _selectedDate = DateTime.Today;
            _viewMonth = new DateTime(_selectedDate.Year, _selectedDate.Month, 1);

            _calendarPanel = CreateTabContainer("CalendarView", contentRoot, sprites);

            // Month Nav Row
            var nav = WindowChromeFactory.CreateUIObject("CalNav", _calendarPanel.transform);
            var navRect = nav.GetComponent<RectTransform>();
            navRect.anchorMin = new Vector2(0f, 1f);
            navRect.anchorMax = new Vector2(1f, 1f);
            navRect.pivot = new Vector2(0.5f, 1f);
            navRect.offsetMin = new Vector2(8f, -34f);
            navRect.offsetMax = new Vector2(-8f, -6f);

            var prevM = WindowChromeFactory.CreateGlassButton(nav.transform, sprites, audio, "PrevMonthBtn", "<", NexoraTheme.ButtonNormal, 14, () => StepMonth(-1));
            var pmr = prevM.GetComponent<RectTransform>();
            pmr.anchorMin = new Vector2(0f, 0f); pmr.anchorMax = new Vector2(0f, 1f); pmr.pivot = new Vector2(0f, 0.5f);
            pmr.anchoredPosition = Vector2.zero; pmr.sizeDelta = new Vector2(36f, 0f);

            _calMonthLabel = WindowChromeFactory.CreateTMP("CalMonth", nav.transform, "", 15, FontStyles.Bold, NexoraTheme.AccentCyan, TextAlignmentOptions.Center);
            var cml = _calMonthLabel.rectTransform;
            cml.anchorMin = Vector2.zero; cml.anchorMax = Vector2.one;
            cml.offsetMin = new Vector2(40f, 0f); cml.offsetMax = new Vector2(-104f, 0f);
            _calMonthLabel.raycastTarget = false;

            var todayBtn = WindowChromeFactory.CreateGlassButton(nav.transform, sprites, audio, "TodayBtn", "Today", NexoraTheme.ButtonNormal, 12, JumpToToday);
            var tbr = todayBtn.GetComponent<RectTransform>();
            tbr.anchorMin = new Vector2(1f, 0f); tbr.anchorMax = new Vector2(1f, 1f); tbr.pivot = new Vector2(1f, 0.5f);
            tbr.anchoredPosition = new Vector2(-42f, 0f); tbr.sizeDelta = new Vector2(58f, 0f);

            var nextM = WindowChromeFactory.CreateGlassButton(nav.transform, sprites, audio, "NextMonthBtn", ">", NexoraTheme.ButtonNormal, 14, () => StepMonth(1));
            var nmr = nextM.GetComponent<RectTransform>();
            nmr.anchorMin = new Vector2(1f, 0f); nmr.anchorMax = new Vector2(1f, 1f); nmr.pivot = new Vector2(1f, 0.5f);
            nmr.anchoredPosition = Vector2.zero; nmr.sizeDelta = new Vector2(36f, 0f);

            // Weekday Labels
            var wkRow = WindowChromeFactory.CreateUIObject("WeekdayRow", _calendarPanel.transform);
            var wkRect = wkRow.GetComponent<RectTransform>();
            wkRect.anchorMin = new Vector2(0f, 1f); wkRect.anchorMax = new Vector2(1f, 1f);
            wkRect.offsetMin = new Vector2(10f, -54f); wkRect.offsetMax = new Vector2(-10f, -36f);
            var wkh = wkRow.AddComponent<HorizontalLayoutGroup>();
            wkh.spacing = 4f; wkh.childControlWidth = true; wkh.childControlHeight = true;
            wkh.childForceExpandWidth = true; wkh.childForceExpandHeight = true;
            string[] days = { "Su", "Mo", "Tu", "We", "Th", "Fr", "Sa" };
            for (int d = 0; d < 7; d++)
            {
                var lbl = WindowChromeFactory.CreateTMP($"Wk_{d}", wkRow.transform, days[d], 11, FontStyles.Bold, NexoraTheme.TextMuted, TextAlignmentOptions.Center);
                lbl.raycastTarget = false;
            }

            // 6x7 Grid
            var gridGo = WindowChromeFactory.CreateUIObject("CalGrid", _calendarPanel.transform);
            var gRect = gridGo.GetComponent<RectTransform>();
            gRect.anchorMin = new Vector2(0f, 0.45f); gRect.anchorMax = new Vector2(1f, 1f);
            gRect.offsetMin = new Vector2(10f, 4f); gRect.offsetMax = new Vector2(-10f, -56f);
            var grid = gridGo.AddComponent<GridLayoutGroup>();
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 7;
            grid.spacing = new Vector2(4f, 3f);
            grid.cellSize = new Vector2(54f, 20f);
            grid.childAlignment = TextAnchor.UpperCenter;

            for (int i = 0; i < 42; i++)
            {
                int idx = i;
                var cellBtn = WindowChromeFactory.CreateGlassButton(gridGo.transform, sprites, audio, $"CalCell_{i}", "", NexoraTheme.ButtonNormal, 12, () => SelectCalendarCell(idx));
                _calCellBg[i] = cellBtn.GetComponent<UnityEngine.UI.Image>();
                _calCellText[i] = cellBtn.GetComponentInChildren<TextMeshProUGUI>();
            }

            // Selected Day Events + Add Input
            _calDayEventsLabel = WindowChromeFactory.CreateTMP("CalEvents", _calendarPanel.transform, "", 12, FontStyles.Normal, NexoraTheme.TextPrimary, TextAlignmentOptions.TopLeft);
            var er = _calDayEventsLabel.rectTransform;
            er.anchorMin = new Vector2(0f, 0f); er.anchorMax = new Vector2(1f, 0.43f);
            er.offsetMin = new Vector2(12f, 46f); er.offsetMax = new Vector2(-12f, -4f);
            _calDayEventsLabel.raycastTarget = false;

            var inputGo = WindowChromeFactory.CreateUIObject("CalEventInput", _calendarPanel.transform);
            var ir = inputGo.GetComponent<RectTransform>();
            ir.anchorMin = new Vector2(0f, 0f); ir.anchorMax = new Vector2(1f, 0f); ir.pivot = new Vector2(0.5f, 0f);
            ir.offsetMin = new Vector2(10f, 8f); ir.offsetMax = new Vector2(-150f, 42f);
            var inBg = inputGo.AddComponent<UnityEngine.UI.Image>();
            inBg.sprite = sprites.GlassPanel; inBg.type = UnityEngine.UI.Image.Type.Sliced;
            inBg.color = new Color(0.05f, 0.08f, 0.14f, 0.88f);

            var textArea = WindowChromeFactory.CreateUIObject("TextArea", inputGo.transform);
            WindowChromeFactory.StretchFull(textArea, new Vector2(8f, 4f), new Vector2(-8f, -4f));
            textArea.AddComponent<RectMask2D>();
            var ph = WindowChromeFactory.CreateTMP("Placeholder", textArea.transform, "Add reminder for selected day...", 12, FontStyles.Italic, NexoraTheme.TextMuted, TextAlignmentOptions.MidlineLeft);
            WindowChromeFactory.StretchFull(ph.gameObject, Vector2.zero, Vector2.zero);
            var txt = WindowChromeFactory.CreateTMP("Text", textArea.transform, "", 12, FontStyles.Normal, NexoraTheme.TextPrimary, TextAlignmentOptions.MidlineLeft);
            WindowChromeFactory.StretchFull(txt.gameObject, Vector2.zero, Vector2.zero);

            _calInput = inputGo.AddComponent<TMP_InputField>();
            _calInput.textViewport = textArea.GetComponent<RectTransform>();
            _calInput.textComponent = txt;
            _calInput.placeholder = ph;

            var addBtn = WindowChromeFactory.CreateGlassButton(_calendarPanel.transform, sprites, audio, "AddEventBtn", "+ Add", new Color(0.16f, 0.54f, 0.76f, 0.92f), 12, AddSelectedDayEvent);
            var ar = addBtn.GetComponent<RectTransform>();
            ar.anchorMin = new Vector2(1f, 0f); ar.anchorMax = new Vector2(1f, 0f); ar.pivot = new Vector2(1f, 0f);
            ar.anchoredPosition = new Vector2(-74f, 8f); ar.sizeDelta = new Vector2(68f, 34f);

            var clrBtn = WindowChromeFactory.CreateGlassButton(_calendarPanel.transform, sprites, audio, "ClearDayBtn", "Clear", NexoraTheme.ButtonNormal, 12, ClearSelectedDayEvents);
            var cr = clrBtn.GetComponent<RectTransform>();
            cr.anchorMin = new Vector2(1f, 0f); cr.anchorMax = new Vector2(1f, 0f); cr.pivot = new Vector2(1f, 0f);
            cr.anchoredPosition = new Vector2(-10f, 8f); cr.sizeDelta = new Vector2(58f, 34f);

            RefreshCalendarGrid();
        }

        private void StepMonth(int delta)
        {
            _viewMonth = _viewMonth.AddMonths(delta);
            RefreshCalendarGrid();
        }

        private void JumpToToday()
        {
            _selectedDate = DateTime.Today;
            _viewMonth = new DateTime(_selectedDate.Year, _selectedDate.Month, 1);
            RefreshCalendarGrid();
        }

        private void SelectCalendarCell(int index)
        {
            if (index < 0 || index >= 42) return;
            _selectedDate = _calCellDate[index];
            if (_selectedDate.Month != _viewMonth.Month || _selectedDate.Year != _viewMonth.Year)
            {
                _viewMonth = new DateTime(_selectedDate.Year, _selectedDate.Month, 1);
            }
            RefreshCalendarGrid();
        }

        private void AddSelectedDayEvent()
        {
            if (_calInput == null || string.IsNullOrWhiteSpace(_calInput.text)) return;
            _calendarStore.AddEvent(_selectedDate.ToString("yyyy-MM-dd"), _calInput.text);
            _calInput.text = string.Empty;
            RefreshCalendarGrid();
        }

        private void ClearSelectedDayEvents()
        {
            _calendarStore.ClearDay(_selectedDate.ToString("yyyy-MM-dd"));
            RefreshCalendarGrid();
        }

        private void RefreshCalendarGrid()
        {
            if (_calMonthLabel != null) _calMonthLabel.text = _viewMonth.ToString("MMMM yyyy");
            int startDow = (int)_viewMonth.DayOfWeek;
            DateTime firstCell = _viewMonth.AddDays(-startDow);

            for (int i = 0; i < 42; i++)
            {
                DateTime d = firstCell.AddDays(i);
                _calCellDate[i] = d;
                bool inMonth = d.Month == _viewMonth.Month;
                bool isToday = d.Date == DateTime.Today;
                bool isSelected = d.Date == _selectedDate.Date;
                bool hasEv = _calendarStore.HasEventsOnDay(d.ToString("yyyy-MM-dd"));

                if (_calCellText[i] != null)
                {
                    _calCellText[i].text = hasEv ? $"{d.Day}•" : d.Day.ToString();
                    _calCellText[i].color = inMonth ? NexoraTheme.TextPrimary : new Color(0.45f, 0.52f, 0.64f, 0.55f);
                }
                if (_calCellBg[i] != null)
                {
                    if (isSelected) _calCellBg[i].color = new Color(0.28f, 0.24f, 0.60f, 0.92f);
                    else if (isToday) _calCellBg[i].color = new Color(0.14f, 0.48f, 0.66f, 0.85f);
                    else _calCellBg[i].color = inMonth ? NexoraTheme.ButtonNormal : new Color(0.06f, 0.08f, 0.14f, 0.45f);
                }
            }

            if (_calDayEventsLabel != null)
            {
                string iso = _selectedDate.ToString("yyyy-MM-dd");
                var list = _calendarStore.GetForDay(iso);
                if (list.Count == 0)
                {
                    _calDayEventsLabel.text = $"<b>{_selectedDate:ddd, MMM dd}</b> · No reminders scheduled.";
                }
                else
                {
                    var lines = new List<string>(list.Count + 1) { $"<b>{_selectedDate:ddd, MMM dd}</b> ({list.Count}):" };
                    for (int i = 0; i < Mathf.Min(list.Count, 3); i++) lines.Add($"• {list[i].title}");
                    _calDayEventsLabel.text = string.Join("\n", lines);
                }
            }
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
