using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;
using TMPro;
using Nexora.Apps;
using Nexora.Core;
using Nexora.Spatial;
using Nexora.XR;

namespace Nexora.UI
{
    /// <summary>
    /// Root mixed-reality spatial workspace orchestrator assembling the VisionOS / Quest inspired
    /// curved cockpit layout, top minimal branding header, collapsible HUD toggle, and all spatial apps.
    /// </summary>
    public sealed class NexoraWorkspaceController : MonoBehaviour
    {
        [Header("Scene References")]
        [SerializeField] private NexoraAREnvironment arEnvironment;
        [SerializeField] private SpatialGestureController gestureController;
        [SerializeField] private Transform spatialHub;
        [SerializeField] private List<VideoClip> bundledMediaClips = new List<VideoClip>();

        private readonly Dictionary<string, SpatialWindow> _windows = new Dictionary<string, SpatialWindow>();
        private ProceduralGlassSprites _sprites;
        private NexoraAudioSynth _audio;
        private LauncherController _launcher;
        private CurvedDockController _dock;
        private DiagnosticsApp _diagnostics;
        private MediaPlayerApp _mediaApp;
        private NotesApp _notesApp;
        private CalculatorApp _calculatorApp;
        private ClockApp _clockApp;
        private SettingsApp _settingsApp;

        private GameObject _hudRestoreOverlay;
        private CanvasGroup _topBrandGroup;
        private UnityEngine.UI.Image _statusDot;
        private TextMeshProUGUI _statusHeaderText;
        private bool _hudVisible = true;
        private bool _mediaCinemaActive;
        private int _nextSortOrder = 20;

        private void Awake()
        {
            Application.targetFrameRate = NexoraTheme.DefaultTargetFps;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;

            _sprites = new ProceduralGlassSprites();
            _audio = gameObject.AddComponent<NexoraAudioSynth>();

            if (arEnvironment == null) arEnvironment = FindAnyObjectByType<NexoraAREnvironment>();
            if (gestureController == null) gestureController = FindAnyObjectByType<SpatialGestureController>();
            if (spatialHub == null)
            {
                var hubGo = new GameObject("SpatialWorkspaceHub");
                spatialHub = hubGo.transform;
            }

            BuildSpatialWorkspace();
        }

        private void OnEnable()
        {
            if (arEnvironment != null) arEnvironment.StateUpdated += UpdateTopStatusBadge;
        }

        private void OnDisable()
        {
            if (arEnvironment != null) arEnvironment.StateUpdated -= UpdateTopStatusBadge;
        }

        private void OnDestroy()
        {
            _sprites?.Dispose();
        }

        public void SetBundledClips(IEnumerable<VideoClip> clips)
        {
            bundledMediaClips.Clear();
            if (clips != null) bundledMediaClips.AddRange(clips);
            if (_mediaApp != null) _mediaApp.SetBundledClips(bundledMediaClips);
        }

        public void SetSceneBindings(NexoraAREnvironment env, SpatialGestureController gestures, Transform hub)
        {
            arEnvironment = env;
            gestureController = gestures;
            spatialHub = hub;
        }

        public void ToggleHudVisibility() => SetHudVisible(!_hudVisible);

        public void SetHudVisible(bool visible)
        {
            _hudVisible = visible;
            if (_topBrandGroup != null)
            {
                _topBrandGroup.alpha = visible ? 1f : 0f;
                _topBrandGroup.interactable = visible;
                _topBrandGroup.blocksRaycasts = visible;
            }

            if (spatialHub != null)
            {
                spatialHub.gameObject.SetActive(visible);
            }

            if (_hudRestoreOverlay != null)
            {
                _hudRestoreOverlay.SetActive(!visible);
            }
        }

        public void OpenOrToggleWindow(string id)
        {
            if (_windows.TryGetValue(id, out var win))
            {
                win.ToggleWindow();
            }
        }

        public void FocusOrOpenWindow(string id)
        {
            if (_windows.TryGetValue(id, out var win))
            {
                win.OpenWindow();
            }
        }

        public void ToggleMediaCinemaMode()
        {
            _mediaCinemaActive = !_mediaCinemaActive;
            if (_windows.TryGetValue("media", out var mediaWin))
            {
                mediaWin.OpenWindow();
                mediaWin.SetUserScaleDirect(_mediaCinemaActive ? 1.38f : 1.0f);
            }

            if (_mediaCinemaActive)
            {
                if (_windows.TryGetValue("launcher", out var l) && l.IsOpen) l.MinimizeWindow();
                if (_windows.TryGetValue("diagnostics", out var d) && d.IsOpen) d.MinimizeWindow();
            }
            else
            {
                if (_windows.TryGetValue("launcher", out var l)) l.OpenWindow();
                if (_windows.TryGetValue("diagnostics", out var d)) d.OpenWindow();
                mediaWin?.FocusWindow();
            }
        }

        public void ResetSpatialWorkspace()
        {
            _mediaCinemaActive = false;
            foreach (var win in _windows.Values)
            {
                win.ResetTransformToDefault();
            }
            arEnvironment?.RecenterWorkspace();
        }

        private void BuildSpatialWorkspace()
        {
            Camera cam = arEnvironment != null ? arEnvironment.MainCamera : Camera.main;
            if (gestureController != null) gestureController.SetTargetCamera(cam);

            BuildMinimalBrandingBar(cam);
            BuildHudRestoreOverlay();

            // Helper computing inward arc facing relative to user camera ~1.45m in front of hub
            Quaternion ArcFacing(Vector3 localPos)
            {
                Vector3 dir = new Vector3(localPos.x, localPos.y * 0.15f, localPos.z + 1.45f);
                return Quaternion.LookRotation(dir.normalized, Vector3.up);
            }

            // 1. Large Central Floating Media Screen
            var mediaChrome = WindowChromeFactory.CreateWindow(
                spatialHub, _sprites, _audio, "media", "NEXORA Media Player",
                new Vector2(880f, 540f), 0.00095f,
                new Vector3(0f, 0.05f, 0.05f), ArcFacing(new Vector3(0f, 0.05f, 0.05f)),
                startOpen: true, allowClose: false);
            _mediaApp = mediaChrome.Window.gameObject.AddComponent<MediaPlayerApp>();
            _mediaApp.BuildUI(mediaChrome.ContentRoot, _sprites, _audio, bundledMediaClips, ToggleMediaCinemaMode);
            RegisterWindow(mediaChrome.Window, cam);

            // 2. Left-Side Floating Application Launcher
            var launcherPos = new Vector3(-0.68f, 0.05f, -0.14f);
            var launcherChrome = WindowChromeFactory.CreateWindow(
                spatialHub, _sprites, _audio, "launcher", "App Launcher",
                new Vector2(360f, 540f), 0.00095f,
                launcherPos, ArcFacing(launcherPos),
                startOpen: true, allowClose: false);
            _launcher = launcherChrome.Window.gameObject.AddComponent<LauncherController>();
            _launcher.BuildUI(
                launcherChrome.ContentRoot,
                _sprites,
                _audio,
                new[]
                {
                    ("media", "Media Screen", "Local & spatial video", NexoraTheme.AccentCyan, (System.Action)(() => FocusOrOpenWindow("media"))),
                    ("notes", "Notes", "Spatial text & local save", NexoraTheme.AccentEmerald, (System.Action)(() => OpenOrToggleWindow("notes"))),
                    ("calc", "Calculator", "Scientific & tape math", NexoraTheme.AccentAmber, (System.Action)(() => OpenOrToggleWindow("calc"))),
                    ("clock", "Clock", "World clock, timer & laps", NexoraTheme.AccentPurple, (System.Action)(() => OpenOrToggleWindow("clock"))),
                    ("settings", "Settings", "AR, glass & performance", NexoraTheme.TextPrimary, (System.Action)(() => OpenOrToggleWindow("settings"))),
                },
                () => arEnvironment?.DropAnchorAtScreenCenter(),
                () => arEnvironment?.RecenterWorkspace(),
                () =>
                {
                    bool next = !NexoraTheme.DefaultShowPlanes;
                    PlayerPrefs.SetInt(NexoraTheme.PrefShowPlanes, next ? 1 : 0);
                    PlayerPrefs.Save();
                    arEnvironment?.SetPlaneVisualization(next);
                });
            RegisterWindow(launcherChrome.Window, cam);

            // 3. Right-Side Floating Information & Developer Diagnostics Panel
            var diagPos = new Vector3(0.68f, 0.05f, -0.14f);
            var diagChrome = WindowChromeFactory.CreateWindow(
                spatialHub, _sprites, _audio, "diagnostics", "Diagnostics",
                new Vector2(380f, 540f), 0.00095f,
                diagPos, ArcFacing(diagPos),
                startOpen: true, allowClose: false);
            _diagnostics = diagChrome.Window.gameObject.AddComponent<DiagnosticsApp>();
            _diagnostics.BuildUI(
                diagChrome.ContentRoot,
                _sprites,
                _audio,
                arEnvironment,
                () => arEnvironment?.RecoverTrackingSession(),
                ResetSpatialWorkspace,
                ToggleHudVisibility);
            RegisterWindow(diagChrome.Window, cam);

            // 4. Secondary Functional App Windows (Docked neatly, open on tap with spring animation)
            var notesPos = new Vector3(-0.24f, 0.08f, -0.26f);
            var notesChrome = WindowChromeFactory.CreateWindow(
                spatialHub, _sprites, _audio, "notes", "NEXORA Notes",
                new Vector2(680f, 440f), 0.00095f,
                notesPos, ArcFacing(notesPos),
                startOpen: false, allowClose: true);
            _notesApp = notesChrome.Window.gameObject.AddComponent<NotesApp>();
            _notesApp.BuildUI(notesChrome.ContentRoot, _sprites, _audio);
            RegisterWindow(notesChrome.Window, cam);

            var calcPos = new Vector3(0.32f, 0.06f, -0.26f);
            var calcChrome = WindowChromeFactory.CreateWindow(
                spatialHub, _sprites, _audio, "calc", "Calculator",
                new Vector2(420f, 560f), 0.00095f,
                calcPos, ArcFacing(calcPos),
                startOpen: false, allowClose: true);
            _calculatorApp = calcChrome.Window.gameObject.AddComponent<CalculatorApp>();
            _calculatorApp.BuildUI(calcChrome.ContentRoot, _sprites, _audio);
            RegisterWindow(calcChrome.Window, cam);

            var clockPos = new Vector3(-0.18f, 0.04f, -0.24f);
            var clockChrome = WindowChromeFactory.CreateWindow(
                spatialHub, _sprites, _audio, "clock", "Clock & Timers",
                new Vector2(540f, 410f), 0.00095f,
                clockPos, ArcFacing(clockPos),
                startOpen: false, allowClose: true);
            _clockApp = clockChrome.Window.gameObject.AddComponent<ClockApp>();
            _clockApp.BuildUI(clockChrome.ContentRoot, _sprites, _audio);
            RegisterWindow(clockChrome.Window, cam);

            var setPos = new Vector3(0.18f, 0.04f, -0.24f);
            var setChrome = WindowChromeFactory.CreateWindow(
                spatialHub, _sprites, _audio, "settings", "NEXORA XR Settings",
                new Vector2(540f, 420f), 0.00095f,
                setPos, ArcFacing(setPos),
                startOpen: false, allowClose: true);
            _settingsApp = setChrome.Window.gameObject.AddComponent<SettingsApp>();
            _settingsApp.BuildUI(
                setChrome.ContentRoot,
                _sprites,
                _audio,
                arEnvironment,
                ApplyGlassOpacityToAll,
                ApplyScaleToAll,
                () => arEnvironment?.RecenterWorkspace(),
                ResetSpatialWorkspace);
            RegisterWindow(setChrome.Window, cam);

            // 5. Bottom Curved Application Dock
            var dockGo = new GameObject("CurvedAppDock");
            _dock = dockGo.AddComponent<CurvedDockController>();
            _dock.BuildDock(
                spatialHub,
                cam,
                _sprites,
                _audio,
                new[]
                {
                    ("media", "Media", NexoraTheme.AccentCyan, (System.Action)(() => OpenOrToggleWindow("media"))),
                    ("notes", "Notes", NexoraTheme.AccentEmerald, (System.Action)(() => OpenOrToggleWindow("notes"))),
                    ("calc", "Calc", NexoraTheme.AccentAmber, (System.Action)(() => OpenOrToggleWindow("calc"))),
                    ("clock", "Clock", NexoraTheme.AccentPurple, (System.Action)(() => OpenOrToggleWindow("clock"))),
                    ("settings", "Settings", NexoraTheme.TextPrimary, (System.Action)(() => OpenOrToggleWindow("settings"))),
                    ("recenter", "Recenter", NexoraTheme.AccentCyan, (System.Action)(() => arEnvironment?.RecenterWorkspace())),
                    ("reset", "Reset", NexoraTheme.AccentAmber, (System.Action)ResetSpatialWorkspace),
                    ("hud", "Hide UI", NexoraTheme.TextSecondary, (System.Action)ToggleHudVisibility),
                });

            ApplyGlassOpacityToAll(NexoraTheme.DefaultGlassOpacity);
            ApplyScaleToAll(NexoraTheme.DefaultWorkspaceScale);
            arEnvironment?.SetPlaneVisualization(NexoraTheme.DefaultShowPlanes);
            arEnvironment?.SetSnapToSurfaces(NexoraTheme.DefaultSnapToSurface);
            SyncAllWindowStates();
            UpdateTopStatusBadge();
        }

        private void BuildMinimalBrandingBar(Camera cam)
        {
            var topGo = new GameObject("TopBrandPill", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup), typeof(GraphicRaycaster));
            topGo.transform.SetParent(spatialHub, false);
            var canvas = topGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = cam;
            _topBrandGroup = topGo.GetComponent<CanvasGroup>();

            var rect = topGo.GetComponent<RectTransform>();
            rect.sizeDelta = new Vector2(820f, 64f);
            rect.localPosition = new Vector3(0f, 0.44f, 0.04f);
            rect.localRotation = Quaternion.Euler(-12f, 0f, 0f);
            rect.localScale = Vector3.one * 0.00095f;

            var bg = topGo.AddComponent<UnityEngine.UI.Image>();
            bg.sprite = _sprites.GlassPill;
            bg.type = UnityEngine.UI.Image.Type.Sliced;
            bg.color = NexoraTheme.GlassDockBase;

            var rim = WindowChromeFactory.CreateUIObject("Rim", topGo.transform);
            WindowChromeFactory.StretchFull(rim, Vector2.zero, Vector2.zero);
            var rimImg = rim.AddComponent<UnityEngine.UI.Image>();
            rimImg.sprite = _sprites.SpecularOutline;
            rimImg.type = UnityEngine.UI.Image.Type.Sliced;
            rimImg.color = NexoraTheme.GlassBorderSpec;
            rimImg.raycastTarget = false;

            var dotGo = WindowChromeFactory.CreateUIObject("StatusDot", topGo.transform);
            var dotRect = dotGo.GetComponent<RectTransform>();
            dotRect.anchorMin = new Vector2(0f, 0.5f);
            dotRect.anchorMax = new Vector2(0f, 0.5f);
            dotRect.pivot = new Vector2(0f, 0.5f);
            dotRect.anchoredPosition = new Vector2(22f, 0f);
            dotRect.sizeDelta = new Vector2(14f, 14f);
            _statusDot = dotGo.AddComponent<UnityEngine.UI.Image>();
            _statusDot.sprite = _sprites.Circle;
            _statusDot.color = NexoraTheme.AccentAmber;
            _statusDot.raycastTarget = false;

            var brandText = WindowChromeFactory.CreateTMP(
                "BrandTitle",
                topGo.transform,
                $"{NexoraTheme.BrandTitle}  <color=#8FB5E8>·</color>  <color=#B8D2FA>{NexoraTheme.BrandCredit}</color>",
                18,
                FontStyles.Bold,
                NexoraTheme.TextPrimary,
                TextAlignmentOptions.MidlineLeft);
            WindowChromeFactory.StretchFull(brandText.gameObject, new Vector2(46f, 0f), new Vector2(-190f, 0f));
            brandText.raycastTarget = false;

            _statusHeaderText = WindowChromeFactory.CreateTMP("ArStatusTag", topGo.transform, "6DoF Ready", 14, FontStyles.Bold, NexoraTheme.AccentCyan, TextAlignmentOptions.MidlineRight);
            WindowChromeFactory.StretchFull(_statusHeaderText.gameObject, new Vector2(400f, 0f), new Vector2(-24f, 0f));
            _statusHeaderText.raycastTarget = false;
        }

        private void BuildHudRestoreOverlay()
        {
            var overlay = new GameObject("HudRestoreOverlay", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
            overlay.transform.SetParent(transform, false);
            var canvas = overlay.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 50;

            var scaler = overlay.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            var btn = WindowChromeFactory.CreateGlassButton(overlay.transform, _sprites, _audio, "RestoreHudBtn", "Show NEXORA XR HUD", NexoraTheme.GlassDockBase, 18, ToggleHudVisibility);
            var btnRect = btn.GetComponent<RectTransform>();
            btnRect.anchorMin = new Vector2(0.5f, 0f);
            btnRect.anchorMax = new Vector2(0.5f, 0f);
            btnRect.pivot = new Vector2(0.5f, 0f);
            btnRect.anchoredPosition = new Vector2(0f, 24f);
            btnRect.sizeDelta = new Vector2(260f, 48f);

            overlay.SetActive(false);
            _hudRestoreOverlay = overlay;
        }

        private void RegisterWindow(SpatialWindow win, Camera cam)
        {
            win.SetWorldCamera(cam);
            win.SetSortingOrder(++_nextSortOrder);
            win.Focused += w => w.SetSortingOrder(++_nextSortOrder);
            win.StateChanged += (_, _) => SyncAllWindowStates();
            _windows[win.WindowId] = win;
        }

        private void SyncAllWindowStates()
        {
            foreach (var kvp in _windows)
            {
                _launcher?.SyncWindowState(kvp.Key, kvp.Value.State);
                _dock?.SyncWindowState(kvp.Key, kvp.Value.State);
            }
        }

        private void ApplyGlassOpacityToAll(float opacity)
        {
            foreach (var win in _windows.Values)
            {
                win.SetGlassOpacity(opacity);
            }
            _dock?.SetOpacity(opacity);
        }

        private void ApplyScaleToAll(float scale)
        {
            foreach (var win in _windows.Values)
            {
                win.SetWorkspaceScale(scale);
            }
        }

        private void UpdateTopStatusBadge()
        {
            if (arEnvironment == null || _statusHeaderText == null || _statusDot == null) return;
            bool tracked = arEnvironment.IsTracking;
            _statusDot.color = tracked ? NexoraTheme.AccentEmerald : (arEnvironment.IsUnsupportedFallback ? NexoraTheme.AccentAmber : NexoraTheme.AccentCyan);
            _statusHeaderText.text = tracked
                ? $"6DoF Locked ({arEnvironment.HorizontalPlaneCount + arEnvironment.VerticalPlaneCount} Planes)"
                : (Application.isEditor ? "Editor Spatial Preview" : arEnvironment.SessionState.ToString());
        }
    }
}
