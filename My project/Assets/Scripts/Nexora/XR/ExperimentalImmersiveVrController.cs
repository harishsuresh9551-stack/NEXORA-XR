using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using TMPro;
using Nexora.Core;
using Nexora.UI;

namespace Nexora.XR
{
    /// <summary>
    /// Optional experimental stereoscopic split-screen VR and 360-degree Cinema mode.
    /// Keeps handheld AR as default; disables monocular AR background while active and renders true
    /// stereo parallax cameras through an adjustable barrel-distortion shader with IMU head tracking.
    /// </summary>
    public sealed class ExperimentalImmersiveVrController : MonoBehaviour
    {
        public enum DomeSourceMode
        {
            DeepSpaceNebula360,
            MediaPlayer360Video,
            DarkTheaterVoid
        }

        private const int EyeWidth = 960;
        private const int EyeHeight = 1080;

        private Camera _arMainCamera;
        private Transform _spatialHub;
        private Texture _mediaVideoTexture;
        private ProceduralGlassSprites _sprites;
        private NexoraAudioSynth _audio;

        private GameObject _vrRoot;
        private Transform _headPivot;
        private Camera _leftEyeCam;
        private Camera _rightEyeCam;
        private RenderTexture _leftEyeRt;
        private RenderTexture _rightEyeRt;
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
        private GameObject _safetyBanner;
        private UnityEngine.UI.Image _leftGazeDot;
        private UnityEngine.UI.Image _rightGazeDot;
        private UnityEngine.UI.Button _gazeTargetBtn;
        private float _gazeDwellTimer;
        private readonly System.Collections.Generic.List<UnityEngine.EventSystems.RaycastResult> _gazeHits = new System.Collections.Generic.List<UnityEngine.EventSystems.RaycastResult>(6);
        private UnityEngine.EventSystems.PointerEventData _gazePtr;

        private bool _isVrActive;
        private DomeSourceMode _domeMode = DomeSourceMode.DeepSpaceNebula360;
        private float _ipdMeters;
        private float _distortionK1;
        private float _yawOffsetDeg;
        private float _editorPitch;
        private float _editorYaw;
        private Action _onExitVr;

        public bool IsVrActive => _isVrActive;
        public float IpdMillimeters => _ipdMeters * 1000f;
        public float DistortionK1 => _distortionK1;
        public DomeSourceMode ActiveDomeMode => _domeMode;
        public bool HasHardwareGyro => AttitudeSensor.current != null || SystemInfo.supportsGyroscope;

        public void Configure(
            Camera arMainCam,
            Transform hub,
            Texture mediaTexture,
            ProceduralGlassSprites sprites,
            NexoraAudioSynth audio,
            Action onExitVr = null)
        {
            _arMainCamera = arMainCam != null ? arMainCam : Camera.main;
            _spatialHub = hub;
            _mediaVideoTexture = mediaTexture;
            _sprites = sprites;
            _audio = audio;
            _onExitVr = onExitVr;

            _ipdMeters = NexoraTheme.DefaultVrIpdMm * 0.001f;
            _distortionK1 = NexoraTheme.DefaultVrDistortionK1;
        }

        public void ToggleVrMode()
        {
            SetVrActive(!_isVrActive);
        }

        public void SetVrActive(bool active)
        {
            if (_isVrActive == active) return;
            _isVrActive = active;

            if (active)
            {
                EnsureVrRigCreated();
                EnableGyroSensors(true);
                if (_arMainCamera != null) _arMainCamera.enabled = false;
                _vrRoot.SetActive(true);
                _vrOverlayCanvas.SetActive(true);
                if (_safetyBanner != null) _safetyBanner.SetActive(true);
                RecenterHeadOrientation();
                ApplyLensAndIpdSettings();
                RefreshDomeTexture();
            }
            else
            {
                if (_vrRoot != null) _vrRoot.SetActive(false);
                if (_vrOverlayCanvas != null) _vrOverlayCanvas.SetActive(false);
                if (_arMainCamera != null) _arMainCamera.enabled = true;
                _onExitVr?.Invoke();
            }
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
            _distortionK1 = Mathf.Clamp(k1, 0.0f, 0.50f);
            PlayerPrefs.SetFloat(NexoraTheme.PrefVrDistortionK1, _distortionK1);
            PlayerPrefs.Save();
            ApplyLensAndIpdSettings();
        }

        public void CycleDomeMode()
        {
            _domeMode = (DomeSourceMode)(((int)_domeMode + 1) % 3);
            RefreshDomeTexture();
        }

        public void RecenterHeadOrientation()
        {
            if (TrySampleRawDeviceAttitude(out Quaternion q))
            {
                _yawOffsetDeg = q.eulerAngles.y;
            }
            _editorYaw = 0f;
            _editorPitch = 0f;
        }

        private void Update()
        {
            if (!_isVrActive || _headPivot == null) return;

            if (TrySampleRawDeviceAttitude(out Quaternion rawAttitude))
            {
                Quaternion adjusted = Quaternion.Euler(0f, -_yawOffsetDeg, 0f) * rawAttitude;
                _headPivot.localRotation = Quaternion.Slerp(_headPivot.localRotation, adjusted, Mathf.Min(1f, Time.unscaledDeltaTime * 22f));
            }
            else
            {
                // Clean pointer look fallback in Editor when IMU hardware is absent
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

            UpdateHeadGazeSelection();
        }

        private void UpdateHeadGazeSelection()
        {
            if (_headPivot == null || _leftEyeCam == null || UnityEngine.EventSystems.EventSystem.current == null) return;
            Vector3 centerOrigin = _headPivot.position;
            Vector3 forwardPoint = centerOrigin + _headPivot.forward * 1.45f;
            Vector3 screenPt = _leftEyeCam.WorldToScreenPoint(forwardPoint);
            if (screenPt.z <= 0.1f) { _gazeTargetBtn = null; _gazeDwellTimer = 0f; UpdateGazeVisual(0f); return; }

            // Map left-eye texture coords onto world screen canvas coords if raycast hits a button in 3D view
            _gazePtr ??= new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current);
            _gazePtr.position = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            _gazeHits.Clear();

            Ray gazeRay = new Ray(centerOrigin, _headPivot.forward);
            UnityEngine.UI.Button nextBtn = null;
            if (Physics.Raycast(gazeRay, out RaycastHit hit, 8f))
            {
                // Project world hit to buttons inside hit spatial window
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
                    _gazeDwellTimer = -0.6f; // refractory delay after dwell click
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
                    // Remap Android device attitude quaternion into Unity landscape forward space
                    attitude = Quaternion.Euler(90f, 0f, 0f) * new Quaternion(q.x, q.y, -q.z, -q.w);
                    return true;
                }
            }
            return false;
        }

        private void EnableGyroSensors(bool enable)
        {
            if (AttitudeSensor.current != null)
            {
                if (enable) InputSystem.EnableDevice(AttitudeSensor.current);
            }
        }

        private void EnsureVrRigCreated()
        {
            if (_vrRoot != null) return;

            _vrRoot = new GameObject("NexoraExperimentalVrRig");
            if (_arMainCamera != null)
            {
                _vrRoot.transform.position = _arMainCamera.transform.position;
            }

            _headPivot = new GameObject("StereoHeadPivot").transform;
            _headPivot.SetParent(_vrRoot.transform, false);

            _leftEyeRt = new RenderTexture(EyeWidth, EyeHeight, 24, RenderTextureFormat.ARGB32) { name = "VrLeftEyeRT" };
            _leftEyeRt.Create();
            _rightEyeRt = new RenderTexture(EyeWidth, EyeHeight, 24, RenderTextureFormat.ARGB32) { name = "VrRightEyeRT" };
            _rightEyeRt.Create();

            _leftEyeCam = CreateStereoEyeCamera("VrLeftEyeCamera", _leftEyeRt, new Vector3(-_ipdMeters * 0.5f, 0f, 0f));
            _rightEyeCam = CreateStereoEyeCamera("VrRightEyeCamera", _rightEyeRt, new Vector3(_ipdMeters * 0.5f, 0f, 0f));

            Create360EquirectangularDome();
            CreateSbsDistortionOverlay();
        }

        private Camera CreateStereoEyeCamera(string name, RenderTexture targetRt, Vector3 localOffset)
        {
            var go = new GameObject(name, typeof(Camera), typeof(UniversalAdditionalCameraData));
            go.transform.SetParent(_headPivot, false);
            go.transform.localPosition = localOffset;

            var cam = go.GetComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.01f, 0.015f, 0.04f, 1f);
            cam.fieldOfView = 84f;
            cam.nearClipPlane = 0.08f;
            cam.farClipPlane = 120f;
            cam.targetTexture = targetRt;

            var urp = go.GetComponent<UniversalAdditionalCameraData>();
            urp.renderPostProcessing = false;
            urp.antialiasing = AntialiasingMode.None;
            return cam;
        }

        private void Create360EquirectangularDome()
        {
            _domeSphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            _domeSphere.name = "Equirectangular360Dome";
            _domeSphere.transform.SetParent(_vrRoot.transform, false);
            _domeSphere.transform.localScale = Vector3.one * 38f;
            Destroy(_domeSphere.GetComponent<Collider>());

            // Invert triangle winding so equirectangular interior renders inward seamlessly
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
            const int w = 512;
            const int h = 256;
            _nebula360Tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat };
            var px = new Color32[w * h];
            var rng = new System.Random(2026);
            for (int y = 0; y < h; y++)
            {
                float ny = y / (float)h;
                float horizon = Mathf.Exp(-Mathf.Abs(ny - 0.5f) * 6.5f);
                for (int x = 0; x < w; x++)
                {
                    float nx = x / (float)w;
                    float aurora = 0.5f + 0.5f * Mathf.Sin(nx * Mathf.PI * 6f + ny * 8f);
                    float r = 0.02f + horizon * (0.08f + 0.10f * aurora);
                    float g = 0.03f + horizon * (0.12f + 0.22f * aurora);
                    float b = 0.08f + horizon * (0.28f + 0.28f * aurora);
                    if (rng.NextDouble() > 0.9965)
                    {
                        r = 0.9f; g = 0.95f; b = 1f;
                    }
                    px[y * w + x] = new Color32(
                        (byte)Mathf.Clamp(r * 255f, 0, 255),
                        (byte)Mathf.Clamp(g * 255f, 0, 255),
                        (byte)Mathf.Clamp(b * 255f, 0, 255),
                        255);
                }
            }
            _nebula360Tex.SetPixels32(px);
            _nebula360Tex.Apply(false, true);
        }

        private void RefreshDomeTexture()
        {
            if (_domeSphere == null || _domeMat == null) return;
            if (_domeMode == DomeSourceMode.DarkTheaterVoid)
            {
                _domeSphere.SetActive(false);
                if (_domeBtnLabel != null) _domeBtnLabel.text = "Dome: Cinema Void";
                return;
            }

            _domeSphere.SetActive(true);
            if (_domeMode == DomeSourceMode.MediaPlayer360Video && _mediaVideoTexture != null)
            {
                _domeMat.mainTexture = _mediaVideoTexture;
                if (_domeBtnLabel != null) _domeBtnLabel.text = "Dome: 360 Media";
            }
            else
            {
                _domeMat.mainTexture = _nebula360Tex;
                if (_domeBtnLabel != null) _domeBtnLabel.text = "Dome: 360 Nebula";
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

            Shader shader = Shader.Find("NEXORA/VrBarrelDistortion") ?? Shader.Find("UI/Default");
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

            // Center Eye Divider
            var divider = WindowChromeFactory.CreateUIObject("StereoDivider", _vrOverlayCanvas.transform);
            var dRt = divider.GetComponent<RectTransform>();
            dRt.anchorMin = new Vector2(0.5f, 0f);
            dRt.anchorMax = new Vector2(0.5f, 1f);
            dRt.sizeDelta = new Vector2(4f, 0f);
            var dImg = divider.AddComponent<UnityEngine.UI.Image>();
            dImg.color = new Color(0.02f, 0.03f, 0.06f, 0.95f);
            dImg.raycastTarget = false;

            // Stereoscopic Gaze Reticle Dots (center of each eye viewport)
            _leftGazeDot = CreateEyeReticle(leftGo.transform, "LeftGazeDot");
            _rightGazeDot = CreateEyeReticle(rightGo.transform, "RightGazeDot");

            // Seated-Use VR Safety Notice Banner
            _safetyBanner = WindowChromeFactory.CreateUIObject("VrSafetyNotice", _vrOverlayCanvas.transform);
            var sRt = _safetyBanner.GetComponent<RectTransform>();
            sRt.anchorMin = new Vector2(0.18f, 1f); sRt.anchorMax = new Vector2(0.82f, 1f); sRt.pivot = new Vector2(0.5f, 1f);
            sRt.offsetMin = new Vector2(0f, -58f); sRt.offsetMax = new Vector2(0f, -12f);
            var sBg = _safetyBanner.AddComponent<UnityEngine.UI.Image>();
            sBg.sprite = _sprites.GlassPill; sBg.type = UnityEngine.UI.Image.Type.Sliced;
            sBg.color = new Color(0.08f, 0.11f, 0.22f, 0.88f);
            var sTmp = WindowChromeFactory.CreateTMP("SafetyText", _safetyBanner.transform,
                "Experimental SBS VR Mode · Seated use recommended · Remain aware of your surroundings · Gaze-hold to click",
                12, FontStyles.Bold, NexoraTheme.AccentAmber, TextAlignmentOptions.MidlineLeft);
            WindowChromeFactory.StretchFull(sTmp.gameObject, new Vector2(18f, 0f), new Vector2(-104f, 0f));
            sTmp.raycastTarget = false;
            var dismissBtn = WindowChromeFactory.CreateGlassButton(_safetyBanner.transform, _sprites, _audio, "DismissSafety", "OK", NexoraTheme.ButtonNormal, 12, () => _safetyBanner.SetActive(false));
            var dBtnRt = dismissBtn.GetComponent<RectTransform>();
            dBtnRt.anchorMin = new Vector2(1f, 0.5f); dBtnRt.anchorMax = new Vector2(1f, 0.5f); dBtnRt.pivot = new Vector2(1f, 0.5f);
            dBtnRt.anchoredPosition = new Vector2(-12f, 0f); dBtnRt.sizeDelta = new Vector2(76f, 30f);

            // Bottom VR Controls Dock
            var bar = WindowChromeFactory.CreateUIObject("VrControlBar", _vrOverlayCanvas.transform);
            var bRt = bar.GetComponent<RectTransform>();
            bRt.anchorMin = new Vector2(0.12f, 0f);
            bRt.anchorMax = new Vector2(0.88f, 0f);
            bRt.pivot = new Vector2(0.5f, 0f);
            bRt.offsetMin = new Vector2(0f, 14f);
            bRt.offsetMax = new Vector2(0f, 68f);

            var bg = bar.AddComponent<UnityEngine.UI.Image>();
            bg.sprite = _sprites.GlassPill;
            bg.type = UnityEngine.UI.Image.Type.Sliced;
            bg.color = NexoraTheme.GlassDockBase;

            var hlg = bar.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 8f;
            hlg.padding = new RectOffset(14, 14, 8, 8);
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;

            _statusBadge = WindowChromeFactory.CreateTMP("VrBadge", bar.transform, HasHardwareGyro ? "SBS VR · Gyro Active" : "SBS VR · Editor Look", 14, FontStyles.Bold, NexoraTheme.AccentCyan, TextAlignmentOptions.Center);
            _statusBadge.raycastTarget = false;

            WindowChromeFactory.CreateGlassButton(bar.transform, _sprites, _audio, "VrRecenterBtn", "Recenter", NexoraTheme.ButtonNormal, 14, RecenterHeadOrientation);
            var domeBtn = WindowChromeFactory.CreateGlassButton(bar.transform, _sprites, _audio, "VrDomeBtn", "Dome: 360 Nebula", NexoraTheme.ButtonNormal, 13, CycleDomeMode);
            _domeBtnLabel = domeBtn.GetComponentInChildren<TextMeshProUGUI>();

            var ipdM = WindowChromeFactory.CreateGlassButton(bar.transform, _sprites, _audio, "IpdMinus", "IPD-", NexoraTheme.ButtonNormal, 13, () => SetIpdMillimeters(IpdMillimeters - 2f));
            _ipdBadge = WindowChromeFactory.CreateTMP("IpdVal", bar.transform, $"IPD {IpdMillimeters:0}mm", 13, FontStyles.Bold, NexoraTheme.TextPrimary, TextAlignmentOptions.Center);
            _ipdBadge.raycastTarget = false;
            WindowChromeFactory.CreateGlassButton(bar.transform, _sprites, _audio, "IpdPlus", "IPD+", NexoraTheme.ButtonNormal, 13, () => SetIpdMillimeters(IpdMillimeters + 2f));
            _ = ipdM;

            WindowChromeFactory.CreateGlassButton(bar.transform, _sprites, _audio, "DistMinus", "Lens-", NexoraTheme.ButtonNormal, 13, () => SetDistortionK1(_distortionK1 - 0.04f));
            _distBadge = WindowChromeFactory.CreateTMP("DistVal", bar.transform, $"K1 {_distortionK1:0.00}", 13, FontStyles.Bold, NexoraTheme.TextPrimary, TextAlignmentOptions.Center);
            _distBadge.raycastTarget = false;
            WindowChromeFactory.CreateGlassButton(bar.transform, _sprites, _audio, "DistPlus", "Lens+", NexoraTheme.ButtonNormal, 13, () => SetDistortionK1(_distortionK1 + 0.04f));

            WindowChromeFactory.CreateGlassButton(bar.transform, _sprites, _audio, "ExitVrBtn", "Exit VR -> AR", new Color(0.62f, 0.20f, 0.28f, 0.94f), 14, () => SetVrActive(false));
        }

        private UnityEngine.UI.Image CreateEyeReticle(Transform parent, string name)
        {
            var go = WindowChromeFactory.CreateUIObject(name, parent);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(10f, 10f);
            var img = go.AddComponent<UnityEngine.UI.Image>();
            if (_sprites != null) img.sprite = _sprites.Circle;
            img.color = new Color(0.75f, 0.90f, 1f, 0.55f);
            img.raycastTarget = false;
            return img;
        }

        private void ApplyLensAndIpdSettings()
        {
            if (_leftEyeCam != null) _leftEyeCam.transform.localPosition = new Vector3(-_ipdMeters * 0.5f, 0f, 0f);
            if (_rightEyeCam != null) _rightEyeCam.transform.localPosition = new Vector3(_ipdMeters * 0.5f, 0f, 0f);

            if (_leftLensMat != null) _leftLensMat.SetFloat("_K1", _distortionK1);
            if (_rightLensMat != null) _rightLensMat.SetFloat("_K1", _distortionK1);

            if (_ipdBadge != null) _ipdBadge.text = $"IPD {IpdMillimeters:0}mm";
            if (_distBadge != null) _distBadge.text = $"K1 {_distortionK1:0.00}";
        }

        private void OnDestroy()
        {
            if (_leftEyeRt != null) { _leftEyeRt.Release(); Destroy(_leftEyeRt); }
            if (_rightEyeRt != null) { _rightEyeRt.Release(); Destroy(_rightEyeRt); }
            if (_nebula360Tex != null) Destroy(_nebula360Tex);
            if (_domeMat != null) Destroy(_domeMat);
            if (_leftLensMat != null) Destroy(_leftLensMat);
            if (_rightLensMat != null) Destroy(_rightLensMat);
        }
    }
}
