using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;
using TMPro;
using Nexora.Apps;
using Nexora.Core;
using Nexora.Input;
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
        [SerializeField] private SpatialHandGestureRouter handRouter;
        [SerializeField] private ArCameraCpuFrameProvider cpuBridge;
        [SerializeField] private MediaPipeAndroidHandTracker handTracker;
        [SerializeField] private ExperimentalImmersiveVrController vrController;
        [SerializeField] private Transform spatialHub;
        [SerializeField] private List<VideoClip> bundledMediaClips = new List<VideoClip>();

        private readonly Dictionary<string, SpatialWindow> _windows = new Dictionary<string, SpatialWindow>();
        private static readonly string[] AppCycleOrder = { "media", "youtube", "browser", "gallery", "docs", "notes", "whiteboard", "models", "calc", "clock", "settings" };
        private int _appCycleIndex;
        private ProceduralGlassSprites _sprites;
        private NexoraAudioSynth _audio;
        private LauncherController _launcher;
        private CurvedDockController _dock;
        private DiagnosticsApp _diagnostics;
        private MediaPlayerApp _mediaApp;
        private YouTubeApp _youtubeApp;
        private SpatialVirtualKeyboard _keyboardApp;
        private GalleryApp _galleryApp;
        private DocumentReaderApp _docsApp;
        private NotesApp _notesApp;
        private WhiteboardApp _whiteboardApp;
        private ModelViewerApp _modelViewerApp;
        private CalculatorApp _calculatorApp;
        private ClockApp _clockApp;
        private SpatialBrowserApp _browserApp;
        private SettingsApp _settingsApp;
        private NexoraAutonomousAgent _autonomousAgent;
        private NexoraVoiceCommandController _voiceController;
        private bool _youtubeCinemaActive;
        private int _kbCycleIdx;

        private GameObject _hudRestoreOverlay;
        private CanvasGroup _startupOverlayGroup;
        private UnityEngine.UI.Image _startupProgressFill;
        private float _startupElapsed;
        private bool _startupDismissed;
        private Canvas _startupCanvas;
        private Canvas _topBrandCanvas;
        private CanvasGroup _topBrandGroup;
        private UnityEngine.UI.Image _statusDot;
        private TextMeshProUGUI _statusHeaderText;
        private TextMeshProUGUI _voiceBtnLabel;
        private UnityEngine.UI.Image _voiceBtnBg;
        private TextMeshProUGUI _modeBtnLabel;
        private UnityEngine.UI.Image _modeBtnBg;
        private GameObject _deskBackdropGo;
        private RawImage _deskCameraRaw;
        private AspectRatioFitter _deskAspectFitter;
        private bool _hudVisible = true;
        private bool _mediaCinemaActive;
        private int _nextSortOrder = 20;

        public Transform SpatialHubTransform => spatialHub;
        public bool IsStartupOverlayActive => _startupOverlayGroup != null && !_startupDismissed && _startupOverlayGroup.gameObject.activeSelf;

        private void Awake()
        {
            Application.targetFrameRate = NexoraTheme.DefaultTargetFps;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;

            _sprites = new ProceduralGlassSprites();
            _audio = gameObject.AddComponent<NexoraAudioSynth>();

            if (arEnvironment == null) arEnvironment = FindAnyObjectByType<NexoraAREnvironment>();
            if (gestureController == null) gestureController = FindAnyObjectByType<SpatialGestureController>();
            if (handRouter == null) handRouter = FindAnyObjectByType<SpatialHandGestureRouter>() ?? gameObject.AddComponent<SpatialHandGestureRouter>();
            if (cpuBridge == null) cpuBridge = FindAnyObjectByType<ArCameraCpuFrameProvider>() ?? gameObject.AddComponent<ArCameraCpuFrameProvider>();
            if (handTracker == null) handTracker = FindAnyObjectByType<MediaPipeAndroidHandTracker>() ?? gameObject.AddComponent<MediaPipeAndroidHandTracker>();
            if (vrController == null) vrController = FindAnyObjectByType<ExperimentalImmersiveVrController>() ?? gameObject.AddComponent<ExperimentalImmersiveVrController>();
            if (spatialHub == null)
            {
                var hubGo = new GameObject("SpatialWorkspaceHub");
                spatialHub = hubGo.transform;
            }

            handTracker.BindFrameProvider(cpuBridge);
            handRouter.RegisterProvider(handTracker);
            handRouter.BindFrameProvider(cpuBridge);
            handRouter.BindWorkspace(this);
            handRouter.BindHeadsetEngine(vrController);
            handRouter.BindSprites(_sprites);

            _autonomousAgent = GetComponent<NexoraAutonomousAgent>() ?? gameObject.AddComponent<NexoraAutonomousAgent>();
            _voiceController = GetComponent<NexoraVoiceCommandController>() ?? gameObject.AddComponent<NexoraVoiceCommandController>();
            _voiceController.Initialize(ExecuteVoiceCommand);
            _voiceController.StatusUpdated += OnVoiceStatusUpdated;

            BuildSpatialWorkspace();
        }

        private void Start()
        {
            if (arEnvironment != null)
            {
                arEnvironment.SetWorkspaceDistance(NexoraTheme.DefaultWorkspaceDistance);
                arEnvironment.SetPlaneVisualization(NexoraTheme.DefaultShowPlanes);
                arEnvironment.SetSnapToSurfaces(NexoraTheme.DefaultSnapToSurface);
                OnOperatingModeChanged(arEnvironment.ActiveOperatingMode);
            }
        }

        private void Update()
        {
            if (_startupOverlayGroup != null && !_startupDismissed)
            {
                _startupElapsed += Time.unscaledDeltaTime;
                float norm = Mathf.Clamp01(_startupElapsed / 0.85f);
                if (_startupProgressFill != null)
                {
                    var rt = _startupProgressFill.rectTransform;
                    rt.anchorMax = new Vector2(Mathf.SmoothStep(0.08f, 1f, norm), 1f);
                }
                if (_startupElapsed > 0.85f)
                {
                    float fade = 1f - Mathf.Clamp01((_startupElapsed - 0.85f) / 0.30f);
                    _startupOverlayGroup.alpha = fade;
                    if (fade <= 0.01f) SkipStartupOverlay();
                }
            }
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused)
            {
                _mediaApp?.SetPlaying(false);
                SaveCurrentWorkspaceLayout();
            }
            else
            {
                cpuBridge?.ResetBridgeState();
                arEnvironment?.OnAppResumed();
            }
        }

        public void SkipStartupOverlay()
        {
            _startupDismissed = true;
            if (_startupOverlayGroup != null)
            {
                _startupOverlayGroup.alpha = 0f;
                _startupOverlayGroup.gameObject.SetActive(false);
            }
        }

        private void OnEnable()
        {
            if (arEnvironment != null)
            {
                arEnvironment.StateUpdated += UpdateTopStatusBadge;
                arEnvironment.OperatingModeChanged += OnOperatingModeChanged;
            }
            if (cpuBridge != null)
            {
                cpuBridge.FrontCameraTextureChanged += OnFrontCameraTextureChanged;
            }
        }

        private void OnDisable()
        {
            if (arEnvironment != null)
            {
                arEnvironment.StateUpdated -= UpdateTopStatusBadge;
                arEnvironment.OperatingModeChanged -= OnOperatingModeChanged;
            }
            if (cpuBridge != null)
            {
                cpuBridge.FrontCameraTextureChanged -= OnFrontCameraTextureChanged;
            }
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

        public void SetSceneBindings(
            NexoraAREnvironment env,
            SpatialGestureController gestures,
            Transform hub,
            SpatialHandGestureRouter handGestureRouter = null,
            ArCameraCpuFrameProvider cameraCpuBridge = null,
            MediaPipeAndroidHandTracker mediaPipeTracker = null,
            ExperimentalImmersiveVrController experimentalVr = null)
        {
            arEnvironment = env;
            gestureController = gestures;
            spatialHub = hub;
            if (handGestureRouter != null) handRouter = handGestureRouter;
            if (cameraCpuBridge != null) cpuBridge = cameraCpuBridge;
            if (mediaPipeTracker != null) handTracker = mediaPipeTracker;
            if (experimentalVr != null) vrController = experimentalVr;
        }

        public void CycleActiveApplication(int direction)
        {
            if (AppCycleOrder.Length == 0) return;
            string prevId = AppCycleOrder[_appCycleIndex];
            if (prevId != "media" && _windows.TryGetValue(prevId, out var prevWin) && prevWin.IsOpen)
            {
                prevWin.MinimizeWindow();
            }
            int step = direction >= 0 ? 1 : -1;
            _appCycleIndex = (_appCycleIndex + step + AppCycleOrder.Length) % AppCycleOrder.Length;
            FocusOrOpenWindow(AppCycleOrder[_appCycleIndex]);
        }

        public int ArrangeSmartGrid()
        {
            int count = WorkspaceLayoutStore.ApplySmartGridArrangement(_windows.Values);
            SaveCurrentWorkspaceLayout();
            return count;
        }

        public void SaveCurrentWorkspaceLayout() => WorkspaceLayoutStore.SaveLayout(_windows.Values);

        public void ToggleExperimentalVrMode()
        {
            if (!_hudVisible) SetHudVisible(true);
            if (arEnvironment != null)
            {
                arEnvironment.SetOperatingMode(arEnvironment.IsHeadsetMode
                    ? NexoraOperatingMode.HandheldAr
                    : NexoraOperatingMode.HeadsetMixedReality);
            }
            else
            {
                vrController?.ToggleVrMode();
            }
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

        public void MinimizeFocusedOrTopWindow()
        {
            SpatialWindow top = null;
            int topSort = int.MinValue;
            foreach (var win in _windows.Values)
            {
                if (win == null || !win.IsOpen) continue;
                int s = win.GetComponent<Canvas>()?.sortingOrder ?? 0;
                if (s > topSort)
                {
                    topSort = s;
                    top = win;
                }
            }
            if (top != null) top.MinimizeWindow();
        }

        public void ToggleActiveMediaPlayPause()
        {
            if (_windows.TryGetValue("youtube", out var ytWin) && ytWin.IsOpen && _youtubeApp != null)
            {
                bool mediaAboveYt = _windows.TryGetValue("media", out var mWin) && mWin.IsOpen &&
                                    (mWin.GetComponent<Canvas>()?.sortingOrder ?? 0) > (ytWin.GetComponent<Canvas>()?.sortingOrder ?? 0);
                if (!mediaAboveYt)
                {
                    _youtubeApp.ToggleVideoPlayPause();
                    ytWin.FocusWindow();
                    return;
                }
            }
            if (_mediaApp != null)
            {
                _mediaApp.TogglePlayPause();
                FocusOrOpenWindow("media");
            }
        }

        public void OpenVirtualKeyboardFor(
            SpatialVirtualKeyboard.TargetReceiver mode,
            AndroidWebViewTextureBridge webBridge,
            TMP_InputField field,
            System.Action<string> onSubmit = null)
        {
            if (_keyboardApp == null) return;
            _keyboardApp.SetTarget(mode, webBridge, field, onSubmit);
            FocusOrOpenWindow("keyboard");
        }

        private void ToggleYouTubeCinemaMode()
        {
            _youtubeCinemaActive = !_youtubeCinemaActive;
            if (_windows.TryGetValue("youtube", out var ytWin))
            {
                ytWin.OpenWindow();
                ytWin.SetUserScaleDirect(_youtubeCinemaActive ? 1.38f : 1.0f);
            }
            vrController?.SetCinemaDimmed(_youtubeCinemaActive);
            if (_youtubeCinemaActive && _windows.TryGetValue("launcher", out var l) && l.IsOpen) l.MinimizeWindow();
        }

        public void ToggleDeskMode()
        {
            arEnvironment?.ToggleDeskMode();
        }

        public void CyclePrimaryOperatingMode()
        {
            if (arEnvironment == null) return;
            NexoraOperatingMode next = arEnvironment.ActiveOperatingMode switch
            {
                NexoraOperatingMode.HeadsetMixedReality => NexoraOperatingMode.ImmersiveVr,
                NexoraOperatingMode.ImmersiveVr => NexoraOperatingMode.HandheldAr,
                NexoraOperatingMode.HandheldAr => NexoraOperatingMode.DeskMode,
                _ => NexoraOperatingMode.HeadsetMixedReality
            };
            arEnvironment.SetOperatingMode(next);
        }

        public void ToggleDockVisibility()
        {
            _dock?.ToggleVisible();
        }

        private void RecenterWorkspaceToCurrentHead()
        {
            if (arEnvironment == null) return;
            if (vrController != null && vrController.IsVrActive && vrController.HeadPivotTransform != null)
            {
                arEnvironment.RecenterWorkspaceToHead(vrController.HeadPivotTransform);
            }
            else
            {
                arEnvironment.RecenterWorkspace();
            }
        }

        public void RecenterWorkspaceAndHead()
        {
            if (vrController != null && vrController.IsVrActive)
            {
                vrController.RecenterHeadOrientation();
            }
            else
            {
                arEnvironment?.RecenterWorkspace();
            }
        }

        private void UpdateAllCanvasCameras(Camera cam)
        {
            if (cam == null) return;
            if (_topBrandCanvas != null) _topBrandCanvas.worldCamera = cam;
            if (_startupCanvas != null) _startupCanvas.worldCamera = cam;
            _dock?.SetWorldCamera(cam);
            foreach (var win in _windows.Values)
            {
                win?.SetWorldCamera(cam);
            }
            gestureController?.SetTargetCamera(cam);
        }

        private void OnOperatingModeChanged(NexoraOperatingMode mode)
        {
            if (cpuBridge != null)
            {
                CameraAcquisitionSource src = mode switch
                {
                    NexoraOperatingMode.HeadsetMixedReality => CameraAcquisitionSource.HeadsetRearWebCam,
                    NexoraOperatingMode.ImmersiveVr => CameraAcquisitionSource.Disabled,
                    NexoraOperatingMode.DeskMode => CameraAcquisitionSource.DeskFrontWebCam,
                    _ => CameraAcquisitionSource.ArCoreRearCpu
                };
                cpuBridge.SetAcquisitionSource(src);
            }

            bool desk = mode == NexoraOperatingMode.DeskMode;
            if (_deskBackdropGo != null) _deskBackdropGo.SetActive(desk);
            if (!desk && _deskCameraRaw != null) _deskCameraRaw.texture = null;

            if (vrController != null)
            {
                if (mode == NexoraOperatingMode.HeadsetMixedReality)
                {
                    vrController.SetHeadsetMode(true, passthroughEnabled: true);
                }
                else if (mode == NexoraOperatingMode.ImmersiveVr)
                {
                    vrController.SetHeadsetMode(true, passthroughEnabled: false);
                }
                else if (vrController.IsVrActive)
                {
                    vrController.SetVrActive(false);
                }
            }

            RefreshModeButtonVisual();
            UpdateTopStatusBadge();
        }

        private void OnFrontCameraTextureChanged(WebCamTexture tex)
        {
            if (_deskCameraRaw == null) return;
            _deskCameraRaw.texture = tex;
            bool show = tex != null && arEnvironment != null && arEnvironment.IsDeskMode;
            _deskCameraRaw.enabled = show;
            if (show && tex.height > 0)
            {
                int rot = ((tex.videoRotationAngle % 360) + 360) % 360;
                _deskCameraRaw.rectTransform.localEulerAngles = new Vector3(0f, 0f, -rot);
                bool vertFlip = tex.videoVerticallyMirrored;
                // Natural selfie mirror horizontally in Desk Mode
                _deskCameraRaw.uvRect = vertFlip ? new Rect(1f, 1f, -1f, -1f) : new Rect(1f, 0f, -1f, 1f);
                if (_deskAspectFitter != null)
                {
                    float rawAspect = tex.width / (float)Mathf.Max(1, tex.height);
                    _deskAspectFitter.aspectRatio = (rot == 90 || rot == 270) ? (1f / Mathf.Max(0.2f, rawAspect)) : rawAspect;
                }
            }
        }

        private void RefreshModeButtonVisual()
        {
            NexoraOperatingMode mode = arEnvironment != null ? arEnvironment.ActiveOperatingMode : NexoraOperatingMode.HandheldAr;
            if (_modeBtnLabel != null)
            {
                _modeBtnLabel.text = mode switch
                {
                    NexoraOperatingMode.HeadsetMixedReality => "MR",
                    NexoraOperatingMode.ImmersiveVr => "VR",
                    NexoraOperatingMode.DeskMode => "Desk",
                    _ => "AR"
                };
            }
            if (_modeBtnBg != null)
            {
                _modeBtnBg.color = mode switch
                {
                    NexoraOperatingMode.HeadsetMixedReality => new Color(0.10f, 0.56f, 0.62f, 0.96f),
                    NexoraOperatingMode.ImmersiveVr => new Color(0.38f, 0.24f, 0.72f, 0.96f),
                    NexoraOperatingMode.DeskMode => new Color(0.22f, 0.44f, 0.72f, 0.96f),
                    _ => NexoraTheme.ButtonNormal
                };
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
            vrController?.SetCinemaDimmed(_mediaCinemaActive);

            if (_mediaCinemaActive)
            {
                if (_windows.TryGetValue("launcher", out var l) && l.IsOpen) l.MinimizeWindow();
                if (_windows.TryGetValue("diagnostics", out var d) && d.IsOpen) d.MinimizeWindow();
            }
            else
            {
                if (_windows.TryGetValue("launcher", out var l)) l.OpenWindow();
                mediaWin?.FocusWindow();
            }
        }

        public void ResetSpatialWorkspace()
        {
            _mediaCinemaActive = false;
            WorkspaceLayoutStore.DeleteSavedLayout();
            foreach (var win in _windows.Values)
            {
                win.ResetTransformToDefault();
            }
            RecenterWorkspaceAndHead();
        }

        private void BuildSpatialWorkspace()
        {
            Camera cam = arEnvironment != null ? arEnvironment.MainCamera : Camera.main;
            if (gestureController != null) gestureController.SetTargetCamera(cam);

            BuildMinimalBrandingBar(cam);
            BuildDeskCameraBackdrop(cam);
            BuildHudRestoreOverlay();
            BuildStartupOverlay(cam);

            // Helper computing inward arc facing relative to user camera ~1.45m in front of hub
            Quaternion ArcFacing(Vector3 localPos)
            {
                Vector3 dir = new Vector3(localPos.x, localPos.y * 0.15f, localPos.z + 1.45f);
                return Quaternion.LookRotation(dir.normalized, Vector3.up);
            }

            // 1. Large Central Floating Media Screen
            var mediaChrome = WindowChromeFactory.CreateWindow(
                spatialHub, _sprites, _audio, "media", "NEXORA Media Player",
                new Vector2(860f, 520f), 0.00084f,
                new Vector3(0f, 0.04f, 0.05f), ArcFacing(new Vector3(0f, 0.04f, 0.05f)),
                startOpen: true, allowClose: false);
            _mediaApp = mediaChrome.Window.gameObject.AddComponent<MediaPlayerApp>();
            _mediaApp.BuildUI(
                mediaChrome.ContentRoot,
                _sprites,
                _audio,
                bundledMediaClips,
                ToggleMediaCinemaMode,
                delta => mediaChrome.Window.AdjustDistance(delta),
                () =>
                {
                    if (arEnvironment != null && arEnvironment.ActiveOperatingMode == NexoraOperatingMode.HeadsetMixedReality)
                    {
                        vrController?.SetPassthroughEnabled(!vrController.IsPassthroughEnabled);
                    }
                    else
                    {
                        vrController?.CycleDomeMode();
                    }
                });
            RegisterWindow(mediaChrome.Window, cam);

            // 2. Left-Side Floating Application Launcher
            var launcherPos = new Vector3(-0.56f, 0.04f, -0.07f);
            var launcherChrome = WindowChromeFactory.CreateWindow(
                spatialHub, _sprites, _audio, "launcher", "App Launcher",
                new Vector2(360f, 520f), 0.00084f,
                launcherPos, ArcFacing(launcherPos),
                startOpen: true, allowClose: false);
            _launcher = launcherChrome.Window.gameObject.AddComponent<LauncherController>();
            _launcher.BuildUI(
                launcherChrome.ContentRoot,
                _sprites,
                _audio,
                new[]
                {
                    ("media", "Media Screen", "Curved player & local files", NexoraTheme.AccentCyan, (System.Action)(() => FocusOrOpenWindow("media"))),
                    ("youtube", "YouTube Spatial", "Search, stream & theater view", new Color(0.95f, 0.28f, 0.34f, 1f), (System.Action)(() => OpenOrToggleWindow("youtube"))),
                    ("browser", "Spatial Web", "Multi-tab stereo Chromium", new Color(0.32f, 0.72f, 0.98f, 1f), (System.Action)(() => OpenOrToggleWindow("browser"))),
                    ("keyboard", "Virtual Keyboard", "Air-pinch QWERTY keyboard", new Color(0.45f, 0.85f, 0.96f, 1f), (System.Action)(() => OpenOrToggleWindow("keyboard"))),
                    ("gallery", "Image Gallery", "Photos, snapshots & viewer", new Color(0.28f, 0.78f, 0.96f, 1f), (System.Action)(() => OpenOrToggleWindow("gallery"))),
                    ("docs", "PDF & Docs", "Local PDF & manuals reader", new Color(0.56f, 0.74f, 0.98f, 1f), (System.Action)(() => OpenOrToggleWindow("docs"))),
                    ("notes", "Notes", "Spatial text & local save", NexoraTheme.AccentEmerald, (System.Action)(() => OpenOrToggleWindow("notes"))),
                    ("whiteboard", "Whiteboard", "Spatial sketch & PNG save", new Color(0.38f, 0.88f, 0.72f, 1f), (System.Action)(() => OpenOrToggleWindow("whiteboard"))),
                    ("models", "3D Models", "Interactive 3D & AR spawn", new Color(0.66f, 0.56f, 0.98f, 1f), (System.Action)(() => OpenOrToggleWindow("models"))),
                    ("calc", "Calculator", "Scientific & tape math", NexoraTheme.AccentAmber, (System.Action)(() => OpenOrToggleWindow("calc"))),
                    ("clock", "Clock & Cal", "Clock, timer & calendar", NexoraTheme.AccentPurple, (System.Action)(() => OpenOrToggleWindow("clock"))),
                    ("settings", "Settings", "Distance, headset & hand prefs", NexoraTheme.TextPrimary, (System.Action)(() => OpenOrToggleWindow("settings"))),
                },
                () => arEnvironment?.DropAnchorAtScreenCenter(),
                RecenterWorkspaceAndHead,
                () =>
                {
                    bool next = !NexoraTheme.DefaultShowPlanes;
                    PlayerPrefs.SetInt(NexoraTheme.PrefShowPlanes, next ? 1 : 0);
                    PlayerPrefs.Save();
                    arEnvironment?.SetPlaneVisualization(next);
                },
                () => ArrangeSmartGrid(),
                ToggleExperimentalVrMode);
            RegisterWindow(launcherChrome.Window, cam);

            // 3. Right-Side Floating Developer Diagnostics Panel (hidden by default; available in Settings/Voice)
            var diagPos = new Vector3(0.62f, 0.05f, -0.10f);
            var diagChrome = WindowChromeFactory.CreateWindow(
                spatialHub, _sprites, _audio, "diagnostics", "Diagnostics",
                new Vector2(380f, 560f), 0.00095f,
                diagPos, ArcFacing(diagPos),
                startOpen: false, allowClose: true);
            _diagnostics = diagChrome.Window.gameObject.AddComponent<DiagnosticsApp>();
            _diagnostics.BuildUI(
                diagChrome.ContentRoot,
                _sprites,
                _audio,
                arEnvironment,
                () => arEnvironment?.RecoverTrackingSession(),
                ResetSpatialWorkspace,
                ToggleHudVisibility,
                handRouter,
                cpuBridge);
            RegisterWindow(diagChrome.Window, cam);

            // 4. Secondary Functional App Windows (Docked neatly, open on tap with spring animation)
            var galleryPos = new Vector3(-0.34f, 0.06f, -0.24f);
            var galleryChrome = WindowChromeFactory.CreateWindow(
                spatialHub, _sprites, _audio, "gallery", "NEXORA Gallery",
                new Vector2(620f, 465f), 0.00095f,
                galleryPos, ArcFacing(galleryPos),
                startOpen: false, allowClose: true);
            _galleryApp = galleryChrome.Window.gameObject.AddComponent<GalleryApp>();
            _galleryApp.BuildUI(galleryChrome.ContentRoot, _sprites, _audio);
            RegisterWindow(galleryChrome.Window, cam);

            var docsPos = new Vector3(0.34f, 0.06f, -0.24f);
            var docsChrome = WindowChromeFactory.CreateWindow(
                spatialHub, _sprites, _audio, "docs", "PDF & Document Reader",
                new Vector2(620f, 485f), 0.00095f,
                docsPos, ArcFacing(docsPos),
                startOpen: false, allowClose: true);
            _docsApp = docsChrome.Window.gameObject.AddComponent<DocumentReaderApp>();
            _docsApp.BuildUI(docsChrome.ContentRoot, _sprites, _audio);
            RegisterWindow(docsChrome.Window, cam);

            var notesPos = new Vector3(-0.30f, 0.08f, -0.24f);
            var notesChrome = WindowChromeFactory.CreateWindow(
                spatialHub, _sprites, _audio, "notes", "NEXORA Notes",
                new Vector2(650f, 440f), 0.00095f,
                notesPos, ArcFacing(notesPos),
                startOpen: false, allowClose: true);
            _notesApp = notesChrome.Window.gameObject.AddComponent<NotesApp>();
            _notesApp.BuildUI(
                notesChrome.ContentRoot,
                _sprites,
                _audio,
                field => OpenVirtualKeyboardFor(SpatialVirtualKeyboard.TargetReceiver.NotesBody, null, field));
            RegisterWindow(notesChrome.Window, cam);

            var boardPos = new Vector3(-0.26f, 0.06f, -0.24f);
            var boardChrome = WindowChromeFactory.CreateWindow(
                spatialHub, _sprites, _audio, "whiteboard", "Spatial Whiteboard",
                new Vector2(700f, 490f), 0.00095f,
                boardPos, ArcFacing(boardPos),
                startOpen: false, allowClose: true);
            _whiteboardApp = boardChrome.Window.gameObject.AddComponent<WhiteboardApp>();
            _whiteboardApp.BuildUI(boardChrome.ContentRoot, _sprites, _audio, () => _galleryApp?.ScanImages());
            RegisterWindow(boardChrome.Window, cam);

            var modelsPos = new Vector3(0.36f, 0.05f, -0.24f);
            var modelsChrome = WindowChromeFactory.CreateWindow(
                spatialHub, _sprites, _audio, "models", "Interactive 3D Viewer",
                new Vector2(580f, 465f), 0.00095f,
                modelsPos, ArcFacing(modelsPos),
                startOpen: false, allowClose: true);
            _modelViewerApp = modelsChrome.Window.gameObject.AddComponent<ModelViewerApp>();
            _modelViewerApp.BuildUI(modelsChrome.ContentRoot, _sprites, _audio, spatialHub);
            RegisterWindow(modelsChrome.Window, cam);

            var calcPos = new Vector3(0.28f, 0.06f, -0.24f);
            var calcChrome = WindowChromeFactory.CreateWindow(
                spatialHub, _sprites, _audio, "calc", "Calculator",
                new Vector2(420f, 550f), 0.00095f,
                calcPos, ArcFacing(calcPos),
                startOpen: false, allowClose: true);
            _calculatorApp = calcChrome.Window.gameObject.AddComponent<CalculatorApp>();
            _calculatorApp.BuildUI(calcChrome.ContentRoot, _sprites, _audio);
            RegisterWindow(calcChrome.Window, cam);

            var clockPos = new Vector3(-0.31f, 0.04f, -0.23f);
            var clockChrome = WindowChromeFactory.CreateWindow(
                spatialHub, _sprites, _audio, "clock", "Clock & Calendar",
                new Vector2(560f, 490f), 0.00095f,
                clockPos, ArcFacing(clockPos),
                startOpen: false, allowClose: true);
            _clockApp = clockChrome.Window.gameObject.AddComponent<ClockApp>();
            _clockApp.BuildUI(clockChrome.ContentRoot, _sprites, _audio);
            RegisterWindow(clockChrome.Window, cam);

            var browserPos = new Vector3(0.06f, 0.05f, -0.22f);
            var browserChrome = WindowChromeFactory.CreateWindow(
                spatialHub, _sprites, _audio, "browser", "Spatial Browser",
                new Vector2(900f, 580f), 0.00084f,
                browserPos, ArcFacing(browserPos),
                startOpen: false, allowClose: true);
            _browserApp = browserChrome.Window.gameObject.AddComponent<SpatialBrowserApp>();
            _browserApp.BuildUI(
                browserChrome.ContentRoot,
                _sprites,
                _audio,
                () => browserChrome.Window.ToggleMaximize(),
                (field, onSub) => OpenVirtualKeyboardFor(SpatialVirtualKeyboard.TargetReceiver.BrowserUrl, _browserApp?.ActiveBridge, field, onSub),
                () => OpenVirtualKeyboardFor(SpatialVirtualKeyboard.TargetReceiver.WebPageInput, _browserApp?.ActiveBridge, null));
            browserChrome.Window.StateChanged += (_, st) =>
            {
                if (st == SpatialWindowState.Open) _browserApp?.EnsureActiveTabLoaded();
            };
            RegisterWindow(browserChrome.Window, cam);

            var ytPos = new Vector3(0.02f, 0.06f, -0.20f);
            var ytChrome = WindowChromeFactory.CreateWindow(
                spatialHub, _sprites, _audio, "youtube", "NEXORA YouTube",
                new Vector2(920f, 590f), 0.00084f,
                ytPos, ArcFacing(ytPos),
                startOpen: false, allowClose: true);
            _youtubeApp = ytChrome.Window.gameObject.AddComponent<YouTubeApp>();
            _youtubeApp.BuildUI(
                ytChrome.ContentRoot,
                _sprites,
                _audio,
                ToggleYouTubeCinemaMode,
                (field, onSub) => OpenVirtualKeyboardFor(
                    field != null ? SpatialVirtualKeyboard.TargetReceiver.YouTubeSearch : SpatialVirtualKeyboard.TargetReceiver.WebPageInput,
                    _youtubeApp?.WebBridge,
                    field,
                    onSub));
            ytChrome.Window.StateChanged += (_, st) =>
            {
                if (st == SpatialWindowState.Open) _youtubeApp?.EnsureWebReady();
            };
            RegisterWindow(ytChrome.Window, cam);

            var kbPos = new Vector3(0f, -0.26f, -0.24f);
            var kbRot = Quaternion.Euler(-22f, 0f, 0f);
            var kbChrome = WindowChromeFactory.CreateWindow(
                spatialHub, _sprites, _audio, "keyboard", "Virtual Keyboard",
                new Vector2(820f, 320f), 0.00082f,
                kbPos, kbRot,
                startOpen: false, allowClose: true);
            _keyboardApp = kbChrome.Window.gameObject.AddComponent<SpatialVirtualKeyboard>();
            _keyboardApp.BuildUI(kbChrome.ContentRoot, _sprites, _audio, () =>
            {
                _kbCycleIdx = (_kbCycleIdx + 1) % 4;
                return _kbCycleIdx switch
                {
                    1 => (SpatialVirtualKeyboard.TargetReceiver.YouTubeSearch, _youtubeApp?.WebBridge, _youtubeApp?.SearchInputField, (System.Action<string>)(q => _youtubeApp?.SearchYouTube(q))),
                    2 => (SpatialVirtualKeyboard.TargetReceiver.WebPageInput, (_windows.TryGetValue("youtube", out var yw) && yw.IsOpen && _youtubeApp?.WebBridge != null) ? _youtubeApp.WebBridge : _browserApp?.ActiveBridge, null, null),
                    3 => (SpatialVirtualKeyboard.TargetReceiver.NotesBody, null, _notesApp?.BodyInputField, null),
                    _ => (SpatialVirtualKeyboard.TargetReceiver.BrowserUrl, _browserApp?.ActiveBridge, _browserApp?.UrlInputField, (System.Action<string>)(u => _browserApp?.Navigate(u)))
                };
            });
            _keyboardApp.SetTarget(SpatialVirtualKeyboard.TargetReceiver.BrowserUrl, _browserApp?.ActiveBridge, _browserApp?.UrlInputField, u => _browserApp?.Navigate(u));
            RegisterWindow(kbChrome.Window, cam);

            var setPos = new Vector3(0.31f, 0.04f, -0.23f);
            var setChrome = WindowChromeFactory.CreateWindow(
                spatialHub, _sprites, _audio, "settings", "NEXORA XR Settings",
                new Vector2(560f, 450f), 0.00095f,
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
                RecenterWorkspaceAndHead,
                ResetSpatialWorkspace,
                dist => arEnvironment?.SetWorkspaceDistance(dist),
                curve => _mediaApp?.SetCurvature(curve),
                () => ArrangeSmartGrid(),
                SaveCurrentWorkspaceLayout,
                ToggleExperimentalVrMode,
                handRouter,
                tier => _autonomousAgent?.ApplyGraphicsTier(tier),
                ClearAllLocalUserData,
                () => FocusOrOpenWindow("diagnostics"),
                vrController);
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
                    ("youtube", "YouTube", new Color(0.95f, 0.28f, 0.34f, 1f), (System.Action)(() => OpenOrToggleWindow("youtube"))),
                    ("browser", "Web", new Color(0.32f, 0.72f, 0.98f, 1f), (System.Action)(() => OpenOrToggleWindow("browser"))),
                    ("keyboard", "Keys", new Color(0.45f, 0.85f, 0.96f, 1f), (System.Action)(() => OpenOrToggleWindow("keyboard"))),
                    ("gallery", "Gallery", new Color(0.28f, 0.78f, 0.96f, 1f), (System.Action)(() => OpenOrToggleWindow("gallery"))),
                    ("docs", "Docs", new Color(0.56f, 0.74f, 0.98f, 1f), (System.Action)(() => OpenOrToggleWindow("docs"))),
                    ("notes", "Notes", NexoraTheme.AccentEmerald, (System.Action)(() => OpenOrToggleWindow("notes"))),
                    ("whiteboard", "Board", new Color(0.38f, 0.88f, 0.72f, 1f), (System.Action)(() => OpenOrToggleWindow("whiteboard"))),
                    ("models", "3D", new Color(0.66f, 0.56f, 0.98f, 1f), (System.Action)(() => OpenOrToggleWindow("models"))),
                    ("calc", "Calc", NexoraTheme.AccentAmber, (System.Action)(() => OpenOrToggleWindow("calc"))),
                    ("clock", "Clock", NexoraTheme.AccentPurple, (System.Action)(() => OpenOrToggleWindow("clock"))),
                    ("settings", "Settings", NexoraTheme.TextPrimary, (System.Action)(() => OpenOrToggleWindow("settings"))),
                    ("recenter", "Recenter", NexoraTheme.AccentCyan, (System.Action)RecenterWorkspaceAndHead),
                    ("hud", "Hide UI", NexoraTheme.TextSecondary, (System.Action)ToggleHudVisibility),
                });

            vrController?.Configure(
                cam,
                spatialHub,
                _mediaApp?.OutputTexture,
                _sprites,
                _audio,
                () =>
                {
                    if (arEnvironment != null && arEnvironment.IsHeadsetMode)
                    {
                        arEnvironment.SetOperatingMode(NexoraOperatingMode.HandheldAr);
                    }
                },
                cpuBridge,
                UpdateAllCanvasCameras,
                RecenterWorkspaceToCurrentHead);
            _autonomousAgent?.Initialize(arEnvironment, this, cpuBridge, _windows.Values);
            if (_autonomousAgent != null)
            {
                _autonomousAgent.HintChanged += (msg, _) =>
                {
                    if (_statusHeaderText != null && Application.isEditor == false && !arEnvironment.IsTracking)
                    {
                        _statusHeaderText.text = msg;
                    }
                };
            }
            ApplyGlassOpacityToAll(NexoraTheme.DefaultGlassOpacity);
            ApplyScaleToAll(NexoraTheme.DefaultWorkspaceScale);
            WorkspaceLayoutStore.TryLoadAndApply(_windows);
            if (_windows.TryGetValue("diagnostics", out var diagWin) && PlayerPrefs.GetInt("nexora.diag_migrated", 0) == 0)
            {
                PlayerPrefs.SetInt("nexora.diag_migrated", 1);
                PlayerPrefs.Save();
                diagWin.CloseWindow();
            }
            RefreshModeButtonVisual();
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
            _topBrandCanvas = canvas;
            _topBrandGroup = topGo.GetComponent<CanvasGroup>();

            var rect = topGo.GetComponent<RectTransform>();
            rect.sizeDelta = new Vector2(980f, 62f);
            rect.localPosition = new Vector3(0f, 0.39f, 0.03f);
            rect.localRotation = Quaternion.Euler(-11f, 0f, 0f);
            rect.localScale = Vector3.one * 0.00086f;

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
                17,
                FontStyles.Bold,
                NexoraTheme.TextPrimary,
                TextAlignmentOptions.MidlineLeft);
            WindowChromeFactory.StretchFull(brandText.gameObject, new Vector2(46f, 0f), new Vector2(-460f, 0f));
            brandText.enableAutoSizing = true;
            brandText.fontSizeMin = 12f;
            brandText.fontSizeMax = 17f;
            brandText.raycastTarget = false;

            _statusHeaderText = WindowChromeFactory.CreateTMP("ArStatusTag", topGo.transform, "6DoF Ready", 13, FontStyles.Bold, NexoraTheme.AccentCyan, TextAlignmentOptions.MidlineRight);
            WindowChromeFactory.StretchFull(_statusHeaderText.gameObject, new Vector2(525f, 0f), new Vector2(-188f, 0f));
            _statusHeaderText.enableAutoSizing = true;
            _statusHeaderText.fontSizeMin = 10f;
            _statusHeaderText.fontSizeMax = 13f;
            _statusHeaderText.raycastTarget = false;

            var modeBtn = WindowChromeFactory.CreateGlassButton(topGo.transform, _sprites, _audio, "OpModeBtn", "MR", NexoraTheme.ButtonNormal, 13, CyclePrimaryOperatingMode);
            var modeRt = modeBtn.GetComponent<RectTransform>();
            modeRt.anchorMin = new Vector2(1f, 0.5f); modeRt.anchorMax = new Vector2(1f, 0.5f); modeRt.pivot = new Vector2(1f, 0.5f);
            modeRt.anchoredPosition = new Vector2(-100f, 0f); modeRt.sizeDelta = new Vector2(74f, 36f);
            _modeBtnBg = modeBtn.GetComponent<UnityEngine.UI.Image>();
            _modeBtnLabel = modeBtn.GetComponentInChildren<TextMeshProUGUI>();

            var micBtn = WindowChromeFactory.CreateGlassButton(topGo.transform, _sprites, _audio, "VoiceMicBtn", "Mic", NexoraTheme.ButtonNormal, 13, () => _voiceController?.ToggleListening());
            var micRt = micBtn.GetComponent<RectTransform>();
            micRt.anchorMin = new Vector2(1f, 0.5f); micRt.anchorMax = new Vector2(1f, 0.5f); micRt.pivot = new Vector2(1f, 0.5f);
            micRt.anchoredPosition = new Vector2(-18f, 0f); micRt.sizeDelta = new Vector2(74f, 36f);
            _voiceBtnBg = micBtn.GetComponent<UnityEngine.UI.Image>();
            _voiceBtnLabel = micBtn.GetComponentInChildren<TextMeshProUGUI>();
        }

        private void BuildDeskCameraBackdrop(Camera cam)
        {
            _deskBackdropGo = new GameObject("DeskModeCameraBackdrop", typeof(RectTransform), typeof(Canvas));
            _deskBackdropGo.transform.SetParent(transform, false);
            var canvas = _deskBackdropGo.GetComponent<Canvas>();
            canvas.renderMode = cam != null ? RenderMode.ScreenSpaceCamera : RenderMode.ScreenSpaceOverlay;
            if (cam != null)
            {
                canvas.worldCamera = cam;
                canvas.planeDistance = 7.5f;
            }
            canvas.sortingOrder = -50;

            var rawGo = WindowChromeFactory.CreateUIObject("FrontCamFeed", _deskBackdropGo.transform);
            WindowChromeFactory.StretchFull(rawGo, Vector2.zero, Vector2.zero);
            _deskCameraRaw = rawGo.AddComponent<RawImage>();
            // Subtle dim tint preserves crisp legibility of floating spatial windows over Desk Mode self-view
            _deskCameraRaw.color = new Color(0.32f, 0.36f, 0.48f, 0.68f);
            _deskCameraRaw.raycastTarget = false;
            _deskCameraRaw.enabled = false;
            _deskAspectFitter = rawGo.AddComponent<AspectRatioFitter>();
            _deskAspectFitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;

            _deskBackdropGo.SetActive(arEnvironment != null && arEnvironment.IsDeskMode);
        }

        private void OnVoiceStatusUpdated(string state, string detail)
        {
            bool listening = state == "LISTENING" || state == "SPEAKING";
            if (_voiceBtnBg != null) _voiceBtnBg.color = listening ? new Color(0.14f, 0.62f, 0.44f, 0.96f) : NexoraTheme.ButtonNormal;
            if (_voiceBtnLabel != null) _voiceBtnLabel.text = listening ? "Live" : "Mic";
            if (_statusHeaderText != null && !string.IsNullOrEmpty(detail))
            {
                _statusHeaderText.text = detail;
            }
        }

        public bool ExecuteVoiceCommand(string cmd)
        {
            switch (cmd)
            {
                case "open_notes": FocusOrOpenWindow("notes"); return true;
                case "open_media": FocusOrOpenWindow("media"); return true;
                case "open_calc": FocusOrOpenWindow("calc"); return true;
                case "open_whiteboard": FocusOrOpenWindow("whiteboard"); return true;
                case "open_gallery": FocusOrOpenWindow("gallery"); return true;
                case "open_docs": FocusOrOpenWindow("docs"); return true;
                case "open_models": FocusOrOpenWindow("models"); return true;
                case "open_clock": FocusOrOpenWindow("clock"); return true;
                case "open_youtube": FocusOrOpenWindow("youtube"); return true;
                case "open_keyboard": FocusOrOpenWindow("keyboard"); return true;
                case "open_browser": FocusOrOpenWindow("browser"); return true;
                case "open_settings": FocusOrOpenWindow("settings"); return true;
                case "open_diagnostics": FocusOrOpenWindow("diagnostics"); return true;
                case "close_window":
                    foreach (var kv in _windows)
                    {
                        if (kv.Key != "media" && kv.Key != "launcher" && kv.Key != "diagnostics" && kv.Value.IsOpen)
                        {
                            kv.Value.CloseWindow();
                            return true;
                        }
                    }
                    return true;
                case "increase_screen":
                    if (_windows.TryGetValue("media", out var mUp)) mUp.StepScale(0.18f);
                    return true;
                case "decrease_screen":
                    if (_windows.TryGetValue("media", out var mDn)) mDn.StepScale(-0.18f);
                    return true;
                case "recenter": RecenterWorkspaceAndHead(); return true;
                case "arrange": ArrangeSmartGrid(); return true;
                case "play_video": _mediaApp?.SetPlaying(true); return true;
                case "pause_video": _mediaApp?.SetPlaying(false); return true;
                case "hide_hud": SetHudVisible(false); return true;
                case "show_hud": SetHudVisible(true); return true;
                case "headset_mode": arEnvironment?.SetOperatingMode(NexoraOperatingMode.HeadsetMixedReality); return true;
                case "vr_mode": arEnvironment?.SetOperatingMode(NexoraOperatingMode.ImmersiveVr); return true;
                case "desk_mode": arEnvironment?.SetOperatingMode(NexoraOperatingMode.DeskMode); return true;
                case "ar_mode": arEnvironment?.SetOperatingMode(NexoraOperatingMode.HandheldAr); return true;
                default: return false;
            }
        }

        public void ClearAllLocalUserData()
        {
            WorkspaceLayoutStore.DeleteSavedLayout();
            string[] files = { "nexora_notes.json", "nexora_events.json", "nexora_workspace_layout.json" };
            foreach (string fn in files)
            {
                try
                {
                    string p = System.IO.Path.Combine(Application.persistentDataPath, fn);
                    if (System.IO.File.Exists(p)) System.IO.File.Delete(p);
                }
                catch { }
            }
            PlayerPrefs.DeleteAll();
            PlayerPrefs.Save();
            ResetSpatialWorkspace();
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

        private void BuildStartupOverlay(Camera cam)
        {
            var splash = new GameObject("NexoraStartupOverlay", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup), typeof(GraphicRaycaster));
            splash.transform.SetParent(spatialHub, false);
            var canvas = splash.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = cam;
            canvas.overrideSorting = true;
            canvas.sortingOrder = 100;
            _startupCanvas = canvas;

            var sRt = splash.GetComponent<RectTransform>();
            sRt.sizeDelta = new Vector2(560f, 160f);
            sRt.localPosition = new Vector3(0f, 0.05f, -0.35f);
            sRt.localRotation = Quaternion.identity;
            sRt.localScale = Vector3.one * 0.00105f;

            _startupOverlayGroup = splash.GetComponent<CanvasGroup>();
            _startupOverlayGroup.blocksRaycasts = false;

            var card = WindowChromeFactory.CreateUIObject("StartupPill", splash.transform);
            var cRt = card.GetComponent<RectTransform>();
            cRt.anchorMin = new Vector2(0.5f, 0.5f);
            cRt.anchorMax = new Vector2(0.5f, 0.5f);
            cRt.pivot = new Vector2(0.5f, 0.5f);
            cRt.sizeDelta = new Vector2(540f, 148f);

            var bg = card.AddComponent<UnityEngine.UI.Image>();
            bg.sprite = _sprites.GlassPanel;
            bg.type = UnityEngine.UI.Image.Type.Sliced;
            bg.color = new Color(0.04f, 0.06f, 0.13f, 0.94f);

            var rim = WindowChromeFactory.CreateUIObject("Rim", card.transform);
            WindowChromeFactory.StretchFull(rim, Vector2.zero, Vector2.zero);
            var rimImg = rim.AddComponent<UnityEngine.UI.Image>();
            rimImg.sprite = _sprites.SpecularOutline;
            rimImg.type = UnityEngine.UI.Image.Type.Sliced;
            rimImg.color = NexoraTheme.AccentCyan;
            rimImg.raycastTarget = false;

            var title = WindowChromeFactory.CreateTMP("BootTitle", card.transform, NexoraTheme.BrandTitle, 32, FontStyles.Bold, NexoraTheme.TextPrimary, TextAlignmentOptions.Center);
            title.rectTransform.anchorMin = new Vector2(0f, 0.54f); title.rectTransform.anchorMax = new Vector2(1f, 0.92f);
            title.rectTransform.offsetMin = Vector2.zero; title.rectTransform.offsetMax = Vector2.zero;

            var credit = WindowChromeFactory.CreateTMP("BootCredit", card.transform, NexoraTheme.BrandCredit, 16, FontStyles.Normal, NexoraTheme.AccentCyan, TextAlignmentOptions.Center);
            credit.rectTransform.anchorMin = new Vector2(0f, 0.30f); credit.rectTransform.anchorMax = new Vector2(1f, 0.56f);
            credit.rectTransform.offsetMin = Vector2.zero; credit.rectTransform.offsetMax = Vector2.zero;

            var track = WindowChromeFactory.CreateUIObject("ProgressTrack", card.transform);
            var tRt = track.GetComponent<RectTransform>();
            tRt.anchorMin = new Vector2(0.14f, 0.14f); tRt.anchorMax = new Vector2(0.86f, 0.21f);
            tRt.offsetMin = Vector2.zero; tRt.offsetMax = Vector2.zero;
            var tImg = track.AddComponent<UnityEngine.UI.Image>();
            tImg.sprite = _sprites.GlassPill; tImg.type = UnityEngine.UI.Image.Type.Sliced;
            tImg.color = new Color(0.14f, 0.22f, 0.36f, 0.85f);

            var fill = WindowChromeFactory.CreateUIObject("ProgressFill", track.transform);
            var fRt = fill.GetComponent<RectTransform>();
            fRt.anchorMin = Vector2.zero; fRt.anchorMax = new Vector2(0.08f, 1f);
            fRt.offsetMin = Vector2.zero; fRt.offsetMax = Vector2.zero;
            _startupProgressFill = fill.AddComponent<UnityEngine.UI.Image>();
            _startupProgressFill.sprite = _sprites.GlassPill; _startupProgressFill.type = UnityEngine.UI.Image.Type.Sliced;
            _startupProgressFill.color = NexoraTheme.AccentCyan;
        }

        private void RegisterWindow(SpatialWindow win, Camera cam)
        {
            win.SetWorldCamera(cam);
            win.SetSortingOrder(++_nextSortOrder);
            win.Focused += w => w.SetSortingOrder(++_nextSortOrder);
            win.StateChanged += (_, _) => SyncAllWindowStates();
            win.DragEnded += w =>
            {
                if (!WorkspaceLayoutStore.TrySnapWindowPose(w, _windows.Values))
                {
                    _autonomousAgent?.ResolveOpenWindowOverlaps();
                }
                SaveCurrentWorkspaceLayout();
            };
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
            if (arEnvironment.ActiveOperatingMode == NexoraOperatingMode.HeadsetMixedReality)
            {
                _statusDot.color = NexoraTheme.AccentEmerald;
                _statusHeaderText.text = "Headset MR · Stereo + Gyro";
                return;
            }
            if (arEnvironment.ActiveOperatingMode == NexoraOperatingMode.ImmersiveVr)
            {
                _statusDot.color = NexoraTheme.AccentPurple;
                _statusHeaderText.text = "Immersive VR 360 · Stereo";
                return;
            }
            if (arEnvironment.IsDeskMode)
            {
                _statusDot.color = NexoraTheme.AccentCyan;
                _statusHeaderText.text = "Desk Mode (Front Cam)";
                return;
            }
            bool tracked = arEnvironment.IsTracking;
            _statusDot.color = tracked ? NexoraTheme.AccentEmerald : (arEnvironment.IsUnsupportedFallback ? NexoraTheme.AccentAmber : NexoraTheme.AccentCyan);
            _statusHeaderText.text = tracked
                ? $"6DoF Locked ({arEnvironment.HorizontalPlaneCount + arEnvironment.VerticalPlaneCount} Planes)"
                : (Application.isEditor ? "Editor Spatial Preview" : arEnvironment.SessionState.ToString());
        }
    }
}
