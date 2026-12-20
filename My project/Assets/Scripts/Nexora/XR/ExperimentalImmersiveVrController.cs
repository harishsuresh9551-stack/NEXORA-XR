using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using TMPro;
using Nexora.Core;
using Nexora.Input;
using Nexora.UI;

namespace Nexora.XR
{
    /// <summary>
    /// Binocular VR Headset Mixed-Reality & Virtual-Reality Rendering Engine.
    /// Renders independent left/right stereoscopic eyes through NEXORA/VrBarrelDistortion with configurable
    /// IPD, FOV, K1/K2 lens distortion, display zoom, viewer profiles, AttitudeSensor/Gyro head tracking,
    /// shared rear-camera monocular passthrough backdrop, and head-gaze dwell recovery.
    /// </summary>
    public sealed class ExperimentalImmersiveVrController : MonoBehaviour
    {
        public enum DomeSourceMode
        {
            DeepSpaceNebula360,
            MediaPlayer360Video,
            DarkTheaterVoid
        }

        private Camera _arMainCamera;
        private AudioListener _arAudioListener;
        private AudioListener _headAudioListener;
        private Transform _spatialHub;
        private Texture _mediaVideoTexture;
        private ProceduralGlassSprites _sprites;
        private NexoraAudioSynth _audio;
        private ArCameraCpuFrameProvider _cameraProvider;

        private GameObject _vrRoot;
        private Transform _headPivot;
        private Camera _centerRayCam;
        private Camera _leftEyeCam;
        private Camera _rightEyeCam;
        private RenderTexture _leftEyeRt;
        private RenderTexture _rightEyeRt;
        private int _eyeWidth = 960;
        private int _eyeHeight = 1080;

        private GameObject _passthroughQuad;
        private Material _passthroughMat;
        private WebCamTexture _rearWebCam;

        private GameObject _vrOverlayCanvas;
        private Material _leftLensMat;
        private Material _rightLensMat;

        private GameObject _domeSphere;
        private Material _domeMat;
        private Texture2D _nebula360Tex;

        private TextMeshProUGUI _statusBadge;
        private TextMeshProUGUI _ipdBadge;
        private TextMeshProUGUI _distBadge;
        private TextMeshProUGUI _domeBtnLabel;
        private TextMeshProUGUI _passBtnLabel;
        private TextMeshProUGUI _profileBtnLabel;
        private GameObject _safetyBanner;
        private float _safetyBannerTimer;
        private UnityEngine.UI.Image _leftGazeDot;
        private UnityEngine.UI.Image _rightGazeDot;
        private UnityEngine.UI.Button _gazeTargetBtn;
        private float _gazeDwellTimer;
        private readonly System.Collections.Generic.List<UnityEngine.EventSystems.RaycastResult> _gazeHits = new System.Collections.Generic.List<UnityEngine.EventSystems.RaycastResult>(6);
        private UnityEngine.EventSystems.PointerEventData _gazePtr;

        private bool _isVrActive;
        private bool _passthroughEnabled = true;
        private bool _cinemaDimmed;
        private bool _suppressGazeForHands;
        private DomeSourceMode _domeMode = DomeSourceMode.DeepSpaceNebula360;
        private HeadsetViewerProfile _viewerProfile = HeadsetViewerProfile.CardboardV2;
        private float _ipdMeters;
        private float _distortionK1;
        private float _distortionK2;
        private float _fovDegrees = 82f;
        private float _displayZoom = 0.88f;
        private float _passthroughBrightness = 0.92f;
        private float _passthroughScale = 1.12f;

        private float _yawOffsetDeg;
        private bool _hasInitialYaw;
        private Quaternion _gyroIntegratedRot = Quaternion.identity;
        private float _editorPitch;
        private float _editorYaw;
        private Action _onExitVr;
        private Action<Camera> _onStereoCameraChanged;
        private Action _onRequestRecenterWorkspace;

        public bool IsVrActive => _isVrActive;
        public bool IsPassthroughEnabled => _passthroughEnabled;
        public bool IsPassthroughLive => _isVrActive && _passthroughEnabled && !_cinemaDimmed && _rearWebCam != null && _rearWebCam.isPlaying;
        public Camera CenterRayCamera => _centerRayCam;
        public Transform HeadPivotTransform => _headPivot;
        public float ActiveFov => _fovDegrees;
        public float IpdMillimeters => _ipdMeters * 1000f;
        public float DistortionK1 => _distortionK1;
        public float DistortionK2 => _distortionK2;
        public float DisplayZoom => _displayZoom;
        public float PassthroughBrightness => _passthroughBrightness;
        public float PassthroughScale => _passthroughScale;
        public HeadsetViewerProfile ActiveViewerProfile => _viewerProfile;
        public DomeSourceMode ActiveDomeMode => _domeMode;
        public bool HasHardwareGyro => AttitudeSensor.current != null || UnityEngine.InputSystem.Gyroscope.current != null || SystemInfo.supportsGyroscope;

        public void Configure(
            Camera arMainCam,
            Transform hub,
            Texture mediaTexture,
            ProceduralGlassSprites sprites,
            NexoraAudioSynth audio,
            Action onExitVr = null,
            ArCameraCpuFrameProvider cameraProvider = null,
            Action<Camera> onStereoCameraChanged = null,
            Action onRequestRecenterWorkspace = null)
        {
            _arMainCamera = arMainCam != null ? arMainCam : Camera.main;
            if (_arMainCamera != null) _arAudioListener = _arMainCamera.GetComponent<AudioListener>();
            _spatialHub = hub;
            _mediaVideoTexture = mediaTexture;
            _sprites = sprites;
            _audio = audio;
            _onExitVr = onExitVr;
            _onStereoCameraChanged = onStereoCameraChanged;
            _onRequestRecenterWorkspace = onRequestRecenterWorkspace;

            if (_cameraProvider != null) _cameraProvider.RearPassthroughTextureChanged -= OnRearPassthroughTextureChanged;
            _cameraProvider = cameraProvider;
            if (_cameraProvider != null) _cameraProvider.RearPassthroughTextureChanged += OnRearPassthroughTextureChanged;

            _viewerProfile = NexoraTheme.DefaultVrProfile;
            _ipdMeters = NexoraTheme.DefaultVrIpdMm * 0.001f;
            _distortionK1 = NexoraTheme.DefaultVrDistortionK1;
            _distortionK2 = NexoraTheme.DefaultVrDistortionK2;
            _fovDegrees = NexoraTheme.DefaultVrFov;
            _displayZoom = NexoraTheme.DefaultVrZoom;
            _passthroughBrightness = NexoraTheme.DefaultPassthroughBrightness;
            _passthroughScale = NexoraTheme.DefaultPassthroughScale;
        }

        public void SetMediaTexture(Texture mediaTex)
        {
            _mediaVideoTexture = mediaTex;
            RefreshBackdropVisibility();
        }

        public void SetHandPresenceForGazeSuppression(bool handsTracked)
        {
            _suppressGazeForHands = handsTracked;
            if (handsTracked)
            {
                _gazeTargetBtn = null;
                _gazeDwellTimer = 0f;
            }
        }

        public void ToggleVrMode()
        {
            SetVrActive(!_isVrActive);
        }

        public void SetHeadsetMode(bool active, bool passthroughEnabled)
        {
            _passthroughEnabled = passthroughEnabled;
            SetVrActive(active);
            if (active)
            {
                RefreshBackdropVisibility();
                UpdateModeStatusLabels();
            }
        }

        public void SetVrActive(bool active)
        {
            if (_isVrActive == active)
            {
                if (active)
                {
                    RefreshBackdropVisibility();
                    UpdateModeStatusLabels();
                }
                return;
            }
            _isVrActive = active;

            if (active)
            {
                EnsureVrRigCreated();
                EnableGyroSensors(true);
                if (_arMainCamera != null) _arMainCamera.enabled = false;
                if (_arAudioListener != null) _arAudioListener.enabled = false;
                if (_headAudioListener != null) _headAudioListener.enabled = true;

                _vrRoot.SetActive(true);
                _vrOverlayCanvas.SetActive(true);
                if (_safetyBanner != null)
                {
                    _safetyBanner.SetActive(true);
                    _safetyBannerTimer = 5.5f;
                }
                RecenterHeadOrientation();
                ApplyLensAndIpdSettings();
                if (_cameraProvider != null && _cameraProvider.RearPassthroughTexture != null)
                {
                    OnRearPassthroughTextureChanged(_cameraProvider.RearPassthroughTexture);
                }
                RefreshBackdropVisibility();
                UpdateModeStatusLabels();
                _onStereoCameraChanged?.Invoke(_centerRayCam);
            }
            else
            {
                if (_vrRoot != null) _vrRoot.SetActive(false);
                if (_vrOverlayCanvas != null) _vrOverlayCanvas.SetActive(false);
                if (_headAudioListener != null) _headAudioListener.enabled = false;
                if (_arAudioListener != null) _arAudioListener.enabled = true;
                if (_arMainCamera != null) _arMainCamera.enabled = true;
                _onStereoCameraChanged?.Invoke(_arMainCamera);
                _onExitVr?.Invoke();
            }
        }

        public void ApplyViewerProfile(HeadsetViewerProfile profile)
        {
            _viewerProfile = profile;
            PlayerPrefs.SetInt(NexoraTheme.PrefVrProfile, (int)profile);
            switch (profile)
            {
                case HeadsetViewerProfile.CardboardV2:
                    _ipdMeters = 0.063f; _fovDegrees = 72f; _distortionK1 = 0.18f; _distortionK2 = 0.04f; _displayZoom = 0.94f;
                    break;
                case HeadsetViewerProfile.GenericVrBox:
                    _ipdMeters = 0.064f; _fovDegrees = 70f; _distortionK1 = 0.14f; _distortionK2 = 0.03f; _displayZoom = 0.88f;
                    break;
                case HeadsetViewerProfile.WideFovHeadset:
                    _ipdMeters = 0.064f; _fovDegrees = 84f; _distortionK1 = 0.24f; _distortionK2 = 0.06f; _displayZoom = 0.96f;
                    break;
                default: // FlatSplit
                    _ipdMeters = 0.060f; _fovDegrees = 74f; _distortionK1 = 0.00f; _distortionK2 = 0.00f; _displayZoom = 0.98f;
                    break;
            }
            PlayerPrefs.SetFloat(NexoraTheme.PrefVrIpdMm, _ipdMeters * 1000f);
            PlayerPrefs.SetFloat(NexoraTheme.PrefVrFov, _fovDegrees);
            PlayerPrefs.SetFloat(NexoraTheme.PrefVrDistortionK1, _distortionK1);
            PlayerPrefs.SetFloat(NexoraTheme.PrefVrDistortionK2, _distortionK2);
            PlayerPrefs.SetFloat(NexoraTheme.PrefVrZoom, _displayZoom);
            PlayerPrefs.Save();
            ApplyLensAndIpdSettings();
            UpdateModeStatusLabels();
        }

        public void CycleViewerProfile()
        {
            ApplyViewerProfile((HeadsetViewerProfile)(((int)_viewerProfile + 1) % 4));
        }

        public void SetPassthroughEnabled(bool enabled)
        {
            _passthroughEnabled = enabled;
            RefreshBackdropVisibility();
            UpdateModeStatusLabels();
        }

        public void SetCinemaDimmed(bool dimmed)
        {
            _cinemaDimmed = dimmed;
            RefreshBackdropVisibility();
        }

        public void SetPassthroughBrightness(float b)
        {
            _passthroughBrightness = Mathf.Clamp(b, 0.15f, 1.25f);
            PlayerPrefs.SetFloat(NexoraTheme.PrefPassthroughBrightness, _passthroughBrightness);
            PlayerPrefs.Save();
            UpdatePassthroughVisualParams();
        }

        public void SetPassthroughScale(float s)
        {
            _passthroughScale = Mathf.Clamp(s, 0.75f, 1.45f);
            PlayerPrefs.SetFloat(NexoraTheme.PrefPassthroughScale, _passthroughScale);
            PlayerPrefs.Save();
            UpdatePassthroughVisualParams();
        }

        public void SetIpdMillimeters(float ipdMm)
        {
            float clamped = Mathf.Clamp(ipdMm, 52f, 76f);
            _ipdMeters = clamped * 0.001f;
            PlayerPrefs.SetFloat(NexoraTheme.PrefVrIpdMm, clamped);
            PlayerPrefs.Save();
            ApplyLensAndIpdSettings();
        }

        public void SetDistortionK1(float k1)
        {
            _distortionK1 = Mathf.Clamp(k1, 0.0f, 0.55f);
            PlayerPrefs.SetFloat(NexoraTheme.PrefVrDistortionK1, _distortionK1);
            PlayerPrefs.Save();
            ApplyLensAndIpdSettings();
        }

        public void SetDistortionK2(float k2)
        {
            _distortionK2 = Mathf.Clamp(k2, 0.0f, 0.35f);
            PlayerPrefs.SetFloat(NexoraTheme.PrefVrDistortionK2, _distortionK2);
            PlayerPrefs.Save();
            ApplyLensAndIpdSettings();
        }

        public void SetFov(float fov)
        {
            _fovDegrees = Mathf.Clamp(fov, 64f, 104f);
            PlayerPrefs.SetFloat(NexoraTheme.PrefVrFov, _fovDegrees);
            PlayerPrefs.Save();
            ApplyLensAndIpdSettings();
        }

        public void SetDisplayZoom(float zoom)
        {
            _displayZoom = Mathf.Clamp(zoom, 0.65f, 1.15f);
            PlayerPrefs.SetFloat(NexoraTheme.PrefVrZoom, _displayZoom);
            PlayerPrefs.Save();
            ApplyLensAndIpdSettings();
        }

        public void CycleDomeMode()
        {
            _domeMode = (DomeSourceMode)(((int)_domeMode + 1) % 3);
            RefreshBackdropVisibility();
        }

        public void RecenterHeadOrientation()
        {
            _hasInitialYaw = false;
            if (TrySampleRawDeviceAttitude(out Quaternion q))
            {
                _yawOffsetDeg = q.eulerAngles.y;
                _hasInitialYaw = true;
            }
            _gyroIntegratedRot = Quaternion.identity;
            _editorYaw = 0f;
            _editorPitch = 0f;
            _onRequestRecenterWorkspace?.Invoke();
        }

        private void OnRearPassthroughTextureChanged(WebCamTexture tex)
        {
            _rearWebCam = tex;
            UpdatePassthroughVisualParams();
            RefreshBackdropVisibility();
            UpdateModeStatusLabels();
        }

        private void Update()
        {
            if (!_isVrActive || _headPivot == null) return;

            if (_safetyBanner != null && _safetyBanner.activeSelf && _safetyBannerTimer > 0f)
            {
                _safetyBannerTimer -= Time.unscaledDeltaTime;
                if (_safetyBannerTimer <= 0f) _safetyBanner.SetActive(false);
            }

            if (TrySampleRawDeviceAttitude(out Quaternion rawAttitude))
            {
                if (!_hasInitialYaw)
                {
                    _yawOffsetDeg = rawAttitude.eulerAngles.y;
                    _hasInitialYaw = true;
                }
                Quaternion adjusted = Quaternion.Euler(0f, -_yawOffsetDeg, 0f) * rawAttitude;
                _headPivot.localRotation = Quaternion.Slerp(_headPivot.localRotation, adjusted, Mathf.Min(1f, Time.unscaledDeltaTime * 28f));
            }
            else if (UnityEngine.InputSystem.Gyroscope.current != null && UnityEngine.InputSystem.Gyroscope.current.enabled)
            {
                Vector3 angVel = UnityEngine.InputSystem.Gyroscope.current.angularVelocity.ReadValue();
                Vector3 deltaDeg = new Vector3(-angVel.x, -angVel.y, angVel.z) * Mathf.Rad2Deg * Time.unscaledDeltaTime;
                _gyroIntegratedRot *= Quaternion.Euler(deltaDeg);
                _headPivot.localRotation = Quaternion.Slerp(_headPivot.localRotation, _gyroIntegratedRot, Mathf.Min(1f, Time.unscaledDeltaTime * 26f));
            }
            else
            {
                var mouse = Mouse.current;
                if (mouse != null && mouse.rightButton.isPressed)
                {
                    Vector2 delta = mouse.delta.ReadValue();
                    _editorYaw += delta.x * 0.18f;
                    _editorPitch = Mathf.Clamp(_editorPitch - delta.y * 0.15f, -75f, 75f);
                }
                _headPivot.localRotation = Quaternion.Euler(_editorPitch, _editorYaw, 0f);
            }

            if (_domeSphere != null && _headPivot != null)
            {
                _domeSphere.transform.position = _headPivot.position;
            }

            if (_passthroughQuad != null && _passthroughQuad.activeSelf && _rearWebCam != null && _rearWebCam.didUpdateThisFrame)
            {
                UpdatePassthroughVisualParams();
            }

            UpdateHeadGazeSelection();
        }

        private void UpdateHeadGazeSelection()
        {
            bool showGaze = NexoraTheme.DefaultHeadGazeFallback && !_suppressGazeForHands;
            if (_leftGazeDot != null && _leftGazeDot.gameObject.activeSelf != showGaze) _leftGazeDot.gameObject.SetActive(showGaze);
            if (_rightGazeDot != null && _rightGazeDot.gameObject.activeSelf != showGaze) _rightGazeDot.gameObject.SetActive(showGaze);

            if (!showGaze || _headPivot == null || _centerRayCam == null || UnityEngine.EventSystems.EventSystem.current == null)
            {
                _gazeTargetBtn = null;
                _gazeDwellTimer = 0f;
                return;
            }

            Vector3 centerOrigin = _headPivot.position;
            Ray gazeRay = new Ray(centerOrigin, _headPivot.forward);
            UnityEngine.UI.Button nextBtn = null;
            if (Physics.Raycast(gazeRay, out RaycastHit hit, 8f))
            {
                var buttons = hit.collider.GetComponentsInChildren<UnityEngine.UI.Button>(false);
                float bestDist = 0.08f;
                foreach (var b in buttons)
                {
                    if (!b.interactable) continue;
                    float d = Vector3.Distance(b.transform.position, hit.point);
                    if (d < bestDist) { bestDist = d; nextBtn = b; }
                }
            }

            if (nextBtn == null || nextBtn != _gazeTargetBtn)
            {
                _gazeTargetBtn = nextBtn;
                _gazeDwellTimer = 0f;
            }
            else
            {
                _gazeDwellTimer += Time.unscaledDeltaTime;
                if (_gazeDwellTimer >= 1.15f)
                {
                    _gazeDwellTimer = -0.6f;
                    nextBtn.onClick?.Invoke();
                }
            }
            UpdateGazeVisual(nextBtn != null ? Mathf.Clamp01(_gazeDwellTimer / 1.15f) : 0f);
        }

        private void UpdateGazeVisual(float progress)
        {
            Color col = progress > 0.05f ? Color.Lerp(NexoraTheme.AccentCyan, NexoraTheme.AccentEmerald, progress) : new Color(0.75f, 0.90f, 1f, 0.55f);
            float scale = 1f + progress * 0.45f;
            if (_leftGazeDot != null) { _leftGazeDot.color = col; _leftGazeDot.rectTransform.localScale = Vector3.one * scale; }
            if (_rightGazeDot != null) { _rightGazeDot.color = col; _rightGazeDot.rectTransform.localScale = Vector3.one * scale; }
        }

        private static bool TrySampleRawDeviceAttitude(out Quaternion attitude)
        {
            attitude = Quaternion.identity;
            if (AttitudeSensor.current != null && AttitudeSensor.current.enabled)
            {
                Quaternion q = AttitudeSensor.current.attitude.ReadValue();
                if (q != Quaternion.identity && !float.IsNaN(q.x))
                {
                    attitude = Quaternion.Euler(90f, 0f, 0f) * new Quaternion(q.x, q.y, -q.z, -q.w);
                    if (Screen.orientation == ScreenOrientation.LandscapeRight)
                    {
                        attitude *= Quaternion.Euler(0f, 0f, 180f);
                    }
                    return true;
                }
            }
            return false;
        }

        private void EnableGyroSensors(bool enable)
        {
            if (AttitudeSensor.current != null && enable) InputSystem.EnableDevice(AttitudeSensor.current);
            if (UnityEngine.InputSystem.Gyroscope.current != null && enable) InputSystem.EnableDevice(UnityEngine.InputSystem.Gyroscope.current);
        }

        private void EnsureVrRigCreated()
        {
            if (_vrRoot != null) return;

            _eyeWidth = Mathf.Clamp(Screen.width / 2, 960, 1280);
            _eyeHeight = Mathf.Clamp(Screen.height, 960, 1280);

            _vrRoot = new GameObject("NexoraHeadsetStereoRig");
            if (_arMainCamera != null)
            {
                _vrRoot.transform.position = _arMainCamera.transform.position;
            }

            _headPivot = new GameObject("StereoHeadPivot").transform;
            _headPivot.SetParent(_vrRoot.transform, false);
            _headAudioListener = _headPivot.gameObject.AddComponent<AudioListener>();
            _headAudioListener.enabled = false;

            // Disabled cyclopean raycast camera at center head pose matching eye aspect for accurate UI/Hand projection
            var rayCamGo = new GameObject("HeadCenterRayCamera", typeof(Camera));
            rayCamGo.transform.SetParent(_headPivot, false);
            _centerRayCam = rayCamGo.GetComponent<Camera>();
            _centerRayCam.enabled = false;
            _centerRayCam.fieldOfView = _fovDegrees;
            _centerRayCam.pixelRect = new Rect(0f, 0f, _eyeWidth, _eyeHeight);
            _centerRayCam.aspect = _eyeWidth / (float)Mathf.Max(1, _eyeHeight);
            _centerRayCam.nearClipPlane = 0.05f;
            _centerRayCam.farClipPlane = 120f;

            _leftEyeRt = new RenderTexture(_eyeWidth, _eyeHeight, 24, RenderTextureFormat.ARGB32) { name = "VrLeftEyeRT" };
            _leftEyeRt.Create();
            _rightEyeRt = new RenderTexture(_eyeWidth, _eyeHeight, 24, RenderTextureFormat.ARGB32) { name = "VrRightEyeRT" };
            _rightEyeRt.Create();

            _leftEyeCam = CreateStereoEyeCamera("VrLeftEyeCamera", _leftEyeRt, new Vector3(-_ipdMeters * 0.5f, 0f, 0f));
            _rightEyeCam = CreateStereoEyeCamera("VrRightEyeCamera", _rightEyeRt, new Vector3(_ipdMeters * 0.5f, 0f, 0f));

            CreatePassthroughBackdropQuad();
            Create360EquirectangularDome();
            CreateSbsDistortionOverlay();
        }

        private Camera CreateStereoEyeCamera(string camName, RenderTexture targetRt, Vector3 localOffset)
        {
            var go = new GameObject(camName, typeof(Camera), typeof(UniversalAdditionalCameraData));
            go.transform.SetParent(_headPivot, false);
            go.transform.localPosition = localOffset;

            var cam = go.GetComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.01f, 0.015f, 0.04f, 1f);
            cam.fieldOfView = _fovDegrees;
            cam.nearClipPlane = 0.06f;
            cam.farClipPlane = 120f;
            cam.targetTexture = targetRt;

            var urp = go.GetComponent<UniversalAdditionalCameraData>();
            urp.renderPostProcessing = false;
            urp.antialiasing = AntialiasingMode.None;
            return cam;
        }

        private void CreatePassthroughBackdropQuad()
        {
            _passthroughQuad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            _passthroughQuad.name = "HeadsetRearPassthroughBackdrop";
            _passthroughQuad.transform.SetParent(_headPivot, false);
            _passthroughQuad.transform.localPosition = new Vector3(0f, 0f, 22f);
            Destroy(_passthroughQuad.GetComponent<Collider>());

            var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Texture");
            _passthroughMat = new Material(shader);
            var mr = _passthroughQuad.GetComponent<MeshRenderer>();
            mr.sharedMaterial = _passthroughMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            _passthroughQuad.SetActive(false);
        }

        private void UpdatePassthroughVisualParams()
        {
            if (_passthroughQuad == null || _passthroughMat == null) return;

            float b = _passthroughBrightness;
            Color tint = new Color(b, b, b, 1f);
            if (_passthroughMat.HasProperty("_BaseColor")) _passthroughMat.SetColor("_BaseColor", tint);
            if (_passthroughMat.HasProperty("_Color")) _passthroughMat.SetColor("_Color", tint);

            if (_rearWebCam == null) return;
            _passthroughMat.mainTexture = _rearWebCam;
            if (_passthroughMat.HasProperty("_BaseMap")) _passthroughMat.SetTexture("_BaseMap", _rearWebCam);

            int rot = ((_rearWebCam.videoRotationAngle % 360) + 360) % 360;
            bool swapAxes = rot == 90 || rot == 270;
            float camW = Mathf.Max(1, _rearWebCam.width);
            float camH = Mathf.Max(1, _rearWebCam.height);
            float aspect = swapAxes ? (camH / camW) : (camW / camH);
            if (aspect < 0.3f) aspect = 16f / 9f;

            const float zDist = 22f;
            float heightMeters = 2f * zDist * Mathf.Tan((_fovDegrees * 0.5f) * Mathf.Deg2Rad) * _passthroughScale;
            float widthMeters = heightMeters * aspect;

            float quadW = swapAxes ? heightMeters : widthMeters;
            float quadH = swapAxes ? widthMeters : heightMeters;
            if (_rearWebCam.videoVerticallyMirrored) quadH = -quadH;

            _passthroughQuad.transform.localScale = new Vector3(quadW, quadH, 1f);
            _passthroughQuad.transform.localEulerAngles = new Vector3(0f, 0f, -rot);
        }

        private void Create360EquirectangularDome()
        {
            _domeSphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            _domeSphere.name = "Equirectangular360Dome";
            _domeSphere.transform.SetParent(_vrRoot.transform, false);
            _domeSphere.transform.localScale = Vector3.one * 38f;
            Destroy(_domeSphere.GetComponent<Collider>());

            Mesh mesh = _domeSphere.GetComponent<MeshFilter>().mesh;
            int[] tris = mesh.triangles;
            for (int i = 0; i < tris.Length; i += 3)
            {
                (tris[i], tris[i + 2]) = (tris[i + 2], tris[i]);
            }
            mesh.triangles = tris;
            mesh.RecalculateNormals();

            Generate360NebulaTexture();
            var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Texture");
            _domeMat = new Material(shader);
            _domeMat.mainTexture = _nebula360Tex;
            _domeSphere.GetComponent<Renderer>().sharedMaterial = _domeMat;
        }

        private void Generate360NebulaTexture()
        {
            const int w = 1024;
            const int h = 512;
            _nebula360Tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                float ny = y / (float)h;
                float horizon = Mathf.Exp(-Mathf.Abs(ny - 0.5f) * 5.2f);
                float zenith = Mathf.Exp(-Mathf.Abs(ny - 0.72f) * 7.0f);
                for (int x = 0; x < w; x++)
                {
                    float nx = x / (float)w;
                    float aurora = 0.5f + 0.5f * Mathf.Sin(nx * Mathf.PI * 6f + ny * 9f);
                    float wave = 0.5f + 0.5f * Mathf.Cos(nx * Mathf.PI * 4f - ny * 6f);
                    float r = 0.015f + horizon * (0.04f + 0.08f * aurora) + zenith * 0.05f * wave;
                    float g = 0.022f + horizon * (0.08f + 0.16f * aurora) + zenith * 0.04f * aurora;
                    float b = 0.055f + horizon * (0.20f + 0.22f * aurora) + zenith * 0.14f * wave;
                    px[y * w + x] = new Color32(
                        (byte)Mathf.Clamp(r * 255f, 0, 255),
                        (byte)Mathf.Clamp(g * 255f, 0, 255),
                        (byte)Mathf.Clamp(b * 255f, 0, 255),
                        255);
                }
            }
            // Delicate soft atmospheric glints instead of blocky single-texel squares
            var rng = new System.Random(2026);
            for (int s = 0; s < 140; s++)
            {
                int cx = rng.Next(2, w - 2);
                int cy = rng.Next(48, h - 48);
                byte boost = (byte)rng.Next(65, 130);
                for (int dy = -1; dy <= 1; dy++)
                {
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        float falloff = (dx == 0 && dy == 0) ? 1f : 0.35f;
                        int idx = (cy + dy) * w + (cx + dx);
                        px[idx].r = (byte)Mathf.Min(255, px[idx].r + (int)(boost * falloff * 0.85f));
                        px[idx].g = (byte)Mathf.Min(255, px[idx].g + (int)(boost * falloff * 0.95f));
                        px[idx].b = (byte)Mathf.Min(255, px[idx].b + (int)(boost * falloff));
                    }
                }
            }
            _nebula360Tex.SetPixels32(px);
            _nebula360Tex.Apply(false, true);
        }

        private void RefreshBackdropVisibility()
        {
            bool liveCam = _passthroughEnabled && !_cinemaDimmed && _rearWebCam != null;
            if (_passthroughQuad != null)
            {
                _passthroughQuad.SetActive(liveCam);
            }

            if (_domeSphere == null || _domeMat == null) return;
            if (liveCam)
            {
                _domeSphere.SetActive(false);
                return;
            }

            if (_domeMode == DomeSourceMode.DarkTheaterVoid || _cinemaDimmed)
            {
                _domeSphere.SetActive(false);
                if (_domeBtnLabel != null) _domeBtnLabel.text = "Void";
                return;
            }

            _domeSphere.SetActive(true);
            if (_domeMode == DomeSourceMode.MediaPlayer360Video && _mediaVideoTexture != null)
            {
                _domeMat.mainTexture = _mediaVideoTexture;
                if (_domeMat.HasProperty("_BaseMap")) _domeMat.SetTexture("_BaseMap", _mediaVideoTexture);
                if (_domeBtnLabel != null) _domeBtnLabel.text = "360 Vid";
            }
            else
            {
                _domeMat.mainTexture = _nebula360Tex;
                if (_domeMat.HasProperty("_BaseMap")) _domeMat.SetTexture("_BaseMap", _nebula360Tex);
                if (_domeBtnLabel != null) _domeBtnLabel.text = "Nebula";
            }
        }

        private void CreateSbsDistortionOverlay()
        {
            _vrOverlayCanvas = new GameObject("StereoSbsOverlay", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
            _vrOverlayCanvas.transform.SetParent(transform, false);
            var canvas = _vrOverlayCanvas.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 80;

            var scaler = _vrOverlayCanvas.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            Shader shader = Resources.Load<Shader>("Nexora/NexoraVrLensDistortion") ?? Shader.Find("NEXORA/VrBarrelDistortion") ?? Shader.Find("UI/Default");
            _leftLensMat = new Material(shader);
            _rightLensMat = new Material(shader);

            var leftGo = WindowChromeFactory.CreateUIObject("LeftEyeViewport", _vrOverlayCanvas.transform);
            var lRt = leftGo.GetComponent<RectTransform>();
            lRt.anchorMin = new Vector2(0f, 0f);
            lRt.anchorMax = new Vector2(0.5f, 1f);
            lRt.offsetMin = Vector2.zero;
            lRt.offsetMax = Vector2.zero;
            var leftRaw = leftGo.AddComponent<RawImage>();
            leftRaw.texture = _leftEyeRt;
            leftRaw.material = _leftLensMat;
            leftRaw.raycastTarget = false;

            var rightGo = WindowChromeFactory.CreateUIObject("RightEyeViewport", _vrOverlayCanvas.transform);
            var rRt = rightGo.GetComponent<RectTransform>();
            rRt.anchorMin = new Vector2(0.5f, 0f);
            rRt.anchorMax = new Vector2(1f, 1f);
            rRt.offsetMin = Vector2.zero;
            rRt.offsetMax = Vector2.zero;
            var rightRaw = rightGo.AddComponent<RawImage>();
            rightRaw.texture = _rightEyeRt;
            rightRaw.material = _rightLensMat;
            rightRaw.raycastTarget = false;

            var divider = WindowChromeFactory.CreateUIObject("StereoDivider", _vrOverlayCanvas.transform);
            var dRt = divider.GetComponent<RectTransform>();
            dRt.anchorMin = new Vector2(0.5f, 0f);
            dRt.anchorMax = new Vector2(0.5f, 1f);
            dRt.sizeDelta = new Vector2(4f, 0f);
            var dImg = divider.AddComponent<UnityEngine.UI.Image>();
            dImg.color = new Color(0.01f, 0.015f, 0.03f, 0.98f);
            dImg.raycastTarget = false;

            _leftGazeDot = CreateEyeReticle(leftGo.transform, "LeftGazeDot");
            _rightGazeDot = CreateEyeReticle(rightGo.transform, "RightGazeDot");

            // Unobtrusive top auto-fading Headset Notice Banner
            _safetyBanner = WindowChromeFactory.CreateUIObject("VrSafetyNotice", _vrOverlayCanvas.transform);
            var sRt = _safetyBanner.GetComponent<RectTransform>();
            sRt.anchorMin = new Vector2(0.18f, 1f); sRt.anchorMax = new Vector2(0.82f, 1f); sRt.pivot = new Vector2(0.5f, 1f);
            sRt.offsetMin = new Vector2(0f, -52f); sRt.offsetMax = new Vector2(0f, -10f);
            var sBg = _safetyBanner.AddComponent<UnityEngine.UI.Image>();
            sBg.sprite = _sprites.GlassPill; sBg.type = UnityEngine.UI.Image.Type.Sliced;
            sBg.color = new Color(0.06f, 0.09f, 0.19f, 0.90f);
            var sTmp = WindowChromeFactory.CreateTMP("SafetyText", _safetyBanner.transform,
                "NEXORA XR Headset Mode · Insert phone into VR viewer · Use Air Hand Gestures",
                12, FontStyles.Bold, NexoraTheme.AccentCyan, TextAlignmentOptions.Center);
            WindowChromeFactory.StretchFull(sTmp.gameObject, new Vector2(18f, 0f), new Vector2(-18f, 0f));
            sTmp.raycastTarget = false;

            // Compact bottom touch-recovery strip (thin, low-profile, zero interference with binocular lenses)
            var bar = WindowChromeFactory.CreateUIObject("VrControlBar", _vrOverlayCanvas.transform);
            var bRt = bar.GetComponent<RectTransform>();
            bRt.anchorMin = new Vector2(0.24f, 0f);
            bRt.anchorMax = new Vector2(0.76f, 0f);
            bRt.pivot = new Vector2(0.5f, 0f);
            bRt.offsetMin = new Vector2(0f, 8f);
            bRt.offsetMax = new Vector2(0f, 44f);

            var bg = bar.AddComponent<UnityEngine.UI.Image>();
            bg.sprite = _sprites.GlassPill;
            bg.type = UnityEngine.UI.Image.Type.Sliced;
            bg.color = new Color(0.04f, 0.06f, 0.12f, 0.72f);

            var hlg = bar.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 6f;
            hlg.padding = new RectOffset(10, 10, 4, 4);
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;

            _statusBadge = WindowChromeFactory.CreateTMP("VrBadge", bar.transform, "MR Headset", 11, FontStyles.Bold, NexoraTheme.AccentCyan, TextAlignmentOptions.Center);
            _statusBadge.raycastTarget = false;

            WindowChromeFactory.CreateGlassButton(bar.transform, _sprites, _audio, "VrRecenterBtn", "Recenter", NexoraTheme.ButtonNormal, 11, RecenterHeadOrientation);
            var passBtn = WindowChromeFactory.CreateGlassButton(bar.transform, _sprites, _audio, "VrPassBtn", "Passthrough", NexoraTheme.ButtonNormal, 11, () => SetPassthroughEnabled(!_passthroughEnabled));
            _passBtnLabel = passBtn.GetComponentInChildren<TextMeshProUGUI>();
            var profBtn = WindowChromeFactory.CreateGlassButton(bar.transform, _sprites, _audio, "VrProfileBtn", "CardboardV2", NexoraTheme.ButtonNormal, 11, CycleViewerProfile);
            _profileBtnLabel = profBtn.GetComponentInChildren<TextMeshProUGUI>();
            var domeBtn = WindowChromeFactory.CreateGlassButton(bar.transform, _sprites, _audio, "VrDomeBtn", "Nebula", NexoraTheme.ButtonNormal, 11, CycleDomeMode);
            _domeBtnLabel = domeBtn.GetComponentInChildren<TextMeshProUGUI>();

            var ipdBtn = WindowChromeFactory.CreateGlassButton(bar.transform, _sprites, _audio, "IpdValBtn", $"IPD {IpdMillimeters:0}", NexoraTheme.ButtonNormal, 11, () => SetIpdMillimeters(IpdMillimeters >= 70f ? 56f : IpdMillimeters + 3f));
            _ipdBadge = ipdBtn.GetComponentInChildren<TextMeshProUGUI>();
            var k1Btn = WindowChromeFactory.CreateGlassButton(bar.transform, _sprites, _audio, "LensValBtn", $"K1 {_distortionK1:0.00}", NexoraTheme.ButtonNormal, 11, () => SetDistortionK1(_distortionK1 >= 0.34f ? 0.0f : _distortionK1 + 0.06f));
            _distBadge = k1Btn.GetComponentInChildren<TextMeshProUGUI>();

            WindowChromeFactory.CreateGlassButton(bar.transform, _sprites, _audio, "ExitVrBtn", "Handheld AR", new Color(0.54f, 0.22f, 0.34f, 0.90f), 11, () => SetVrActive(false));
        }

        private void UpdateModeStatusLabels()
        {
            if (_statusBadge != null)
            {
                _statusBadge.text = _passthroughEnabled
                    ? (IsPassthroughLive ? "Headset MR" : "Headset (NoCam)")
                    : "Immersive VR";
            }
            if (_passBtnLabel != null) _passBtnLabel.text = _passthroughEnabled ? "Pass: ON" : "Pass: VR";
            if (_profileBtnLabel != null) _profileBtnLabel.text = _viewerProfile.ToString();
        }

        private UnityEngine.UI.Image CreateEyeReticle(Transform parent, string reticleName)
        {
            var go = WindowChromeFactory.CreateUIObject(reticleName, parent);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(8f, 8f);
            var img = go.AddComponent<UnityEngine.UI.Image>();
            if (_sprites != null) img.sprite = _sprites.Circle;
            img.color = new Color(0.75f, 0.90f, 1f, 0.50f);
            img.raycastTarget = false;
            return img;
        }

        private void ApplyLensAndIpdSettings()
        {
            if (_centerRayCam != null) _centerRayCam.fieldOfView = _fovDegrees;
            if (_leftEyeCam != null)
            {
                _leftEyeCam.fieldOfView = _fovDegrees;
                _leftEyeCam.transform.localPosition = new Vector3(-_ipdMeters * 0.5f, 0f, 0f);
            }
            if (_rightEyeCam != null)
            {
                _rightEyeCam.fieldOfView = _fovDegrees;
                _rightEyeCam.transform.localPosition = new Vector3(_ipdMeters * 0.5f, 0f, 0f);
            }

            if (_leftLensMat != null)
            {
                _leftLensMat.SetFloat("_K1", _distortionK1);
                _leftLensMat.SetFloat("_K2", _distortionK2);
                _leftLensMat.SetFloat("_Zoom", _displayZoom);
            }
            if (_rightLensMat != null)
            {
                _rightLensMat.SetFloat("_K1", _distortionK1);
                _rightLensMat.SetFloat("_K2", _distortionK2);
                _rightLensMat.SetFloat("_Zoom", _displayZoom);
            }

            if (_ipdBadge != null) _ipdBadge.text = $"IPD {IpdMillimeters:0}";
            if (_distBadge != null) _distBadge.text = $"K1 {_distortionK1:0.00}";
            UpdatePassthroughVisualParams();
        }

        private void OnDestroy()
        {
            if (_cameraProvider != null) _cameraProvider.RearPassthroughTextureChanged -= OnRearPassthroughTextureChanged;
            if (_leftEyeRt != null) { _leftEyeRt.Release(); Destroy(_leftEyeRt); }
            if (_rightEyeRt != null) { _rightEyeRt.Release(); Destroy(_rightEyeRt); }
            if (_nebula360Tex != null) Destroy(_nebula360Tex);
            if (_domeMat != null) Destroy(_domeMat);
            if (_passthroughMat != null) Destroy(_passthroughMat);
            if (_leftLensMat != null) Destroy(_leftLensMat);
            if (_rightLensMat != null) Destroy(_rightLensMat);
        }
    }
}
