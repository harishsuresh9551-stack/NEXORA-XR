using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;
using TMPro;
using Nexora.Core;
using Nexora.Spatial;
using Nexora.UI;

namespace Nexora.Apps
{
    /// <summary>
    /// Large central floating media screen powered by Unity VideoPlayer + RenderTexture.
    /// Supports bundled showcase clips plus discovering real local MP4/WEBM/MOV files on Android & Desktop.
    /// </summary>
    public sealed class MediaPlayerApp : MonoBehaviour
    {
        private readonly List<VideoClip> _bundledClips = new List<VideoClip>();
        private readonly List<(string title, string pathOrUrl, VideoClip clip)> _playlist = new List<(string, string, VideoClip)>();
        private readonly float[] _speeds = { 0.5f, 1.0f, 1.5f, 2.0f };

        private VideoPlayer _videoPlayer;
        private AudioSource _audioSource;
        private RenderTexture _renderTexture;
        private RawImage _videoSurface;
        private TextMeshProUGUI _trackTitleText;
        private TextMeshProUGUI _timeText;
        private TextMeshProUGUI _playBtnLabel;
        private TextMeshProUGUI _speedBtnLabel;
        private TextMeshProUGUI _muteBtnLabel;
        private TextMeshProUGUI _sourceInfoText;
        private TextMeshProUGUI _cinemaBtnLabel;
        private Slider _scrubber;
        private Slider _volumeSlider;
        private Action _onToggleCinema;
        private Action<float> _onAdjustDistance;
        private Action _onToggleTheaterBackdrop;
        private TextMeshProUGUI _curveBtnLabel;
        private bool _isCinema;
        private bool _isCurved = true;

        private ProceduralGlassSprites _sprites;
        private NexoraAudioSynth _audio;
        private GameObject _playlistDrawer;
        private Transform _playlistListContent;
        private TextMeshProUGUI _filesBtnLabel;
        private bool _drawerOpen;

        private int _currentIndex;
        private int _speedIndex = 1;
        private bool _isMuted;
        private bool _isScrubbing;
        private bool _isPrepared;
        private bool _fallbackPlaying;
        private float _fallbackElapsed;
        private Texture2D _fallbackTex;
        private Color32[] _fallbackBuffer;

        public bool HasLoadedClips => _playlist.Count > 0;
        public string ActiveTrackName => _playlist.Count > 0 ? _playlist[_currentIndex].title : "None";
        public bool IsCinemaActive => _isCinema;
        public bool IsCurvedGeometry => _isCurved;
        public Texture OutputTexture => _videoSurface != null ? _videoSurface.texture : _renderTexture;

        public void ToggleCurveGeometry()
        {
            _isCurved = !_isCurved;
            SetCurvature(_isCurved ? 1.0f : 0.0f);
            if (_curveBtnLabel != null) _curveBtnLabel.text = _isCurved ? "Curved" : "Flat";
        }

        public void SetCurvature(float multiplier)
        {
            _isCurved = multiplier > 0.05f;
            if (_curveBtnLabel != null) _curveBtnLabel.text = _isCurved ? "Curved" : "Flat";
            foreach (var curve in GetComponentsInChildren<CurvedPanelEffect>(true))
            {
                curve.SetCurvatureMultiplier(multiplier);
            }
        }

        public void SetBundledClips(IEnumerable<VideoClip> clips)
        {
            _bundledClips.Clear();
            if (clips != null)
            {
                foreach (var c in clips)
                {
                    if (c != null) _bundledClips.Add(c);
                }
            }
            RebuildPlaylist();
        }

        public void BuildUI(
            RectTransform contentRoot,
            ProceduralGlassSprites sprites,
            NexoraAudioSynth audio,
            IEnumerable<VideoClip> initialClips,
            Action onToggleCinema = null,
            Action<float> onAdjustDistance = null,
            Action onToggleTheaterBackdrop = null)
        {
            _onToggleCinema = onToggleCinema;
            _onAdjustDistance = onAdjustDistance;
            _onToggleTheaterBackdrop = onToggleTheaterBackdrop;
            _sprites = sprites;
            _audio = audio;
            _renderTexture = new RenderTexture(1280, 720, 0, RenderTextureFormat.ARGB32)
            {
                name = "NexoraMediaRT",
                useMipMap = false
            };
            _renderTexture.Create();

            _audioSource = gameObject.AddComponent<AudioSource>();
            _audioSource.playOnAwake = false;

            _videoPlayer = gameObject.AddComponent<VideoPlayer>();
            _videoPlayer.playOnAwake = false;
            _videoPlayer.renderMode = VideoRenderMode.RenderTexture;
            _videoPlayer.targetTexture = _renderTexture;
            _videoPlayer.isLooping = true;
            _videoPlayer.audioOutputMode = VideoAudioOutputMode.AudioSource;
            _videoPlayer.SetTargetAudioSource(0, _audioSource);
            _videoPlayer.prepareCompleted += OnVideoPrepared;
            _videoPlayer.errorReceived += OnVideoError;

            // Video Viewport Container
            var screenCard = WindowChromeFactory.CreateUIObject("VideoViewport", contentRoot);
            var screenRect = screenCard.GetComponent<RectTransform>();
            screenRect.anchorMin = new Vector2(0f, 0f);
            screenRect.anchorMax = new Vector2(1f, 1f);
            screenRect.offsetMin = new Vector2(4f, 120f);
            screenRect.offsetMax = new Vector2(-4f, -4f);

            var cardBg = screenCard.AddComponent<UnityEngine.UI.Image>();
            cardBg.sprite = sprites.GlassPanel;
            cardBg.type = UnityEngine.UI.Image.Type.Sliced;
            cardBg.color = new Color(0.02f, 0.03f, 0.07f, 0.94f);
            cardBg.raycastTarget = false;
            screenCard.AddComponent<CurvedPanelEffect>();

            var rawGo = WindowChromeFactory.CreateUIObject("VideoRawImage", screenCard.transform);
            WindowChromeFactory.StretchFull(rawGo, new Vector2(6f, 6f), new Vector2(-6f, -6f));
            _videoSurface = rawGo.AddComponent<RawImage>();
            _videoSurface.texture = _renderTexture;
            _videoSurface.color = Color.white;
            _videoSurface.raycastTarget = false;
            rawGo.AddComponent<CurvedPanelEffect>();

            // Top overlay track info pill inside screen
            var overlayGo = WindowChromeFactory.CreateUIObject("TrackOverlay", screenCard.transform);
            var overlayRect = overlayGo.GetComponent<RectTransform>();
            overlayRect.anchorMin = new Vector2(0f, 1f);
            overlayRect.anchorMax = new Vector2(1f, 1f);
            overlayRect.pivot = new Vector2(0.5f, 1f);
            overlayRect.offsetMin = new Vector2(12f, -48f);
            overlayRect.offsetMax = new Vector2(-12f, -10f);
            var overlayBg = overlayGo.AddComponent<UnityEngine.UI.Image>();
            overlayBg.sprite = sprites.GlassPill;
            overlayBg.type = UnityEngine.UI.Image.Type.Sliced;
            overlayBg.color = new Color(0.04f, 0.07f, 0.14f, 0.78f);
            overlayBg.raycastTarget = false;

            _trackTitleText = WindowChromeFactory.CreateTMP("TrackTitle", overlayGo.transform, "Ready to Play", 16, FontStyles.Bold, NexoraTheme.TextPrimary, TextAlignmentOptions.MidlineLeft);
            var ttRect = _trackTitleText.rectTransform;
            ttRect.anchorMin = Vector2.zero;
            ttRect.anchorMax = Vector2.one;
            ttRect.offsetMin = new Vector2(16f, 0f);
            ttRect.offsetMax = new Vector2(-280f, 0f);
            _trackTitleText.raycastTarget = false;

            _sourceInfoText = WindowChromeFactory.CreateTMP("SourceInfo", overlayGo.transform, "Local Storage", 13, FontStyles.Normal, NexoraTheme.AccentCyan, TextAlignmentOptions.MidlineRight);
            var siRect = _sourceInfoText.rectTransform;
            siRect.anchorMin = Vector2.zero;
            siRect.anchorMax = Vector2.one;
            siRect.offsetMin = new Vector2(180f, 0f);
            siRect.offsetMax = new Vector2(-286f, 0f);
            _sourceInfoText.raycastTarget = false;

            var curveBtn = WindowChromeFactory.CreateGlassButton(overlayGo.transform, sprites, audio, "CurveGeomBtn", "Curved", NexoraTheme.ButtonNormal, 11, ToggleCurveGeometry);
            var cvRt = curveBtn.GetComponent<RectTransform>();
            cvRt.anchorMin = new Vector2(1f, 0.5f); cvRt.anchorMax = new Vector2(1f, 0.5f); cvRt.pivot = new Vector2(1f, 0.5f);
            cvRt.anchoredPosition = new Vector2(-212f, 0f); cvRt.sizeDelta = new Vector2(68f, 28f);
            _curveBtnLabel = curveBtn.GetComponentInChildren<TextMeshProUGUI>();

            var nearBtn = WindowChromeFactory.CreateGlassButton(overlayGo.transform, sprites, audio, "CinemaNearBtn", "-", NexoraTheme.ButtonNormal, 13, () => _onAdjustDistance?.Invoke(-0.18f));
            var nRt = nearBtn.GetComponent<RectTransform>();
            nRt.anchorMin = new Vector2(1f, 0.5f); nRt.anchorMax = new Vector2(1f, 0.5f); nRt.pivot = new Vector2(1f, 0.5f);
            nRt.anchoredPosition = new Vector2(-174f, 0f); nRt.sizeDelta = new Vector2(32f, 28f);

            var farBtn = WindowChromeFactory.CreateGlassButton(overlayGo.transform, sprites, audio, "CinemaFarBtn", "+", NexoraTheme.ButtonNormal, 13, () => _onAdjustDistance?.Invoke(0.18f));
            var fRt = farBtn.GetComponent<RectTransform>();
            fRt.anchorMin = new Vector2(1f, 0.5f); fRt.anchorMax = new Vector2(1f, 0.5f); fRt.pivot = new Vector2(1f, 0.5f);
            fRt.anchoredPosition = new Vector2(-138f, 0f); fRt.sizeDelta = new Vector2(32f, 28f);

            var envBtn = WindowChromeFactory.CreateGlassButton(overlayGo.transform, sprites, audio, "CinemaEnvBtn", "Env", NexoraTheme.ButtonNormal, 11, () => _onToggleTheaterBackdrop?.Invoke());
            var eRt = envBtn.GetComponent<RectTransform>();
            eRt.anchorMin = new Vector2(1f, 0.5f); eRt.anchorMax = new Vector2(1f, 0.5f); eRt.pivot = new Vector2(1f, 0.5f);
            eRt.anchoredPosition = new Vector2(-94f, 0f); eRt.sizeDelta = new Vector2(38f, 28f);

            var filesBtn = WindowChromeFactory.CreateGlassButton(overlayGo.transform, sprites, audio, "FilesDrawerBtn", "Files", new Color(0.14f, 0.34f, 0.56f, 0.90f), 13, ToggleFilesDrawer);
            var filesRect = filesBtn.GetComponent<RectTransform>();
            filesRect.anchorMin = new Vector2(1f, 0.5f);
            filesRect.anchorMax = new Vector2(1f, 0.5f);
            filesRect.pivot = new Vector2(1f, 0.5f);
            filesRect.anchoredPosition = new Vector2(-8f, 0f);
            filesRect.sizeDelta = new Vector2(80f, 28f);
            _filesBtnLabel = filesBtn.GetComponentInChildren<TextMeshProUGUI>();

            BuildPlaylistDrawer(screenCard.transform, sprites, audio);

            // Bottom Control Bar
            var controlsBar = WindowChromeFactory.CreateUIObject("ControlsBar", contentRoot);
            var ctrlRect = controlsBar.GetComponent<RectTransform>();
            ctrlRect.anchorMin = new Vector2(0f, 0f);
            ctrlRect.anchorMax = new Vector2(1f, 0f);
            ctrlRect.pivot = new Vector2(0.5f, 0f);
            ctrlRect.offsetMin = new Vector2(4f, 4f);
            ctrlRect.offsetMax = new Vector2(-4f, 110f);
            var ctrlBg = controlsBar.AddComponent<UnityEngine.UI.Image>();
            ctrlBg.sprite = sprites.GlassPanel;
            ctrlBg.type = UnityEngine.UI.Image.Type.Sliced;
            ctrlBg.color = NexoraTheme.GlassSurfaceCard;
            ctrlBg.raycastTarget = false;

            // Scrubber Row + Compact Volume Slider
            _scrubber = WindowChromeFactory.CreateGlassSlider(controlsBar.transform, sprites, "TimelineScrubber", 0f, 1f, 0f, NexoraTheme.AccentCyan);
            var scrubRect = _scrubber.GetComponent<RectTransform>();
            scrubRect.anchorMin = new Vector2(0f, 1f);
            scrubRect.anchorMax = new Vector2(1f, 1f);
            scrubRect.pivot = new Vector2(0.5f, 1f);
            scrubRect.offsetMin = new Vector2(16f, -38f);
            scrubRect.offsetMax = new Vector2(-282f, -8f);
            _scrubber.onValueChanged.AddListener(OnScrubberValueChanged);

            _volumeSlider = WindowChromeFactory.CreateGlassSlider(controlsBar.transform, sprites, "VolumeSlider", 0f, 1f, 1f, NexoraTheme.AccentPurple);
            var volRect = _volumeSlider.GetComponent<RectTransform>();
            volRect.anchorMin = new Vector2(1f, 1f);
            volRect.anchorMax = new Vector2(1f, 1f);
            volRect.pivot = new Vector2(1f, 1f);
            volRect.anchoredPosition = new Vector2(-150f, -8f);
            volRect.sizeDelta = new Vector2(122f, 30f);
            _volumeSlider.onValueChanged.AddListener(v =>
            {
                if (_audioSource != null) _audioSource.volume = Mathf.Clamp01(v);
            });

            _timeText = WindowChromeFactory.CreateTMP("TimeText", controlsBar.transform, "00:00 / 00:00", 14, FontStyles.Bold, NexoraTheme.TextSecondary, TextAlignmentOptions.MidlineRight);
            var timeRect = _timeText.rectTransform;
            timeRect.anchorMin = new Vector2(1f, 1f);
            timeRect.anchorMax = new Vector2(1f, 1f);
            timeRect.pivot = new Vector2(1f, 1f);
            timeRect.anchoredPosition = new Vector2(-16f, -8f);
            timeRect.sizeDelta = new Vector2(126f, 30f);
            _timeText.raycastTarget = false;

            // Buttons Row
            var btnRow = WindowChromeFactory.CreateUIObject("ButtonRow", controlsBar.transform);
            var rowRect = btnRow.GetComponent<RectTransform>();
            rowRect.anchorMin = new Vector2(0f, 0f);
            rowRect.anchorMax = new Vector2(1f, 0f);
            rowRect.pivot = new Vector2(0.5f, 0f);
            rowRect.offsetMin = new Vector2(14f, 10f);
            rowRect.offsetMax = new Vector2(-14f, 58f);

            var hlg = btnRow.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 10f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;

            WindowChromeFactory.CreateGlassButton(btnRow.transform, sprites, audio, "PrevBtn", "<< Prev", NexoraTheme.ButtonNormal, 15, () => SwitchTrack(-1));
            var playBtn = WindowChromeFactory.CreateGlassButton(btnRow.transform, sprites, audio, "PlayPauseBtn", "Play", new Color(0.16f, 0.56f, 0.78f, 0.92f), 16, TogglePlayPause);
            _playBtnLabel = playBtn.GetComponentInChildren<TextMeshProUGUI>();
            WindowChromeFactory.CreateGlassButton(btnRow.transform, sprites, audio, "StopBtn", "Stop", NexoraTheme.ButtonNormal, 15, StopPlayback);
            WindowChromeFactory.CreateGlassButton(btnRow.transform, sprites, audio, "NextBtn", "Next >>", NexoraTheme.ButtonNormal, 15, () => SwitchTrack(1));
            var spdBtn = WindowChromeFactory.CreateGlassButton(btnRow.transform, sprites, audio, "SpeedBtn", "1.0x", NexoraTheme.ButtonNormal, 15, CycleSpeed);
            _speedBtnLabel = spdBtn.GetComponentInChildren<TextMeshProUGUI>();
            var muteBtn = WindowChromeFactory.CreateGlassButton(btnRow.transform, sprites, audio, "MuteBtn", "Audio On", NexoraTheme.ButtonNormal, 14, ToggleMute);
            _muteBtnLabel = muteBtn.GetComponentInChildren<TextMeshProUGUI>();
            WindowChromeFactory.CreateGlassButton(btnRow.transform, sprites, audio, "ScanBtn", "Scan", NexoraTheme.ButtonNormal, 14, RequestMediaScanAndRebuild);
            var cinemaBtn = WindowChromeFactory.CreateGlassButton(btnRow.transform, sprites, audio, "CinemaBtn", "Cinema", new Color(0.28f, 0.22f, 0.50f, 0.90f), 14, ToggleCinema);
            _cinemaBtnLabel = cinemaBtn.GetComponentInChildren<TextMeshProUGUI>();

            InitFallbackVisualizerTexture();
            SetBundledClips(initialClips);
        }

        private void Update()
        {
            if (_videoPlayer == null) return;

            if (_playlist.Count > 0 && _playlist[_currentIndex].clip == null && string.IsNullOrEmpty(_playlist[_currentIndex].pathOrUrl))
            {
                if (_fallbackPlaying)
                {
                    _fallbackElapsed += Time.unscaledDeltaTime * _speeds[_speedIndex];
                    if (_fallbackElapsed > 30f) _fallbackElapsed = 0f;
                }
                RenderFallbackFrame();
                UpdateTimeUI(_fallbackElapsed, 30f);
                return;
            }

            if (_isPrepared && _videoPlayer.length > 0.05)
            {
                float progress = (float)(_videoPlayer.time / _videoPlayer.length);
                _isScrubbing = true;
                _scrubber.SetValueWithoutNotify(Mathf.Clamp01(progress));
                _isScrubbing = false;
                UpdateTimeUI((float)_videoPlayer.time, (float)_videoPlayer.length);
            }
        }

        private void OnDestroy()
        {
            if (_videoPlayer != null)
            {
                _videoPlayer.prepareCompleted -= OnVideoPrepared;
                _videoPlayer.errorReceived -= OnVideoError;
            }
            if (_renderTexture != null)
            {
                _renderTexture.Release();
                Destroy(_renderTexture);
            }
            if (_fallbackTex != null) Destroy(_fallbackTex);
        }

        public void ToggleCinema()
        {
            _isCinema = !_isCinema;
            if (_cinemaBtnLabel != null) _cinemaBtnLabel.text = _isCinema ? "Exit" : "Cinema";
            _onToggleCinema?.Invoke();
        }

        public void RequestMediaScanAndRebuild()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            const string readVideoPerm = "android.permission.READ_MEDIA_VIDEO";
            if (!UnityEngine.Android.Permission.HasUserAuthorizedPermission(readVideoPerm))
            {
                var callbacks = new UnityEngine.Android.PermissionCallbacks();
                callbacks.PermissionGranted += _ => RebuildPlaylist();
                callbacks.PermissionDenied += _ => RebuildPlaylist();
                UnityEngine.Android.Permission.RequestUserPermission(readVideoPerm, callbacks);
                return;
            }
#endif
            RebuildPlaylist();
        }

        public void RebuildPlaylist()
        {
            _playlist.Clear();

            // 1. Scan persistent storage & Android Movies / Downloads / DCIM directories
            TryScanFolder(Application.persistentDataPath, "App Storage");
#if UNITY_ANDROID && !UNITY_EDITOR
            TryScanFolder("/storage/emulated/0/Movies", "Movies");
            TryScanFolder("/storage/emulated/0/Download", "Downloads");
            TryScanFolder("/storage/emulated/0/DCIM/Camera", "Camera Roll");
#endif

            // 2. Add bundled real showcase clips
            foreach (var clip in _bundledClips)
            {
                if (clip != null)
                {
                    _playlist.Add((clip.name.Replace("_", " "), string.Empty, clip));
                }
            }

            // 3. Always include Spatial Ambient Visualizer stream so player is functional even with empty folder
            _playlist.Add(("NEXORA XR Spatial Ambient Feed", string.Empty, null));

            _currentIndex = 0;
            LoadCurrentTrack(autoPlay: true);
            PopulatePlaylistDrawer();
        }

        private void TryScanFolder(string folder, string tag)
        {
            try
            {
                if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return;
                string[] files = Directory.GetFiles(folder);
                int added = 0;
                foreach (string f in files)
                {
                    if (added >= 12) break;
                    string ext = Path.GetExtension(f).ToLowerInvariant();
                    if (ext == ".mp4" || ext == ".mov" || ext == ".m4v" || ext == ".webm")
                    {
                        _playlist.Add(($"{Path.GetFileNameWithoutExtension(f)} [{tag}]", new Uri(f).AbsoluteUri, null));
                        added++;
                    }
                }
            }
            catch (Exception)
            {
                // Android Scoped Storage may restrict external folders without user grant; fail gracefully without log spam
            }
        }

        public void TogglePlayPause()
        {
            if (_playlist.Count == 0) return;
            var item = _playlist[_currentIndex];

            if (item.clip == null && string.IsNullOrEmpty(item.pathOrUrl))
            {
                _fallbackPlaying = !_fallbackPlaying;
                UpdatePlayLabel(_fallbackPlaying);
                return;
            }

            if (_videoPlayer.isPlaying)
            {
                _videoPlayer.Pause();
                UpdatePlayLabel(false);
            }
            else
            {
                if (_isPrepared) _videoPlayer.Play();
                else _videoPlayer.Prepare();
                UpdatePlayLabel(true);
            }
        }

        public void SetPlaying(bool shouldPlay)
        {
            if (_playlist.Count == 0) return;
            var item = _playlist[_currentIndex];
            if (item.clip == null && string.IsNullOrEmpty(item.pathOrUrl))
            {
                _fallbackPlaying = shouldPlay;
                UpdatePlayLabel(shouldPlay);
                return;
            }
            if (shouldPlay && !_videoPlayer.isPlaying)
            {
                if (_isPrepared) _videoPlayer.Play();
                else _videoPlayer.Prepare();
                UpdatePlayLabel(true);
            }
            else if (!shouldPlay && _videoPlayer.isPlaying)
            {
                _videoPlayer.Pause();
                UpdatePlayLabel(false);
            }
        }

        public void PickExternalVideo()
        {
            if (AndroidSystemBridge.Instance.IsNativePickerSupported)
            {
                AndroidSystemBridge.Instance.OpenSystemFilePicker("video/*", path =>
                {
                    if (!string.IsNullOrEmpty(path) && File.Exists(path))
                    {
                        _playlist.Insert(0, ($"{Path.GetFileNameWithoutExtension(path)} [Picked]", new Uri(path).AbsoluteUri, null));
                        _currentIndex = 0;
                        LoadCurrentTrack(autoPlay: true);
                        PopulatePlaylistDrawer();
                    }
                });
            }
            else
            {
                RequestMediaScanAndRebuild();
            }
        }

        public void StopPlayback()
        {
            _fallbackPlaying = false;
            _fallbackElapsed = 0f;
            if (_videoPlayer.isPlaying || _isPrepared)
            {
                _videoPlayer.Stop();
                _videoPlayer.time = 0;
            }
            if (_scrubber != null) _scrubber.SetValueWithoutNotify(0f);
            UpdatePlayLabel(false);
            UpdateTimeUI(0f, _isPrepared ? (float)_videoPlayer.length : 30f);
        }

        public void SwitchTrack(int delta)
        {
            if (_playlist.Count == 0) return;
            _currentIndex = (_currentIndex + delta + _playlist.Count) % _playlist.Count;
            LoadCurrentTrack(autoPlay: true);
            PopulatePlaylistDrawer();
        }

        public void ToggleFilesDrawer()
        {
            _drawerOpen = !_drawerOpen;
            if (_playlistDrawer != null) _playlistDrawer.SetActive(_drawerOpen);
            if (_filesBtnLabel != null) _filesBtnLabel.text = _drawerOpen ? "Hide Files" : "Files";
            if (_drawerOpen) PopulatePlaylistDrawer();
        }

        public void SelectTrack(int index)
        {
            if (index < 0 || index >= _playlist.Count) return;
            _currentIndex = index;
            LoadCurrentTrack(autoPlay: true);
            PopulatePlaylistDrawer();
        }

        private void BuildPlaylistDrawer(Transform screenCard, ProceduralGlassSprites sprites, NexoraAudioSynth audio)
        {
            _playlistDrawer = WindowChromeFactory.CreateUIObject("MediaFileDrawer", screenCard);
            var drRect = _playlistDrawer.GetComponent<RectTransform>();
            drRect.anchorMin = new Vector2(0.55f, 0f);
            drRect.anchorMax = new Vector2(1f, 1f);
            drRect.offsetMin = new Vector2(0f, 12f);
            drRect.offsetMax = new Vector2(-14f, -56f);

            var bg = _playlistDrawer.AddComponent<UnityEngine.UI.Image>();
            bg.sprite = sprites.GlassPanel;
            bg.type = UnityEngine.UI.Image.Type.Sliced;
            bg.color = new Color(0.05f, 0.08f, 0.16f, 0.94f);

            var hdr = WindowChromeFactory.CreateTMP("DrawerTitle", _playlistDrawer.transform, "MEDIA LIBRARY & LOCAL FILES", 13, FontStyles.Bold, NexoraTheme.AccentCyan, TextAlignmentOptions.MidlineLeft);
            var hr = hdr.rectTransform;
            hr.anchorMin = new Vector2(0f, 1f);
            hr.anchorMax = new Vector2(1f, 1f);
            hr.pivot = new Vector2(0.5f, 1f);
            hr.offsetMin = new Vector2(12f, -34f);
            hr.offsetMax = new Vector2(-92f, -6f);
            hdr.raycastTarget = false;

            var pickBtn = WindowChromeFactory.CreateGlassButton(_playlistDrawer.transform, sprites, audio, "PickMediaBtn", "Pick", new Color(0.16f, 0.56f, 0.78f, 0.92f), 12, PickExternalVideo);
            var pkRect = pickBtn.GetComponent<RectTransform>();
            pkRect.anchorMin = new Vector2(1f, 1f); pkRect.anchorMax = new Vector2(1f, 1f); pkRect.pivot = new Vector2(1f, 1f);
            pkRect.anchoredPosition = new Vector2(-84f, -6f); pkRect.sizeDelta = new Vector2(64f, 26f);

            var refreshBtn = WindowChromeFactory.CreateGlassButton(_playlistDrawer.transform, sprites, audio, "RefreshMediaBtn", "Scan", NexoraTheme.ButtonNormal, 12, RequestMediaScanAndRebuild);
            var refRect = refreshBtn.GetComponent<RectTransform>();
            refRect.anchorMin = new Vector2(1f, 1f);
            refRect.anchorMax = new Vector2(1f, 1f);
            refRect.pivot = new Vector2(1f, 1f);
            refRect.anchoredPosition = new Vector2(-8f, -6f);
            refRect.sizeDelta = new Vector2(74f, 26f);

            var (_, content) = WindowChromeFactory.CreateGlassScrollView(_playlistDrawer.transform, sprites, "MediaPlaylistScroll");
            var srRect = content.parent.parent.GetComponent<RectTransform>();
            srRect.anchorMin = Vector2.zero;
            srRect.anchorMax = Vector2.one;
            srRect.offsetMin = new Vector2(8f, 8f);
            srRect.offsetMax = new Vector2(-8f, -40f);
            _playlistListContent = content;

            var vlg = content.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 6f;
            vlg.padding = new RectOffset(4, 4, 4, 4);
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            var csf = content.gameObject.AddComponent<ContentSizeFitter>();
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            _playlistDrawer.SetActive(false);
        }

        private void PopulatePlaylistDrawer()
        {
            if (_playlistListContent == null || _sprites == null) return;
            for (int i = _playlistListContent.childCount - 1; i >= 0; i--)
            {
                Destroy(_playlistListContent.GetChild(i).gameObject);
            }

            for (int i = 0; i < _playlist.Count; i++)
            {
                int idx = i;
                var item = _playlist[i];
                bool active = i == _currentIndex;
                string tag = item.clip != null ? "CLIP" : (string.IsNullOrEmpty(item.pathOrUrl) ? "LIVE" : "FILE");
                Color bg = active ? new Color(0.16f, 0.50f, 0.72f, 0.90f) : NexoraTheme.ButtonNormal;
                var btn = WindowChromeFactory.CreateGlassButton(_playlistListContent, _sprites, _audio, $"Track_{i}", $"[{tag}] {item.title}", bg, 13, () => SelectTrack(idx));
                var le = btn.gameObject.AddComponent<LayoutElement>();
                le.preferredHeight = 36f;
            }
        }

        public void CycleSpeed()
        {
            _speedIndex = (_speedIndex + 1) % _speeds.Length;
            float s = _speeds[_speedIndex];
            if (_videoPlayer != null && _videoPlayer.canSetPlaybackSpeed)
            {
                _videoPlayer.playbackSpeed = s;
            }
            if (_speedBtnLabel != null) _speedBtnLabel.text = $"{s:0.0}x";
        }

        public void ToggleMute()
        {
            _isMuted = !_isMuted;
            if (_audioSource != null) _audioSource.mute = _isMuted;
            if (_muteBtnLabel != null) _muteBtnLabel.text = _isMuted ? "Muted" : "Audio On";
        }

        private void LoadCurrentTrack(bool autoPlay)
        {
            if (_playlist.Count == 0) return;
            var track = _playlist[_currentIndex];
            _isPrepared = false;
            _videoPlayer.Stop();

            if (_trackTitleText != null) _trackTitleText.text = $"{_currentIndex + 1}/{_playlist.Count} · {track.title}";

            if (track.clip != null)
            {
                if (_sourceInfoText != null) _sourceInfoText.text = "Bundled Media";
                _videoSurface.texture = _renderTexture;
                _videoPlayer.source = VideoSource.VideoClip;
                _videoPlayer.clip = track.clip;
                _videoPlayer.Prepare();
                UpdatePlayLabel(autoPlay);
            }
            else if (!string.IsNullOrEmpty(track.pathOrUrl))
            {
                if (_sourceInfoText != null) _sourceInfoText.text = "Device Storage";
                _videoSurface.texture = _renderTexture;
                _videoPlayer.source = VideoSource.Url;
                _videoPlayer.url = track.pathOrUrl;
                _videoPlayer.Prepare();
                UpdatePlayLabel(autoPlay);
            }
            else
            {
                if (_sourceInfoText != null) _sourceInfoText.text = "Spatial Stream";
                _videoSurface.texture = _fallbackTex;
                _fallbackPlaying = autoPlay;
                _fallbackElapsed = 0f;
                UpdatePlayLabel(autoPlay);
            }
        }

        private void OnVideoPrepared(VideoPlayer vp)
        {
            _isPrepared = true;
            if (vp.canSetPlaybackSpeed) vp.playbackSpeed = _speeds[_speedIndex];
            vp.Play();
            UpdatePlayLabel(true);
        }

        private void OnVideoError(VideoPlayer vp, string message)
        {
            if (_trackTitleText != null) _trackTitleText.text = $"Playback Fallback ({message})";
            _videoSurface.texture = _fallbackTex;
            _fallbackPlaying = true;
        }

        private void OnScrubberValueChanged(float value)
        {
            if (_isScrubbing || _playlist.Count == 0) return;
            var track = _playlist[_currentIndex];
            if (track.clip == null && string.IsNullOrEmpty(track.pathOrUrl))
            {
                _fallbackElapsed = value * 30f;
                return;
            }
            if (_isPrepared && _videoPlayer.canSetTime && _videoPlayer.length > 0)
            {
                _videoPlayer.time = value * _videoPlayer.length;
            }
        }

        private void UpdatePlayLabel(bool playing)
        {
            if (_playBtnLabel != null) _playBtnLabel.text = playing ? "Pause" : "Play";
        }

        private void UpdateTimeUI(float current, float total)
        {
            if (_timeText != null)
            {
                _timeText.text = $"{FormatTime(current)} / {FormatTime(total)}";
            }
            if (_playlist.Count > 0 && _playlist[_currentIndex].clip == null && string.IsNullOrEmpty(_playlist[_currentIndex].pathOrUrl) && _scrubber != null)
            {
                _scrubber.SetValueWithoutNotify(Mathf.Clamp01(current / Mathf.Max(1f, total)));
            }
        }

        private static string FormatTime(float seconds)
        {
            int s = Mathf.Max(0, Mathf.FloorToInt(seconds));
            return $"{s / 60:00}:{s % 60:00}";
        }

        private void InitFallbackVisualizerTexture()
        {
            const int w = 160;
            const int h = 90;
            _fallbackTex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            _fallbackBuffer = new Color32[w * h];
            RenderFallbackFrame();
        }

        private void RenderFallbackFrame()
        {
            if (_fallbackTex == null || _fallbackBuffer == null) return;
            const int w = 160;
            const int h = 90;
            float t = _fallbackElapsed * 1.4f;

            for (int y = 0; y < h; y++)
            {
                float ny = y / (float)h;
                for (int x = 0; x < w; x++)
                {
                    float nx = x / (float)w;
                    float wave = Mathf.Sin(nx * 8f + t) * Mathf.Cos(ny * 5f - t * 0.8f);
                    float glow = Mathf.Exp(-Mathf.Abs(ny - 0.5f - wave * 0.16f) * 14f);
                    byte r = (byte)Mathf.Clamp((0.06f + glow * 0.35f) * 255f, 0, 255);
                    byte g = (byte)Mathf.Clamp((0.12f + glow * 0.72f) * 255f, 0, 255);
                    byte b = (byte)Mathf.Clamp((0.26f + glow * 0.95f) * 255f, 0, 255);
                    _fallbackBuffer[y * w + x] = new Color32(r, g, b, 255);
                }
            }
            _fallbackTex.SetPixels32(_fallbackBuffer);
            _fallbackTex.Apply(false, false);
        }
    }
}
