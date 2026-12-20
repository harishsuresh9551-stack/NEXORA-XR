using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.EnhancedTouch;
using UnityEngine.UI;
using Nexora.Apps;
using Nexora.Core;
using Nexora.Spatial;
using Nexora.UI;
using Nexora.XR;
using Touch = UnityEngine.InputSystem.EnhancedTouch.Touch;

namespace Nexora.Input
{
    /// <summary>
    /// Centralized Universal Gesture Input System supporting:
    /// - Luminous 6-state fingertip air cursor (Idle, Hover, Selected, Dragging, Scrolling, TrackingLost)
    /// - Pointer hover/down/drag/click/scroll across Unity UI, spatial windows, sliders, whiteboards, and embedded surfaces
    /// - Pinch-to-click, pinch-hold grab & drag, two-finger scroll, two-hand resize & rotation
    /// - Open palm -> Launcher, Closed fist -> Minimize focused window, Thumbs up -> Play/Pause, Horizontal swipe -> Switch apps
    /// Automatically yields to physical touchscreen input when fingers touch the display.
    /// </summary>
    public sealed class SpatialHandGestureRouter : MonoBehaviour
    {
        private const float TrackingLostGraceShowSeconds = 0.45f;

        private readonly DualHandGestureEvaluator _evaluator = new DualHandGestureEvaluator();
        private readonly DualHandFrameData _dualFrame = new DualHandFrameData();
        private readonly List<RaycastResult> _uiHits = new List<RaycastResult>(16);

        private ISpatialHandTracker _provider;
        private ArCameraCpuFrameProvider _frameProvider;
        private NexoraWorkspaceController _workspace;
        private ExperimentalImmersiveVrController _headEngine;
        private HeadsetVirtualHandVisualizer _headsetHandVis;
        private ProceduralGlassSprites _sprites;
        private PointerEventData _pointerData;

        private ISpatialInteractable _hovered;
        private ISpatialInteractable _grabbed;
        private SpatialWindow _focusedWindow;
        private GameObject _hoveredUiGo;
        private GameObject _pressedUiGo;
        private GameObject _draggingUiGo;
        private Vector2 _pinchStartScreenPos;

        private WhiteboardApp _activeAirBoard;
        private WhiteboardDrawingSurface _activeAirBoardSurface;
        private bool _draggingWindow;
        private bool _pinchStartedOnUi;

        // Luminous 6-state Virtual Air Cursor overlay
        private RectTransform _cursorRect;
        private UnityEngine.UI.Image _cursorHalo;
        private UnityEngine.UI.Image _cursorRing;
        private UnityEngine.UI.Image _cursorDot;
        private Texture2D _fallbackCircleTex;
        private Sprite _circleSprite;
        private Vector2 _lastValidScreenPos;
        private double _lastTrackedTime = -10.0;
        private double _clickFlashUntil = -10.0;
        private int _lastLoggedHands;
        private RecognizedHandPose _lastLoggedPose = RecognizedHandPose.None;

        public string ActiveProviderName => _provider != null
            ? _provider.ProviderName
            : "Touchscreen Primary (Hand Adapter Ready)";

        public bool IsHandTrackingActive => _provider != null && _provider.IsAvailable;
        public int DetectedHandCount => _provider != null ? _provider.DetectedHandCount : 0;
        public float InferenceLatencyMs => _provider != null ? _provider.InferenceLatencyMs : 0f;
        public RecognizedHandPose LastRecognizedPose { get; private set; } = RecognizedHandPose.None;
        public AirCursorState CurrentCursorState { get; private set; } = AirCursorState.Idle;
        public float LastMeasuredPinchRatio { get; private set; }

        public void RegisterProvider(ISpatialHandTracker provider) => _provider = provider;

        public void BindFrameProvider(ArCameraCpuFrameProvider frameProvider) => _frameProvider = frameProvider;

        public void BindWorkspace(NexoraWorkspaceController workspace) => _workspace = workspace;

        public void BindHeadsetEngine(ExperimentalImmersiveVrController headEngine) => _headEngine = headEngine;

        public void BindSprites(ProceduralGlassSprites sprites)
        {
            _sprites = sprites;
            if (_sprites != null && _sprites.Circle != null)
            {
                _circleSprite = _sprites.Circle;
                ApplyCursorSprites();
            }
        }

        public void RefreshCalibration()
        {
            _evaluator.SetCalibration(NexoraTheme.DefaultPinchThreshold, NexoraTheme.DefaultGestureSensitivity);
        }

        public bool CalibrateNeutralPinch(out float newCloseThreshold)
        {
            newCloseThreshold = NexoraTheme.DefaultPinchThreshold;
            if (_provider == null || !_provider.TryGetLatestDualHands(_dualFrame) || _dualFrame.ActiveCount == 0)
            {
                return false;
            }
            float ratio = _dualFrame.Hands[0].IsTracked
                ? _dualFrame.Hands[0].ComputeNormalizedPinchRatio()
                : _dualFrame.Hands[1].ComputeNormalizedPinchRatio();
            newCloseThreshold = Mathf.Clamp(ratio * 0.55f, 0.20f, 0.36f);
            PlayerPrefs.SetFloat(NexoraTheme.PrefPinchThreshold, newCloseThreshold);
            PlayerPrefs.Save();
            RefreshCalibration();
            return true;
        }

        private void Awake()
        {
            RefreshCalibration();
        }

        private void Start()
        {
            if (_provider == null) _provider = GetComponent<MediaPipeAndroidHandTracker>() ?? FindAnyObjectByType<MediaPipeAndroidHandTracker>();
            if (_frameProvider == null) _frameProvider = GetComponent<ArCameraCpuFrameProvider>() ?? FindAnyObjectByType<ArCameraCpuFrameProvider>();
            if (_workspace == null) _workspace = FindAnyObjectByType<NexoraWorkspaceController>();
            if (_headEngine == null) _headEngine = GetComponent<ExperimentalImmersiveVrController>() ?? FindAnyObjectByType<ExperimentalImmersiveVrController>();
            if (_headsetHandVis == null) _headsetHandVis = GetComponent<HeadsetVirtualHandVisualizer>() ?? gameObject.AddComponent<HeadsetVirtualHandVisualizer>();
            EnsureVirtualCursorOverlay();
        }

        private void OnDestroy()
        {
            if (_fallbackCircleTex != null) Destroy(_fallbackCircleTex);
        }

        private Camera ResolveActiveRayCamera(out bool isStereoHeadset)
        {
            isStereoHeadset = _headEngine != null && _headEngine.IsVrActive && _headEngine.CenterRayCamera != null;
            return isStereoHeadset ? _headEngine.CenterRayCamera : Camera.main;
        }

        private void Update()
        {
            // Touchscreen always takes priority when fingers touch screen
            if (Touch.activeTouches.Count > 0 || _provider == null || !_provider.IsAvailable)
            {
                _headEngine?.SetHandPresenceForGazeSuppression(false);
                _headsetHandVis?.HideAll();
                ReleaseActiveHandState();
                SetCursorVisible(false);
                LastRecognizedPose = RecognizedHandPose.None;
                CurrentCursorState = AirCursorState.TrackingLost;
                return;
            }

            Camera cam = ResolveActiveRayCamera(out bool isStereoHeadset);
            float camAspect = _frameProvider != null ? _frameProvider.CurrentFrameAspect : (4f / 3f);
            float targetAspect = isStereoHeadset && cam != null
                ? Mathf.Max(0.4f, cam.aspect)
                : (Screen.height > 0 ? Screen.width / (float)Screen.height : (16f / 9f));
            _evaluator.ConfigureCameraMapping(camAspect, targetAspect, NexoraTheme.DefaultAutoCalibratePinch);

            if (!_provider.TryGetLatestDualHands(_dualFrame) || _dualFrame.ActiveCount == 0)
            {
                _headEngine?.SetHandPresenceForGazeSuppression(false);
                ReleaseActiveHandState();
                LastRecognizedPose = RecognizedHandPose.None;
                ShowTrackingLostOrHide();
                return;
            }

            var gesture = _evaluator.Evaluate(_dualFrame);
            LastRecognizedPose = gesture.ActivePose;
            LastMeasuredPinchRatio = gesture.LastPrimaryPinchRatio;
            if (_dualFrame.ActiveCount != _lastLoggedHands ||
                (gesture.ActivePose != _lastLoggedPose && gesture.ActivePose != RecognizedHandPose.Pointing))
            {
                _lastLoggedHands = _dualFrame.ActiveCount;
                _lastLoggedPose = gesture.ActivePose;
                Debug.Log($"[NEXORA Gesture] hands={_dualFrame.ActiveCount} pose={gesture.ActivePose} pinchRatio={gesture.LastPrimaryPinchRatio:F2} ptr=({gesture.SmoothedViewportPointer.x:F2},{gesture.SmoothedViewportPointer.y:F2})");
            }

            if (!gesture.HasPrimaryHand)
            {
                _headEngine?.SetHandPresenceForGazeSuppression(false);
                ReleaseActiveHandState();
                ShowTrackingLostOrHide();
                return;
            }

            _headEngine?.SetHandPresenceForGazeSuppression(true);

            Vector2 vp = new Vector2(Mathf.Clamp01(gesture.SmoothedViewportPointer.x), Mathf.Clamp01(gesture.SmoothedViewportPointer.y));
            float pxW = isStereoHeadset && cam != null ? cam.pixelWidth : Screen.width;
            float pxH = isStereoHeadset && cam != null ? cam.pixelHeight : Screen.height;
            Vector2 screenPos = new Vector2(vp.x * pxW, vp.y * pxH);
            _lastValidScreenPos = screenPos;
            _lastTrackedTime = Time.unscaledTimeAsDouble;

            // Global discrete gestures
            if (gesture.OpenPalmTriggered)
            {
                _workspace?.FocusOrOpenWindow("launcher");
            }
            if (gesture.PalmUpTriggered)
            {
                _workspace?.ToggleDockVisibility();
            }
            if (gesture.RecenterTriggered)
            {
                _workspace?.RecenterWorkspaceAndHead();
            }
            if (gesture.ClosedFistTriggered)
            {
                MinimizeFocusedWindow();
            }
            if (gesture.ThumbsUpTriggered)
            {
                _workspace?.ToggleActiveMediaPlayPause();
            }
            if (gesture.SwipeDirection != 0)
            {
                _workspace?.CycleActiveApplication(gesture.SwipeDirection);
            }
            if (gesture.DoublePinchTriggered)
            {
                TriggerSecondaryActionAt(screenPos);
            }

            if (cam == null)
            {
                UpdateActiveCursorAndHands(null, default, screenPos, AirCursorState.Idle, false);
                return;
            }
            Ray ray = isStereoHeadset ? cam.ViewportPointToRay(vp) : cam.ScreenPointToRay(screenPos);

            // Two-finger smooth scroll
            if (gesture.ScrollActive)
            {
                UpdateAirHoverAt(screenPos, ray);
                if (gesture.ScrollDelta.sqrMagnitude > 1e-6f)
                {
                    ApplyContinuousScrollAt(screenPos, gesture.ScrollDelta);
                }
                UpdateActiveCursorAndHands(cam, ray, screenPos, AirCursorState.Scrolling, isStereoHeadset);
                return;
            }

            if (gesture.VerticalSwipeDirection != 0)
            {
                ApplyVerticalScrollAt(screenPos, gesture.VerticalSwipeDirection);
            }

            // Dual-handed pinch scale & two-handed rotation on focused/hovered window
            if (gesture.DualPinching)
            {
                SpatialWindow target = (_grabbed as SpatialWindow) ?? (_hovered as SpatialWindow) ?? _focusedWindow;
                if (target != null)
                {
                    if (Mathf.Abs(gesture.DualScaleRatioDelta - 1f) > 0.002f)
                        target.ApplySpatialScaleDelta(gesture.DualScaleRatioDelta);
                    if (Mathf.Abs(gesture.DualRotationDeltaDeg) > 0.1f)
                        target.ApplySpatialRotationDelta(gesture.DualRotationDeltaDeg);
                }
                UpdateActiveCursorAndHands(cam, ray, screenPos, AirCursorState.Dragging, isStereoHeadset);
                return;
            }

            if (gesture.PinchDown)
            {
                TryBeginAirInteraction(screenPos, ray, cam);
                _clickFlashUntil = Time.unscaledTimeAsDouble + 0.16;
            }
            else if (gesture.IsPinching && _draggingUiGo != null)
            {
                ContinueUiDragAt(screenPos);
            }
            else if (gesture.IsPinching && _activeAirBoard != null && _activeAirBoardSurface != null)
            {
                if (_activeAirBoardSurface.TryScreenPointToUv(screenPos, cam, out Vector2 uv))
                {
                    _activeAirBoard.MoveStrokeUv(uv);
                }
            }
            else if (gesture.IsPinching && _draggingWindow && _grabbed != null)
            {
                _grabbed.UpdateSpatialDrag(ray, SpatialInteractionKind.Move);
            }
            else if (gesture.PinchUp)
            {
                FinishAirInteraction(screenPos);
            }
            else if (!_draggingWindow)
            {
                UpdateAirHoverAt(screenPos, ray, cam);
            }

            AirCursorState visualState = DetermineCursorState(gesture.IsPinching);
            UpdateActiveCursorAndHands(cam, ray, screenPos, visualState, isStereoHeadset);
        }

        private AirCursorState DetermineCursorState(bool isPinching)
        {
            if (_draggingWindow || _draggingUiGo != null || _activeAirBoard != null)
            {
                return AirCursorState.Dragging;
            }
            if (isPinching || Time.unscaledTimeAsDouble < _clickFlashUntil)
            {
                return AirCursorState.Selected;
            }
            if (_hovered != null || IsOverInteractiveUi(_hoveredUiGo))
            {
                return AirCursorState.Hover;
            }
            return AirCursorState.Idle;
        }

        private void MinimizeFocusedWindow()
        {
            if (_workspace == null) return;
            if (_focusedWindow != null && _focusedWindow.IsOpen)
            {
                _focusedWindow.MinimizeWindow();
                return;
            }
            _workspace.MinimizeFocusedOrTopWindow();
        }

        private void TryBeginAirInteraction(Vector2 screenPos, Ray ray, Camera cam)
        {
            _pinchStartScreenPos = screenPos;
            _pinchStartedOnUi = false;
            _pressedUiGo = null;
            _draggingUiGo = null;

            if (EventSystem.current != null)
            {
                _pointerData ??= new PointerEventData(EventSystem.current);
                _pointerData.position = screenPos;
                _pointerData.pressPosition = screenPos;
                _uiHits.Clear();
                EventSystem.current.RaycastAll(_pointerData, _uiHits);

                if (_uiHits.Count > 0)
                {
                    GameObject hitGo = _uiHits[0].gameObject;
                    var parentWin = hitGo.GetComponentInParent<SpatialWindow>();
                    if (parentWin != null)
                    {
                        _focusedWindow = parentWin;
                        parentWin.FocusWindow();
                    }

                    // 1. Air Whiteboard drawing surface
                    var drawSurface = hitGo.GetComponentInParent<WhiteboardDrawingSurface>();
                    var wb = hitGo.GetComponentInParent<WhiteboardApp>();
                    if (drawSurface != null && wb != null && drawSurface.TryScreenPointToUv(screenPos, cam, out Vector2 uv))
                    {
                        _activeAirBoardSurface = drawSurface;
                        _activeAirBoard = wb;
                        _activeAirBoard.BeginStrokeUv(uv);
                        return;
                    }

                    // 2. Interactive UI Controls (Sliders, Buttons, Toggles, InputFields, Scrollbars)
                    GameObject sliderOrDrag = FindDraggableUiControl(hitGo);
                    if (sliderOrDrag != null)
                    {
                        _pinchStartedOnUi = true;
                        _pressedUiGo = sliderOrDrag;
                        _draggingUiGo = sliderOrDrag;
                        ExecuteEvents.ExecuteHierarchy(sliderOrDrag, _pointerData, ExecuteEvents.pointerDownHandler);
                        ExecuteEvents.ExecuteHierarchy(sliderOrDrag, _pointerData, ExecuteEvents.beginDragHandler);
                        return;
                    }

                    GameObject clickable = ExecuteEvents.GetEventHandler<IPointerClickHandler>(hitGo);
                    if (clickable != null)
                    {
                        _pinchStartedOnUi = true;
                        _pressedUiGo = clickable;
                        ExecuteEvents.Execute(clickable, _pointerData, ExecuteEvents.pointerDownHandler);
                        return;
                    }

                    // 3. Spatial Drag Handles (Header, Grab Pill, Resize Corner, or Empty Glass Frame)
                    var dragHandle = hitGo.GetComponentInParent<SpatialDragHandle>();
                    if (dragHandle != null && dragHandle.TargetWindow != null)
                    {
                        _grabbed = dragHandle.TargetWindow;
                        _focusedWindow = dragHandle.TargetWindow;
                        _draggingWindow = true;
                        _grabbed.BeginSpatialDrag(ray, dragHandle.Kind);
                        return;
                    }
                }
            }

            if (_hovered != null)
            {
                _grabbed = _hovered;
                if (_grabbed is SpatialWindow sw) _focusedWindow = sw;
                _draggingWindow = true;
                _grabbed.BeginSpatialDrag(ray, SpatialInteractionKind.Move);
            }
        }

        private void ContinueUiDragAt(Vector2 screenPos)
        {
            if (_pointerData == null || _draggingUiGo == null) return;
            _pointerData.delta = screenPos - _pointerData.position;
            _pointerData.position = screenPos;
            ExecuteEvents.Execute(_draggingUiGo, _pointerData, ExecuteEvents.dragHandler);
        }

        private void FinishAirInteraction(Vector2 screenPos)
        {
            if (_activeAirBoard != null)
            {
                _activeAirBoard.EndStrokeUv();
                _activeAirBoard = null;
                _activeAirBoardSurface = null;
            }

            if (_pointerData != null)
            {
                _pointerData.position = screenPos;
            }

            if (_draggingUiGo != null && _pointerData != null)
            {
                ExecuteEvents.Execute(_draggingUiGo, _pointerData, ExecuteEvents.endDragHandler);
                ExecuteEvents.Execute(_draggingUiGo, _pointerData, ExecuteEvents.pointerUpHandler);
                _draggingUiGo = null;
            }
            else if (_pinchStartedOnUi && _pressedUiGo != null && _pointerData != null)
            {
                ExecuteEvents.Execute(_pressedUiGo, _pointerData, ExecuteEvents.pointerUpHandler);
                if (Vector2.Distance(screenPos, _pinchStartScreenPos) <= 48f)
                {
                    FireUiClickAt(screenPos, _pressedUiGo);
                    _clickFlashUntil = Time.unscaledTimeAsDouble + 0.18;
                }
            }

            EndDragOnly();
            _pressedUiGo = null;
            _pinchStartedOnUi = false;
        }

        private static GameObject FindDraggableUiControl(GameObject hitGo)
        {
            var slider = hitGo.GetComponentInParent<Slider>();
            if (slider != null && slider.IsInteractable()) return slider.gameObject;
            var scrollbar = hitGo.GetComponentInParent<Scrollbar>();
            if (scrollbar != null && scrollbar.IsInteractable()) return scrollbar.gameObject;
            var webSurf = hitGo.GetComponentInParent<SpatialWebSurfaceInput>();
            if (webSurf != null) return webSurf.gameObject;
            return null;
        }

        private void FireUiClickAt(Vector2 screenPos, GameObject preferredTarget = null)
        {
            if (EventSystem.current == null) return;
            _pointerData ??= new PointerEventData(EventSystem.current);
            _pointerData.position = screenPos;
            _uiHits.Clear();
            EventSystem.current.RaycastAll(_pointerData, _uiHits);

            GameObject clickable = _uiHits.Count > 0
                ? ExecuteEvents.GetEventHandler<IPointerClickHandler>(_uiHits[0].gameObject)
                : null;
            if (clickable == null) clickable = preferredTarget;
            if (clickable != null)
            {
                ExecuteEvents.Execute(clickable, _pointerData, ExecuteEvents.pointerClickHandler);
            }
        }

        private void UpdateAirHoverAt(Vector2 screenPos, Ray? precomputedRay = null, Camera activeCam = null)
        {
            GameObject nextUiHover = null;
            if (EventSystem.current != null)
            {
                _pointerData ??= new PointerEventData(EventSystem.current);
                _pointerData.position = screenPos;
                _uiHits.Clear();
                EventSystem.current.RaycastAll(_pointerData, _uiHits);
                if (_uiHits.Count > 0)
                {
                    nextUiHover = _uiHits[0].gameObject;
                }
            }

            if (_hoveredUiGo != nextUiHover)
            {
                if (_hoveredUiGo != null && _pointerData != null)
                {
                    ExecuteEvents.ExecuteHierarchy(_hoveredUiGo, _pointerData, ExecuteEvents.pointerExitHandler);
                }
                _hoveredUiGo = nextUiHover;
                if (_hoveredUiGo != null && _pointerData != null)
                {
                    ExecuteEvents.ExecuteHierarchy(_hoveredUiGo, _pointerData, ExecuteEvents.pointerEnterHandler);
                }
            }

            Camera cam = activeCam != null ? activeCam : ResolveActiveRayCamera(out _);
            Ray ray = precomputedRay ?? (cam != null ? cam.ScreenPointToRay(screenPos) : default);
            ISpatialInteractable nextHover = null;
            if (_hoveredUiGo != null)
            {
                nextHover = _hoveredUiGo.GetComponentInParent<SpatialWindow>();
            }
            if (nextHover == null && cam != null && Physics.Raycast(ray, out RaycastHit hit, 12f))
            {
                nextHover = hit.collider.GetComponentInParent<ISpatialInteractable>();
            }

            if (_hovered != nextHover)
            {
                _hovered?.SetHoverHighlight(false);
                _hovered = nextHover;
                _hovered?.SetHoverHighlight(true);
                if (_hovered is SpatialWindow sw) _focusedWindow = sw;
            }
        }

        private static bool IsOverInteractiveUi(GameObject hitGo)
        {
            if (hitGo == null) return false;
            return hitGo.GetComponentInParent<Selectable>() != null ||
                   hitGo.GetComponentInParent<SpatialDragHandle>() != null ||
                   hitGo.GetComponentInParent<WhiteboardDrawingSurface>() != null ||
                   hitGo.GetComponentInParent<SpatialWebSurfaceInput>() != null;
        }

        private void ApplyContinuousScrollAt(Vector2 screenPos, Vector2 scrollDelta)
        {
            if (EventSystem.current != null)
            {
                _pointerData ??= new PointerEventData(EventSystem.current);
                _pointerData.position = screenPos;
                _uiHits.Clear();
                EventSystem.current.RaycastAll(_pointerData, _uiHits);
                if (_uiHits.Count > 0)
                {
                    var webScroll = _uiHits[0].gameObject.GetComponentInParent<ISpatialScrollSurface>();
                    if (webScroll != null)
                    {
                        webScroll.ApplyAirScroll(scrollDelta, screenPos, ResolveActiveRayCamera(out _));
                        return;
                    }
                }
            }

            ScrollRect sr = FindScrollRectAt(screenPos);
            if (sr == null) return;
            if (sr.vertical)
            {
                sr.verticalNormalizedPosition = Mathf.Clamp01(sr.verticalNormalizedPosition - scrollDelta.y * 1.1f);
            }
            if (sr.horizontal)
            {
                sr.horizontalNormalizedPosition = Mathf.Clamp01(sr.horizontalNormalizedPosition + scrollDelta.x * 1.1f);
            }
        }

        private void ApplyVerticalScrollAt(Vector2 screenPos, int direction)
        {
            if (EventSystem.current != null)
            {
                _pointerData ??= new PointerEventData(EventSystem.current);
                _pointerData.position = screenPos;
                _uiHits.Clear();
                EventSystem.current.RaycastAll(_pointerData, _uiHits);
                if (_uiHits.Count > 0)
                {
                    var webScroll = _uiHits[0].gameObject.GetComponentInParent<ISpatialScrollSurface>();
                    if (webScroll != null)
                    {
                        webScroll.ApplyAirScroll(new Vector2(0f, direction * 0.25f), screenPos, ResolveActiveRayCamera(out _));
                        return;
                    }
                }
            }

            ScrollRect sr = FindScrollRectAt(screenPos);
            if (sr != null && sr.vertical)
            {
                sr.verticalNormalizedPosition = Mathf.Clamp01(sr.verticalNormalizedPosition + direction * 0.25f);
            }
        }

        private ScrollRect FindScrollRectAt(Vector2 screenPos)
        {
            if (EventSystem.current != null)
            {
                _pointerData ??= new PointerEventData(EventSystem.current);
                _pointerData.position = screenPos;
                _uiHits.Clear();
                EventSystem.current.RaycastAll(_pointerData, _uiHits);
                if (_uiHits.Count > 0)
                {
                    var hitSr = _uiHits[0].gameObject.GetComponentInParent<ScrollRect>();
                    if (hitSr != null) return hitSr;
                }
            }
            return _focusedWindow != null ? _focusedWindow.GetComponentInChildren<ScrollRect>(false) : null;
        }

        private void TriggerSecondaryActionAt(Vector2 screenPos)
        {
            SpatialWindow target = _focusedWindow ?? (_hovered as SpatialWindow);
            if (target == null && EventSystem.current != null)
            {
                _pointerData ??= new PointerEventData(EventSystem.current);
                _pointerData.position = screenPos;
                _uiHits.Clear();
                EventSystem.current.RaycastAll(_pointerData, _uiHits);
                if (_uiHits.Count > 0) target = _uiHits[0].gameObject.GetComponentInParent<SpatialWindow>();
            }
            if (target == null) return;

            if (target.WindowId == "media")
            {
                _workspace?.ToggleMediaCinemaMode();
                return;
            }
            target.ToggleMaximize();
        }

        private void EndDragOnly()
        {
            if (_grabbed != null)
            {
                _grabbed.EndSpatialDrag();
                _grabbed = null;
            }
            _draggingWindow = false;
        }

        private void ReleaseActiveHandState()
        {
            _lastLoggedHands = 0;
            _lastLoggedPose = RecognizedHandPose.None;
            EndDragOnly();
            _pinchStartedOnUi = false;
            _pressedUiGo = null;
            _draggingUiGo = null;
            if (_activeAirBoard != null)
            {
                _activeAirBoard.EndStrokeUv();
                _activeAirBoard = null;
                _activeAirBoardSurface = null;
            }
            if (_hoveredUiGo != null && _pointerData != null)
            {
                ExecuteEvents.ExecuteHierarchy(_hoveredUiGo, _pointerData, ExecuteEvents.pointerExitHandler);
            }
            _hoveredUiGo = null;
            if (_hovered != null)
            {
                _hovered.SetHoverHighlight(false);
                _hovered = null;
            }
        }

        private float ResolveRayHitDistance(Ray ray)
        {
            if (_uiHits.Count > 0 && _uiHits[0].distance > 0.1f)
            {
                return _uiHits[0].distance;
            }
            if (Physics.Raycast(ray, out RaycastHit hit, 12f))
            {
                return hit.distance;
            }
            return -1f;
        }

        private void UpdateActiveCursorAndHands(Camera cam, Ray ray, Vector2 screenPos, AirCursorState state, bool isStereoHeadset)
        {
            if (isStereoHeadset && cam != null)
            {
                CurrentCursorState = state;
                SetCursorVisible(false);
                float hitDist = ResolveRayHitDistance(ray);
                _headsetHandVis?.UpdateWorldCursor(cam, ray, state, hitDist);
                _headsetHandVis?.UpdateVirtualHands(cam, _dualFrame, NexoraTheme.DefaultShowVirtualHands);
            }
            else
            {
                _headsetHandVis?.HideAll();
                UpdateCursorVisual(screenPos, state);
            }
        }

        private void ShowTrackingLostOrHide()
        {
            double since = Time.unscaledTimeAsDouble - _lastTrackedTime;
            Camera cam = ResolveActiveRayCamera(out bool isStereoHeadset);
            if (_lastTrackedTime > 0.0 && since <= TrackingLostGraceShowSeconds)
            {
                CurrentCursorState = AirCursorState.TrackingLost;
                if (isStereoHeadset && cam != null)
                {
                    SetCursorVisible(false);
                    Ray ray = cam.ScreenPointToRay(_lastValidScreenPos);
                    _headsetHandVis?.UpdateWorldCursor(cam, ray, AirCursorState.TrackingLost, -1f);
                }
                else
                {
                    UpdateCursorVisual(_lastValidScreenPos, AirCursorState.TrackingLost);
                }
            }
            else
            {
                CurrentCursorState = AirCursorState.TrackingLost;
                SetCursorVisible(false);
                _headsetHandVis?.HideAll();
            }
        }

        private void EnsureVirtualCursorOverlay()
        {
            if (_circleSprite == null)
            {
                _circleSprite = CreateFallbackCircleSprite();
            }

            var canvasGo = new GameObject("AirHandCursorOverlay", typeof(RectTransform), typeof(Canvas));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;

            float uiScale = Mathf.Clamp(Screen.height / 720f, 1.0f, 2.5f);
            var cursorGo = new GameObject("Cursor", typeof(RectTransform));
            cursorGo.transform.SetParent(canvasGo.transform, false);
            _cursorRect = cursorGo.GetComponent<RectTransform>();
            _cursorRect.sizeDelta = new Vector2(46f * uiScale, 46f * uiScale);

            var haloGo = new GameObject("Halo", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            haloGo.transform.SetParent(cursorGo.transform, false);
            var haloRt = haloGo.GetComponent<RectTransform>();
            haloRt.sizeDelta = new Vector2(46f * uiScale, 46f * uiScale);
            _cursorHalo = haloGo.GetComponent<UnityEngine.UI.Image>();
            _cursorHalo.color = new Color(0.24f, 0.84f, 1.0f, 0.24f);
            _cursorHalo.raycastTarget = false;

            var ringGo = new GameObject("Ring", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            ringGo.transform.SetParent(cursorGo.transform, false);
            var ringRt = ringGo.GetComponent<RectTransform>();
            ringRt.sizeDelta = new Vector2(28f * uiScale, 28f * uiScale);
            _cursorRing = ringGo.GetComponent<UnityEngine.UI.Image>();
            _cursorRing.color = new Color(0.24f, 0.84f, 1.0f, 0.65f);
            _cursorRing.raycastTarget = false;

            var dotGo = new GameObject("Dot", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            dotGo.transform.SetParent(cursorGo.transform, false);
            var dotRt = dotGo.GetComponent<RectTransform>();
            dotRt.sizeDelta = new Vector2(10f * uiScale, 10f * uiScale);
            _cursorDot = dotGo.GetComponent<UnityEngine.UI.Image>();
            _cursorDot.color = Color.white;
            _cursorDot.raycastTarget = false;

            ApplyCursorSprites();
            SetCursorVisible(false);
        }

        private void ApplyCursorSprites()
        {
            if (_circleSprite == null) return;
            if (_cursorHalo != null) _cursorHalo.sprite = _circleSprite;
            if (_cursorRing != null) _cursorRing.sprite = _circleSprite;
            if (_cursorDot != null) _cursorDot.sprite = _circleSprite;
        }

        private Sprite CreateFallbackCircleSprite()
        {
            const int size = 48;
            _fallbackCircleTex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                name = "NexoraCursorCircle"
            };
            Color32[] pixels = new Color32[size * size];
            float half = size * 0.5f;
            float r = half - 1.5f;
            for (int y = 0; y < size; y++)
            {
                float dy = y + 0.5f - half;
                for (int x = 0; x < size; x++)
                {
                    float dx = x + 0.5f - half;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(r - d + 0.5f);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }
            _fallbackCircleTex.SetPixels32(pixels);
            _fallbackCircleTex.Apply(false, true);
            return Sprite.Create(_fallbackCircleTex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        private void SetCursorVisible(bool visible)
        {
            if (_cursorRect != null && _cursorRect.gameObject.activeSelf != visible)
            {
                _cursorRect.gameObject.SetActive(visible);
            }
        }

        private void UpdateCursorVisual(Vector2 screenPos, AirCursorState state)
        {
            CurrentCursorState = state;
            if (_cursorRect == null) return;
            SetCursorVisible(true);
            _cursorRect.position = screenPos;

            Color haloCol;
            Color ringCol;
            Color dotCol = Color.white;
            float scale = 1.0f;

            switch (state)
            {
                case AirCursorState.Hover:
                    haloCol = new Color(0.28f, 0.88f, 1.0f, 0.34f);
                    ringCol = new Color(0.45f, 0.94f, 1.0f, 0.84f);
                    scale = 1.12f;
                    break;
                case AirCursorState.Selected:
                    haloCol = new Color(0.18f, 0.96f, 0.68f, 0.42f);
                    ringCol = new Color(0.18f, 0.96f, 0.68f, 0.95f);
                    dotCol = NexoraTheme.AccentEmerald;
                    scale = 0.78f;
                    break;
                case AirCursorState.Dragging:
                    haloCol = new Color(0.62f, 0.42f, 1.0f, 0.40f);
                    ringCol = new Color(0.52f, 0.78f, 1.0f, 0.95f);
                    dotCol = NexoraTheme.AccentCyan;
                    scale = 0.88f;
                    break;
                case AirCursorState.Scrolling:
                    haloCol = new Color(1.0f, 0.72f, 0.24f, 0.34f);
                    ringCol = new Color(1.0f, 0.78f, 0.32f, 0.90f);
                    dotCol = NexoraTheme.AccentAmber;
                    scale = 0.95f;
                    break;
                case AirCursorState.TrackingLost:
                    haloCol = new Color(1.0f, 0.36f, 0.46f, 0.24f);
                    ringCol = new Color(1.0f, 0.44f, 0.50f, 0.65f);
                    dotCol = NexoraTheme.AccentCoral;
                    scale = 0.90f;
                    break;
                default: // Idle
                    haloCol = new Color(0.24f, 0.84f, 1.0f, 0.18f);
                    ringCol = new Color(0.24f, 0.84f, 1.0f, 0.52f);
                    scale = 1.0f;
                    break;
            }

            _cursorRect.localScale = Vector3.one * scale;
            if (_cursorHalo != null) _cursorHalo.color = haloCol;
            if (_cursorRing != null) _cursorRing.color = ringCol;
            if (_cursorDot != null) _cursorDot.color = dotCol;
        }
    }
}
