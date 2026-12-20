using System;
using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine.Android;
#endif

namespace Nexora.XR
{
    /// <summary>
    /// Coordinates ARCore/ARFoundation 6DoF session state, camera feed, horizontal/vertical plane detection,
    /// world-space anchors, tracking recovery guidance, and graceful fallback on unsupported devices.
    /// </summary>
    public sealed class NexoraAREnvironment : MonoBehaviour
    {
        [Header("XR Components")]
        [SerializeField] private ARSession arSession;
        [SerializeField] private XROrigin xrOrigin;
        [SerializeField] private ARCameraManager cameraManager;
        [SerializeField] private ARCameraBackground cameraBackground;
        [SerializeField] private ARPlaneManager planeManager;
        [SerializeField] private ARAnchorManager anchorManager;
        [SerializeField] private ARRaycastManager raycastManager;
        [SerializeField] private AROcclusionManager occlusionManager;
        [SerializeField] private Light sceneLight;

        [Header("Workspace Root")]
        [SerializeField] private Transform workspaceRoot;
        [SerializeField] private float defaultWorkspaceDistance = 1.75f;
        [SerializeField] private float workspaceEyeOffsetY = -0.02f;
        [SerializeField] private bool useSceneDefaultOperatingMode;
        [SerializeField] private Core.NexoraOperatingMode sceneDefaultOperatingMode = Core.NexoraOperatingMode.HeadsetMixedReality;

        private readonly List<ARRaycastHit> _raycastHits = new List<ARRaycastHit>(8);
        private ARAnchor _workspaceAnchor;
        private GameObject _reticleGo;
        private LineRenderer _reticleRing;
        private Material _reticleMat;
        private Pose _lastSurfaceHitPose;
        private ARPlane _lastHitPlane;
        private bool _hasSurfaceHit;
        private bool _hasInitialPlacement;
        private bool _planesVisible = true;
        private bool _snapToSurfaces;
        private bool _cameraPermissionRequested;
        private bool _cameraPermissionGranted = true;
        private int _horizontalPlaneCount;
        private int _verticalPlaneCount;
        private int _anchorCount;
        private float _fallbackYaw;
        private float _fallbackPitch;
        private float _estimatedBrightness = 1.0f;
        private float _estimatedColorTempKelvin = 6500f;
        private float _reticleCheckTimer;
        private Core.NexoraOperatingMode _operatingMode = Core.NexoraOperatingMode.HandheldAr;

        public ARSessionState SessionState => ARSession.state;
        public NotTrackingReason NotTrackingReason => ARSession.notTrackingReason;
        public Core.NexoraOperatingMode ActiveOperatingMode => _operatingMode;
        public bool IsDeskMode => _operatingMode == Core.NexoraOperatingMode.DeskMode;
        public bool IsHeadsetMode => _operatingMode == Core.NexoraOperatingMode.HeadsetMixedReality || _operatingMode == Core.NexoraOperatingMode.ImmersiveVr;
        public bool IsTracking => _operatingMode == Core.NexoraOperatingMode.HandheldAr && ARSession.state == ARSessionState.SessionTracking;
        public bool IsUnsupportedFallback =>
            Application.isEditor ||
            _operatingMode != Core.NexoraOperatingMode.HandheldAr ||
            ARSession.state == ARSessionState.Unsupported ||
            ARSession.state == ARSessionState.None ||
            !_cameraPermissionGranted;
        public bool CameraPermissionGranted => _cameraPermissionGranted;
        public int HorizontalPlaneCount => _horizontalPlaneCount;
        public int VerticalPlaneCount => _verticalPlaneCount;
        public int AnchorCount => _anchorCount;
        public float EstimatedAmbientBrightness => _estimatedBrightness;
        public float EstimatedColorTemperature => _estimatedColorTempKelvin;
        public bool HasEnvironmentDepthSupport =>
            occlusionManager != null && occlusionManager.descriptor != null &&
            occlusionManager.descriptor.environmentDepthImageSupported == Supported.Supported;
        public bool IsDepthOcclusionEnabled => occlusionManager != null && occlusionManager.enabled &&
            occlusionManager.requestedEnvironmentDepthMode != EnvironmentDepthMode.Disabled;
        public Camera MainCamera => xrOrigin != null && xrOrigin.Camera != null ? xrOrigin.Camera : Camera.main;

        public event Action StateUpdated;
        public event Action<bool> DeskModeChanged;
        public event Action<Core.NexoraOperatingMode> OperatingModeChanged;

        private void Awake()
        {
            _operatingMode = useSceneDefaultOperatingMode ? sceneDefaultOperatingMode : Core.NexoraTheme.DefaultPrimaryOperatingMode;
            ResolveReferences();
            ConfigureCameraAndSubsystems();
            BuildSurfaceReticle();
        }

        private void OnEnable()
        {
            ARSession.stateChanged += OnARSessionStateChanged;
            if (cameraManager != null) cameraManager.frameReceived += OnCameraFrameLightEstimation;
            if (planeManager != null) planeManager.trackablesChanged.AddListener(OnPlanesChanged);
            if (anchorManager != null) anchorManager.trackablesChanged.AddListener(OnAnchorsChanged);
        }

        private void Start()
        {
            RequestCameraPermissionIfNeeded();
            ApplyOperatingModeInternal(_operatingMode, notify: true);
            if (workspaceRoot != null && !_hasInitialPlacement)
            {
                PlaceWorkspaceInFrontOfCamera(tryAnchor: false, markInitial: _operatingMode != Core.NexoraOperatingMode.HandheldAr);
            }
            UpdateFallbackCameraBackdrop();
            StateUpdated?.Invoke();
        }

        private void OnDisable()
        {
            ARSession.stateChanged -= OnARSessionStateChanged;
            if (cameraManager != null) cameraManager.frameReceived -= OnCameraFrameLightEstimation;
            if (planeManager != null) planeManager.trackablesChanged.RemoveListener(OnPlanesChanged);
            if (anchorManager != null) anchorManager.trackablesChanged.RemoveListener(OnAnchorsChanged);
        }

        private void OnApplicationPause(bool paused)
        {
            if (!paused)
            {
                OnAppResumed();
            }
        }

        public void OnAppResumed()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            _cameraPermissionGranted = Permission.HasUserAuthorizedPermission(Permission.Camera);
#endif
            if (_operatingMode != Core.NexoraOperatingMode.HandheldAr)
            {
                ApplyOperatingModeInternal(_operatingMode, notify: true);
                return;
            }
            ConfigureCameraAndSubsystems();
            UpdateFallbackCameraBackdrop();
            StateUpdated?.Invoke();
        }

        private void Update()
        {
            if (IsUnsupportedFallback)
            {
                if (_reticleGo != null && _reticleGo.activeSelf) _reticleGo.SetActive(false);
                HandleEditorFallbackOrbit();
                return;
            }

            UpdateSurfacePlacementReticle();
        }

        private void OnDestroy()
        {
            if (_reticleMat != null) Destroy(_reticleMat);
            if (_reticleGo != null) Destroy(_reticleGo);
        }

        public void SetReferences(
            ARSession session,
            XROrigin origin,
            ARCameraManager camMgr,
            ARCameraBackground camBg,
            ARPlaneManager planes,
            ARAnchorManager anchors,
            ARRaycastManager raycasts,
            Transform root,
            AROcclusionManager occlusion = null,
            Light dirLight = null)
        {
            arSession = session;
            xrOrigin = origin;
            cameraManager = camMgr;
            cameraBackground = camBg;
            planeManager = planes;
            anchorManager = anchors;
            raycastManager = raycasts;
            workspaceRoot = root;
            if (occlusion != null) occlusionManager = occlusion;
            if (dirLight != null) sceneLight = dirLight;
        }

        public void SetDepthOcclusionEnabled(bool enabled)
        {
            if (occlusionManager == null) return;
            occlusionManager.requestedEnvironmentDepthMode = enabled ? EnvironmentDepthMode.Fastest : EnvironmentDepthMode.Disabled;
            occlusionManager.requestedOcclusionPreferenceMode = enabled ? OcclusionPreferenceMode.PreferEnvironmentOcclusion : OcclusionPreferenceMode.NoOcclusion;
            StateUpdated?.Invoke();
        }

        public float GetTrackingQualityScore()
        {
            if (IsUnsupportedFallback) return 0.25f;
            if (!IsTracking) return 0.45f;
            if (NotTrackingReason != NotTrackingReason.None) return 0.60f;
            int totalPlanes = _horizontalPlaneCount + _verticalPlaneCount;
            float baseScore = 0.78f + Mathf.Min(0.18f, totalPlanes * 0.04f);
            if (_anchorCount > 0) baseScore += 0.04f;
            return Mathf.Clamp01(baseScore);
        }

        private void OnCameraFrameLightEstimation(ARCameraFrameEventArgs args)
        {
            var le = args.lightEstimation;
            if (le.averageBrightness.HasValue)
            {
                _estimatedBrightness = Mathf.Clamp(le.averageBrightness.Value, 0.25f, 1.8f);
                if (sceneLight != null) sceneLight.intensity = Mathf.Lerp(sceneLight.intensity, _estimatedBrightness * 1.15f, 0.25f);
            }
            if (le.averageColorTemperature.HasValue)
            {
                _estimatedColorTempKelvin = Mathf.Clamp(le.averageColorTemperature.Value, 2000f, 10000f);
                if (sceneLight != null) sceneLight.color = Mathf.CorrelatedColorTemperatureToRGB(_estimatedColorTempKelvin);
            }
            if (le.mainLightDirection.HasValue && sceneLight != null && le.mainLightDirection.Value.sqrMagnitude > 0.001f)
            {
                sceneLight.transform.rotation = Quaternion.LookRotation(le.mainLightDirection.Value);
            }
        }

        public void RequestCameraPermissionIfNeeded()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            _cameraPermissionGranted = Permission.HasUserAuthorizedPermission(Permission.Camera);
            if (!_cameraPermissionGranted && !_cameraPermissionRequested)
            {
                _cameraPermissionRequested = true;
                var callbacks = new PermissionCallbacks();
                callbacks.PermissionGranted += _ =>
                {
                    _cameraPermissionGranted = true;
                    ConfigureCameraAndSubsystems();
                    UpdateFallbackCameraBackdrop();
                    StateUpdated?.Invoke();
                };
                callbacks.PermissionDenied += _ =>
                {
                    _cameraPermissionGranted = false;
                    UpdateFallbackCameraBackdrop();
                    StateUpdated?.Invoke();
                };
                Permission.RequestUserPermission(Permission.Camera, callbacks);
            }
#else
            _cameraPermissionGranted = true;
#endif
        }

        public void SetPlaneVisualization(bool visible)
        {
            _planesVisible = visible;
            if (planeManager == null) return;

            bool allowPlanes = _operatingMode == Core.NexoraOperatingMode.HandheldAr;
            planeManager.enabled = allowPlanes && (visible || _snapToSurfaces);
            foreach (var plane in planeManager.trackables)
            {
                var visualizer = plane.GetComponent<ARPlaneVisualizerLite>();
                if (visualizer != null)
                {
                    visualizer.SetVisualizerVisible(allowPlanes && visible);
                }
            }
            StateUpdated?.Invoke();
        }

        public void SetSnapToSurfaces(bool snap)
        {
            _snapToSurfaces = snap;
            if (planeManager != null && snap && _operatingMode == Core.NexoraOperatingMode.HandheldAr)
            {
                planeManager.enabled = true;
            }
        }

        public void SetWorkspaceDistance(float meters)
        {
            defaultWorkspaceDistance = Mathf.Clamp(meters, 0.90f, 2.60f);
            PlaceWorkspaceInFrontOfCamera(tryAnchor: IsTracking);
        }

        public void RecenterWorkspace()
        {
            PlaceWorkspaceInFrontOfCamera(tryAnchor: IsTracking);
        }

        private float GetEffectiveWorkspaceDistance() =>
            (IsHeadsetMode && !PlayerPrefs.HasKey(Core.NexoraTheme.PrefWorkspaceDistance))
                ? 1.32f
                : defaultWorkspaceDistance;

        public void RecenterWorkspaceToHead(Transform headTransform)
        {
            if (headTransform == null || workspaceRoot == null)
            {
                RecenterWorkspace();
                return;
            }
            DetachCurrentAnchor();
            Vector3 flatForward = headTransform.forward;
            flatForward.y = 0f;
            if (flatForward.sqrMagnitude < 0.001f) flatForward = Vector3.forward;
            flatForward.Normalize();
            Vector3 targetPos = headTransform.position + flatForward * GetEffectiveWorkspaceDistance();
            targetPos.y = headTransform.position.y + workspaceEyeOffsetY;
            workspaceRoot.SetPositionAndRotation(targetPos, Quaternion.LookRotation(flatForward, Vector3.up));
            _hasInitialPlacement = true;
        }

        public void RecoverTrackingSession()
        {
            if (arSession != null)
            {
                arSession.Reset();
            }
            RecenterWorkspace();
            StateUpdated?.Invoke();
        }

        public async void DropAnchorAtScreenCenter()
        {
            Camera cam = MainCamera;
            if (cam == null || workspaceRoot == null) return;

            Pose targetPose = ComputeFrontPose(cam, defaultWorkspaceDistance);
            ARPlane targetPlane = null;

            if ((_snapToSurfaces || _hasSurfaceHit) && raycastManager != null && raycastManager.enabled)
            {
                Vector2 center = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
                if (raycastManager.Raycast(center, _raycastHits, TrackableType.PlaneWithinPolygon))
                {
                    Pose hitPose = _raycastHits[0].pose;
                    targetPlane = _raycastHits[0].trackable as ARPlane;
                    Vector3 flatForward = cam.transform.forward;
                    flatForward.y = 0f;
                    if (flatForward.sqrMagnitude < 0.001f) flatForward = Vector3.forward;
                    targetPose = new Pose(
                        hitPose.position + Vector3.up * 0.42f,
                        Quaternion.LookRotation(flatForward.normalized, Vector3.up));
                }
            }

            if (targetPlane != null && anchorManager != null && anchorManager.enabled && IsTracking)
            {
                DetachCurrentAnchor();
                ARAnchor attached = anchorManager.AttachAnchor(targetPlane, targetPose);
                if (attached != null)
                {
                    _workspaceAnchor = attached;
                    workspaceRoot.SetParent(_workspaceAnchor.transform, false);
                    workspaceRoot.localPosition = Vector3.zero;
                    workspaceRoot.localRotation = Quaternion.identity;
                    _hasInitialPlacement = true;
                    StateUpdated?.Invoke();
                    return;
                }
            }

            await AnchorWorkspaceAtPoseAsync(targetPose);
        }

        public void ConfigureSceneDefaultMode(Core.NexoraOperatingMode defaultMode, bool useSceneDefaultOnly = false)
        {
            sceneDefaultOperatingMode = defaultMode;
            useSceneDefaultOperatingMode = useSceneDefaultOnly;
        }

        public void SetOperatingMode(Core.NexoraOperatingMode mode)
        {
            if (_operatingMode == mode) return;
            PlayerPrefs.SetInt(Core.NexoraTheme.PrefPrimaryOperatingMode, (int)mode);
            PlayerPrefs.Save();
            ApplyOperatingModeInternal(mode, notify: true);
        }

        public void SetDeskMode(bool enabled)
        {
            SetOperatingMode(enabled ? Core.NexoraOperatingMode.DeskMode : Core.NexoraOperatingMode.HandheldAr);
        }

        public void ToggleDeskMode() => SetDeskMode(!IsDeskMode);

        private void ApplyOperatingModeInternal(Core.NexoraOperatingMode mode, bool notify)
        {
            _operatingMode = mode;
            bool isAr = mode == Core.NexoraOperatingMode.HandheldAr;

            if (!isAr)
            {
                DetachCurrentAnchor();
                if (_reticleGo != null && _reticleGo.activeSelf) _reticleGo.SetActive(false);
                if (planeManager != null)
                {
                    foreach (var plane in planeManager.trackables)
                    {
                        var vis = plane.GetComponent<ARPlaneVisualizerLite>();
                        if (vis != null) vis.SetVisualizerVisible(false);
                    }
                    planeManager.enabled = false;
                }
                if (anchorManager != null) anchorManager.enabled = false;
                if (raycastManager != null) raycastManager.enabled = false;
                if (cameraBackground != null) cameraBackground.enabled = false;
                if (cameraManager != null) cameraManager.enabled = false;
                if (occlusionManager != null) occlusionManager.enabled = false;
                if (arSession != null)
                {
                    var inputMgr = arSession.GetComponent<ARInputManager>();
                    if (inputMgr != null) inputMgr.enabled = false;
                    arSession.enabled = false;
                }

                Camera cam = MainCamera;
                if (cam != null)
                {
                    var poseDriver = cam.GetComponent<UnityEngine.InputSystem.XR.TrackedPoseDriver>();
                    if (poseDriver != null) poseDriver.enabled = false;
                    cam.transform.localPosition = Vector3.zero;
                    cam.transform.localRotation = Quaternion.identity;
                    _fallbackYaw = 0f;
                    _fallbackPitch = 0f;
                }
                UpdateFallbackCameraBackdrop();
                PlaceWorkspaceInFrontOfCamera(tryAnchor: false);
            }
            else
            {
                // Release WebCamTexture BEFORE re-enabling ARCore rear camera
                if (notify)
                {
                    OperatingModeChanged?.Invoke(mode);
                    DeskModeChanged?.Invoke(false);
                }
                Camera cam = MainCamera;
                if (cam != null)
                {
                    var poseDriver = cam.GetComponent<UnityEngine.InputSystem.XR.TrackedPoseDriver>();
                    if (poseDriver != null) poseDriver.enabled = true;
                }
                if (cameraManager != null) cameraManager.enabled = true;
                if (occlusionManager != null) occlusionManager.enabled = true;
                if (anchorManager != null) anchorManager.enabled = true;
                if (raycastManager != null) raycastManager.enabled = true;
                if (arSession != null)
                {
                    var inputMgr = arSession.GetComponent<ARInputManager>();
                    if (inputMgr != null) inputMgr.enabled = true;
                    arSession.enabled = true;
                }
                ConfigureCameraAndSubsystems();
                SetPlaneVisualization(_planesVisible);
                UpdateFallbackCameraBackdrop();
                PlaceWorkspaceInFrontOfCamera(tryAnchor: IsTracking);
                StateUpdated?.Invoke();
                return;
            }

            if (notify)
            {
                OperatingModeChanged?.Invoke(mode);
                DeskModeChanged?.Invoke(mode == Core.NexoraOperatingMode.DeskMode);
            }
            StateUpdated?.Invoke();
        }

        public string GetStatusSummary()
        {
            if (!_cameraPermissionGranted)
            {
                return "Camera permission required for passthrough AR — tap Settings or grant Android Camera access.";
            }

            if (_operatingMode == Core.NexoraOperatingMode.HeadsetMixedReality)
            {
                return "Headset Mixed Reality Active — Stereo SBS + Gyro + Rear Passthrough + Air Hand Gestures.";
            }
            if (_operatingMode == Core.NexoraOperatingMode.ImmersiveVr)
            {
                return "Immersive VR Mode Active — Stereoscopic 360 Workspace + Gyro Head Tracking.";
            }
            if (_operatingMode == Core.NexoraOperatingMode.DeskMode)
            {
                return "Desk Mode Active (Front Camera) — Hands-free stand operation with real-time air gestures.";
            }

            if (Application.isEditor)
            {
                return "Editor Spatial Preview Mode — Live rear-camera passthrough and 6DoF ARCore activate on Android.";
            }

            return ARSession.state switch
            {
                ARSessionState.Unsupported => "ARCore unavailable on this device — running in stable 3D Spatial Fallback Mode.",
                ARSessionState.SessionInitializing => "Move phone slowly to scan room features for 6DoF anchor lock...",
                ARSessionState.SessionTracking => ARSession.notTrackingReason == NotTrackingReason.None
                    ? "6DoF ARCore Tracking Locked — Workspace World-Anchored"
                    : $"Tracking Limited ({ARSession.notTrackingReason}) — Move to well-lit textured area",
                _ => "Initializing NEXORA XR Mixed Reality..."
            };
        }

        private void ResolveReferences()
        {
            if (arSession == null) arSession = FindAnyObjectByType<ARSession>();
            if (xrOrigin == null) xrOrigin = FindAnyObjectByType<XROrigin>();
            if (cameraManager == null) cameraManager = FindAnyObjectByType<ARCameraManager>();
            if (cameraBackground == null) cameraBackground = FindAnyObjectByType<ARCameraBackground>();
            if (planeManager == null) planeManager = FindAnyObjectByType<ARPlaneManager>();
            if (anchorManager == null) anchorManager = FindAnyObjectByType<ARAnchorManager>();
            if (raycastManager == null) raycastManager = FindAnyObjectByType<ARRaycastManager>();
            if (occlusionManager == null) occlusionManager = FindAnyObjectByType<AROcclusionManager>();
            if (sceneLight == null) sceneLight = FindAnyObjectByType<Light>();
        }

        private void ConfigureCameraAndSubsystems()
        {
            if (arSession != null)
            {
                arSession.matchFrameRateRequested = false;
            }

            if (cameraManager != null)
            {
                cameraManager.requestedFacingDirection = CameraFacingDirection.World;
                cameraManager.autoFocusRequested = true;
                cameraManager.requestedBackgroundRenderingMode = CameraBackgroundRenderingMode.BeforeOpaques;
                cameraManager.requestedLightEstimation = LightEstimation.AmbientIntensity | LightEstimation.AmbientColor | LightEstimation.MainLightDirection;
            }

            if (occlusionManager != null)
            {
                bool depthOn = Core.NexoraTheme.DefaultDepthOcclusion;
                occlusionManager.requestedHumanStencilMode = HumanSegmentationStencilMode.Disabled;
                occlusionManager.requestedHumanDepthMode = HumanSegmentationDepthMode.Disabled;
                occlusionManager.requestedEnvironmentDepthMode = depthOn ? EnvironmentDepthMode.Fastest : EnvironmentDepthMode.Disabled;
                occlusionManager.requestedOcclusionPreferenceMode = depthOn ? OcclusionPreferenceMode.PreferEnvironmentOcclusion : OcclusionPreferenceMode.NoOcclusion;
            }

            if (planeManager != null)
            {
                planeManager.requestedDetectionMode = PlaneDetectionMode.Horizontal | PlaneDetectionMode.Vertical;
            }
        }

        private void OnARSessionStateChanged(ARSessionStateChangedEventArgs args)
        {
            UpdateFallbackCameraBackdrop();

            if (args.state == ARSessionState.SessionTracking && !_hasInitialPlacement)
            {
                PlaceWorkspaceInFrontOfCamera(tryAnchor: true);
            }

            StateUpdated?.Invoke();
        }

        private void OnPlanesChanged(ARTrackablesChangedEventArgs<ARPlane> args)
        {
            if (_planesVisible)
            {
                foreach (var plane in args.added)
                {
                    var vis = plane.GetComponent<ARPlaneVisualizerLite>();
                    if (vis != null) vis.SetVisualizerVisible(true);
                }
            }

            RecountPlanes();
            StateUpdated?.Invoke();
        }

        private void OnAnchorsChanged(ARTrackablesChangedEventArgs<ARAnchor> _)
        {
            _anchorCount = anchorManager != null ? anchorManager.trackables.count : 0;
            StateUpdated?.Invoke();
        }

        private void RecountPlanes()
        {
            _horizontalPlaneCount = 0;
            _verticalPlaneCount = 0;
            if (planeManager == null) return;

            foreach (var plane in planeManager.trackables)
            {
                if (plane.subsumedBy != null) continue;
                if (plane.alignment.IsVertical()) _verticalPlaneCount++;
                else if (plane.alignment.IsHorizontal()) _horizontalPlaneCount++;
            }
        }

        private void PlaceWorkspaceInFrontOfCamera(bool tryAnchor, bool markInitial = true)
        {
            Camera cam = MainCamera;
            if (cam == null || workspaceRoot == null) return;

            Pose frontPose = ComputeFrontPose(cam, GetEffectiveWorkspaceDistance());
            if (tryAnchor && anchorManager != null && anchorManager.enabled && IsTracking)
            {
                _ = AnchorWorkspaceAtPoseAsync(frontPose);
            }
            else
            {
                DetachCurrentAnchor();
                workspaceRoot.SetPositionAndRotation(frontPose.position, frontPose.rotation);
            }
            if (markInitial) _hasInitialPlacement = true;
        }

        private async Awaitable AnchorWorkspaceAtPoseAsync(Pose pose)
        {
            if (workspaceRoot == null) return;

            if (anchorManager == null || !anchorManager.enabled || !IsTracking)
            {
                DetachCurrentAnchor();
                workspaceRoot.SetPositionAndRotation(pose.position, pose.rotation);
                return;
            }

            try
            {
                DetachCurrentAnchor();
                var result = await anchorManager.TryAddAnchorAsync(pose);
                if (this == null || workspaceRoot == null) return;

                if (result.status.IsSuccess() && result.value != null)
                {
                    _workspaceAnchor = result.value;
                    workspaceRoot.SetParent(_workspaceAnchor.transform, false);
                    workspaceRoot.localPosition = Vector3.zero;
                    workspaceRoot.localRotation = Quaternion.identity;
                    _hasInitialPlacement = true;
                }
                else
                {
                    workspaceRoot.SetParent(null, true);
                    workspaceRoot.SetPositionAndRotation(pose.position, pose.rotation);
                }
            }
            catch (Exception)
            {
                if (workspaceRoot != null)
                {
                    workspaceRoot.SetParent(null, true);
                    workspaceRoot.SetPositionAndRotation(pose.position, pose.rotation);
                }
            }
            StateUpdated?.Invoke();
        }

        private void DetachCurrentAnchor()
        {
            if (workspaceRoot != null && _workspaceAnchor != null && workspaceRoot.parent == _workspaceAnchor.transform)
            {
                workspaceRoot.SetParent(null, true);
            }

            if (_workspaceAnchor != null)
            {
                if (anchorManager != null && anchorManager.enabled)
                {
                    anchorManager.TryRemoveAnchor(_workspaceAnchor);
                }
                else
                {
                    Destroy(_workspaceAnchor.gameObject);
                }
                _workspaceAnchor = null;
            }
        }

        private Pose ComputeFrontPose(Camera cam, float distance)
        {
            Vector3 flatForward = cam.transform.forward;
            flatForward.y = 0f;
            if (flatForward.sqrMagnitude < 0.001f) flatForward = Vector3.forward;
            flatForward.Normalize();

            Vector3 origin = cam.transform.position + flatForward * distance;
            origin.y = cam.transform.position.y + workspaceEyeOffsetY;
            Quaternion rotation = Quaternion.LookRotation(flatForward, Vector3.up);
            return new Pose(origin, rotation);
        }

        private void UpdateFallbackCameraBackdrop()
        {
            Camera cam = MainCamera;
            if (cam == null) return;

            bool useLiveBackground = !Application.isEditor && _operatingMode == Core.NexoraOperatingMode.HandheldAr && _cameraPermissionGranted &&
                                     ARSession.state != ARSessionState.Unsupported;

            if (cameraBackground != null)
            {
                cameraBackground.enabled = useLiveBackground;
            }

            // On Editor / Unsupported devices, show a dark spatial studio gradient color while keeping camera feed fullscreen on Android
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = useLiveBackground
                ? new Color(0f, 0f, 0f, 0f)
                : new Color(0.03f, 0.045f, 0.09f, 1f);
        }

        private void HandleEditorFallbackOrbit()
        {
            Camera cam = MainCamera;
            if (cam == null) return;

            // Subtle right-mouse-button look in Editor so developer can inspect 3D spatial depth and parallax
            var mouse = Mouse.current;
            if (mouse != null && mouse.rightButton.isPressed)
            {
                Vector2 delta = mouse.delta.ReadValue();
                _fallbackYaw += delta.x * 0.14f;
                _fallbackPitch = Mathf.Clamp(_fallbackPitch - delta.y * 0.14f, -35f, 35f);
                cam.transform.localRotation = Quaternion.Euler(_fallbackPitch, _fallbackYaw, 0f);
            }
        }

        private void BuildSurfaceReticle()
        {
            _reticleGo = new GameObject("NexoraSurfaceReticle");
            _reticleRing = _reticleGo.AddComponent<LineRenderer>();
            _reticleRing.useWorldSpace = false;
            _reticleRing.loop = true;
            _reticleRing.widthMultiplier = 0.008f;
            const int segments = 32;
            _reticleRing.positionCount = segments;

            for (int i = 0; i < segments; i++)
            {
                float a = (i / (float)segments) * Mathf.PI * 2f;
                _reticleRing.SetPosition(i, new Vector3(Mathf.Cos(a) * 0.09f, 0.003f, Mathf.Sin(a) * 0.09f));
            }

            var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            if (shader != null)
            {
                _reticleMat = new Material(shader);
                Color ringColor = new Color(0.24f, 0.84f, 1.0f, 0.85f);
                if (_reticleMat.HasProperty("_BaseColor")) _reticleMat.SetColor("_BaseColor", ringColor);
                if (_reticleMat.HasProperty("_Color")) _reticleMat.SetColor("_Color", ringColor);
                _reticleRing.sharedMaterial = _reticleMat;
            }
            _reticleGo.SetActive(false);
        }

        private void UpdateSurfacePlacementReticle()
        {
            if (_reticleGo == null) return;

            int trackedPlanes = _horizontalPlaneCount + _verticalPlaneCount;
            if (!IsTracking || raycastManager == null || !raycastManager.enabled || (!_planesVisible && !_snapToSurfaces) || (trackedPlanes == 0 && !_snapToSurfaces))
            {
                _hasSurfaceHit = false;
                if (_reticleGo.activeSelf) _reticleGo.SetActive(false);
                return;
            }

            _reticleCheckTimer += Time.unscaledDeltaTime;
            if (_reticleCheckTimer < 0.10f)
            {
                if (_hasSurfaceHit && _reticleGo.activeSelf)
                {
                    float pulseOnly = 1.0f + Mathf.Sin(Time.unscaledTime * 3.5f) * 0.08f;
                    _reticleGo.transform.localScale = Vector3.one * pulseOnly;
                }
                return;
            }
            _reticleCheckTimer = 0f;

            Vector2 screenCenter = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            if (raycastManager.Raycast(screenCenter, _raycastHits, TrackableType.PlaneWithinPolygon))
            {
                _lastSurfaceHitPose = _raycastHits[0].pose;
                _lastHitPlane = _raycastHits[0].trackable as ARPlane;
                _hasSurfaceHit = true;

                if (!_reticleGo.activeSelf) _reticleGo.SetActive(true);
                _reticleGo.transform.SetPositionAndRotation(_lastSurfaceHitPose.position, _lastSurfaceHitPose.rotation);
                float pulse = 1.0f + Mathf.Sin(Time.unscaledTime * 3.5f) * 0.08f;
                _reticleGo.transform.localScale = Vector3.one * pulse;
            }
            else
            {
                _hasSurfaceHit = false;
                if (_reticleGo.activeSelf) _reticleGo.SetActive(false);
            }
        }
    }
}
