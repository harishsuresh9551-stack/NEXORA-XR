using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.EnhancedTouch;
using UnityEngine.UI;
using Nexora.Apps;
using Nexora.Core;
using Nexora.Spatial;
using Nexora.UI;
using Touch = UnityEngine.InputSystem.EnhancedTouch.Touch;

namespace Nexora.Input
{
    /// <summary>
    /// Full dual-hand spatial gesture router supporting index cursor, pinch select & drag,
    /// two-handed pinch resize & rotation, open-palm launcher, closed-fist HUD hide, and left/right swipe switching.
    /// Automatically yields to physical touchscreen input and handles tracking loss gracefully.
    /// </summary>
    public sealed class SpatialHandGestureRouter : MonoBehaviour
    {
        private readonly DualHandGestureEvaluator _evaluator = new DualHandGestureEvaluator();
        private readonly DualHandFrameData _dualFrame = new DualHandFrameData();
        private readonly List<RaycastResult> _uiHits = new List<RaycastResult>(12);

        private ISpatialHandTracker _provider;
        private NexoraWorkspaceController _workspace;
        private PointerEventData _pointerData;

        private ISpatialInteractable _hovered;
        private ISpatialInteractable _grabbed;
        private SpatialWindow _focusedWindow;
        private WhiteboardApp _activeAirBoard;
        private WhiteboardDrawingSurface _activeAirBoardSurface;
        private bool _draggingWindow;
        private bool _pinchStartedOnUi;

        // Virtual Air Cursor overlay
        private RectTransform _cursorRect;
        private UnityEngine.UI.Image _cursorRing;
        private UnityEngine.UI.Image _cursorDot;

        public string ActiveProviderName => _provider != null
            ? _provider.ProviderName
            : "Touchscreen Primary (Hand Adapter Ready)";

        public bool IsHandTrackingActive => _provider != null && _provider.IsAvailable;
        public int DetectedHandCount => _provider != null ? _provider.DetectedHandCount : 0;
        public float InferenceLatencyMs => _provider != null ? _provider.InferenceLatencyMs : 0f;
        public RecognizedHandPose LastRecognizedPose { get; private set; } = RecognizedHandPose.None;
        public float LastMeasuredPinchRatio { get; private set; }

        public void RegisterProvider(ISpatialHandTracker provider) => _provider = provider;

        public void BindWorkspace(NexoraWorkspaceController workspace) => _workspace = workspace;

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
            newCloseThreshold = Mathf.Clamp(ratio * 0.55f, 0.20f, 0.38f);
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
            if (_workspace == null) _workspace = FindAnyObjectByType<NexoraWorkspaceController>();
            EnsureVirtualCursorOverlay();
        }

        private void Update()
        {
            // Touchscreen always takes priority over air gestures when fingers touch screen
            if (Touch.activeTouches.Count > 0 || _provider == null || !_provider.IsAvailable)
            {
                ReleaseActiveHandState();
                SetCursorVisible(false);
                LastRecognizedPose = RecognizedHandPose.None;
                return;
            }

            if (!_provider.TryGetLatestDualHands(_dualFrame) || _dualFrame.ActiveCount == 0)
            {
                ReleaseActiveHandState();
                SetCursorVisible(false);
                LastRecognizedPose = RecognizedHandPose.None;
                return;
            }

            var gesture = _evaluator.Evaluate(_dualFrame);
            LastRecognizedPose = gesture.ActivePose;
            LastMeasuredPinchRatio = gesture.LastPrimaryPinchRatio;

            if (!gesture.HasPrimaryHand)
            {
                ReleaseActiveHandState();
                SetCursorVisible(false);
                return;
            }

            Vector2 screenPos = new Vector2(
                gesture.SmoothedViewportPointer.x * Screen.width,
                gesture.SmoothedViewportPointer.y * Screen.height);
            UpdateCursorVisual(screenPos, gesture.IsPinching || gesture.DualPinching);

            // Global discrete gestures (Open Palm -> Launcher, Closed Fist -> Toggle HUD, Swipe L/R -> Switch Apps)
            if (gesture.OpenPalmTriggered)
            {
                _workspace?.FocusOrOpenWindow("launcher");
            }
            if (gesture.ClosedFistTriggered)
            {
                _workspace?.ToggleHudVisibility();
            }
            if (gesture.SwipeDirection != 0)
            {
                _workspace?.CycleActiveApplication(gesture.SwipeDirection);
            }
            if (gesture.VerticalSwipeDirection != 0)
            {
                ApplyVerticalScrollAt(screenPos, gesture.VerticalSwipeDirection);
            }
            if (gesture.DoublePinchTriggered)
            {
                TriggerSecondaryActionAt(screenPos);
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
                return;
            }

            Camera cam = Camera.main;
            if (cam == null) return;
            Ray ray = cam.ScreenPointToRay(screenPos);

            if (gesture.PinchDown)
            {
                TryBeginAirInteraction(screenPos, ray);
            }
            else if (gesture.IsPinching && _activeAirBoard != null && _activeAirBoardSurface != null)
            {
                if (_activeAirBoardSurface.TryScreenPointToUv(screenPos, Camera.main, out Vector2 uv))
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
                if (_activeAirBoard != null)
                {
                    _activeAirBoard.EndStrokeUv();
                    _activeAirBoard = null;
                    _activeAirBoardSurface = null;
                }
                else if (_pinchStartedOnUi)
                {
                    FireUiClickAt(screenPos);
                }
                EndDragOnly();
                _pinchStartedOnUi = false;
            }
            else if (!_draggingWindow)
            {
                UpdateAirHover(ray);
            }
        }

        private void TryBeginAirInteraction(Vector2 screenPos, Ray ray)
        {
            if (EventSystem.current != null)
            {
                _pointerData ??= new PointerEventData(EventSystem.current);
                _pointerData.position = screenPos;
                _uiHits.Clear();
                EventSystem.current.RaycastAll(_pointerData, _uiHits);

                if (_uiHits.Count > 0)
                {
                    GameObject hitGo = _uiHits[0].gameObject;

                    // Support real-time air drawing with pinch + move over Whiteboard surface
                    var drawSurface = hitGo.GetComponentInParent<WhiteboardDrawingSurface>();
                    var wb = hitGo.GetComponentInParent<WhiteboardApp>();
                    if (drawSurface != null && wb != null && drawSurface.TryScreenPointToUv(screenPos, Camera.main, out Vector2 uv))
                    {
                        _activeAirBoardSurface = drawSurface;
                        _activeAirBoard = wb;
                        _activeAirBoard.BeginStrokeUv(uv);
                        var wbWin = hitGo.GetComponentInParent<SpatialWindow>();
                        if (wbWin != null) _focusedWindow = wbWin;
                        return;
                    }

                    var dragHandle = hitGo.GetComponentInParent<SpatialDragHandle>();
                    if (dragHandle != null && dragHandle.TargetWindow != null)
                    {
                        _grabbed = dragHandle.TargetWindow;
                        _focusedWindow = dragHandle.TargetWindow;
                        _draggingWindow = true;
                        _pinchStartedOnUi = false;
                        _grabbed.BeginSpatialDrag(ray, dragHandle.Kind);
                        return;
                    }

                    if (hitGo.GetComponentInParent<Button>() != null ||
                        hitGo.GetComponentInParent<Toggle>() != null ||
                        hitGo.GetComponentInParent<Selectable>() != null)
                    {
                        _pinchStartedOnUi = true;
                        var parentWin = hitGo.GetComponentInParent<SpatialWindow>();
                        if (parentWin != null) _focusedWindow = parentWin;
                        return;
                    }
                }
            }

            if (_hovered != null)
            {
                _grabbed = _hovered;
                if (_grabbed is SpatialWindow sw) _focusedWindow = sw;
                _draggingWindow = true;
                _pinchStartedOnUi = false;
                _grabbed.BeginSpatialDrag(ray, SpatialInteractionKind.Move);
            }
        }

        private void FireUiClickAt(Vector2 screenPos)
        {
            if (EventSystem.current == null) return;
            _pointerData ??= new PointerEventData(EventSystem.current);
            _pointerData.position = screenPos;
            _uiHits.Clear();
            EventSystem.current.RaycastAll(_pointerData, _uiHits);
            if (_uiHits.Count == 0) return;

            GameObject clickable = ExecuteEvents.GetEventHandler<IPointerClickHandler>(_uiHits[0].gameObject);
            if (clickable != null)
            {
                ExecuteEvents.Execute(clickable, _pointerData, ExecuteEvents.pointerClickHandler);
            }
        }

        private void UpdateAirHover(Ray ray)
        {
            ISpatialInteractable nextHover = Physics.Raycast(ray, out RaycastHit hit, 12f)
                ? hit.collider.GetComponentInParent<ISpatialInteractable>()
                : null;

            if (_hovered != nextHover)
            {
                _hovered?.SetHoverHighlight(false);
                _hovered = nextHover;
                _hovered?.SetHoverHighlight(true);
                if (_hovered is SpatialWindow sw) _focusedWindow = sw;
            }
        }

        private void ApplyVerticalScrollAt(Vector2 screenPos, int direction)
        {
            if (EventSystem.current == null) return;
            _pointerData ??= new PointerEventData(EventSystem.current);
            _pointerData.position = screenPos;
            _uiHits.Clear();
            EventSystem.current.RaycastAll(_pointerData, _uiHits);

            ScrollRect sr = null;
            if (_uiHits.Count > 0) sr = _uiHits[0].gameObject.GetComponentInParent<ScrollRect>();
            if (sr == null && _focusedWindow != null) sr = _focusedWindow.GetComponentInChildren<ScrollRect>(false);
            if (sr != null && sr.vertical)
            {
                sr.verticalNormalizedPosition = Mathf.Clamp01(sr.verticalNormalizedPosition + direction * 0.25f);
            }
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
            var modelViewer = target.GetComponent<ModelViewerApp>();
            if (modelViewer != null)
            {
                modelViewer.ToggleWireframe();
                return;
            }
            target.StepScale(target.UserScale > 1.20f ? -0.25f : 0.25f);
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
            EndDragOnly();
            _pinchStartedOnUi = false;
            if (_activeAirBoard != null)
            {
                _activeAirBoard.EndStrokeUv();
                _activeAirBoard = null;
                _activeAirBoardSurface = null;
            }
            if (_hovered != null)
            {
                _hovered.SetHoverHighlight(false);
                _hovered = null;
            }
        }

        private void EnsureVirtualCursorOverlay()
        {
            var canvasGo = new GameObject("AirHandCursorOverlay", typeof(RectTransform), typeof(Canvas));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;

            var cursorGo = new GameObject("Cursor", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            cursorGo.transform.SetParent(canvasGo.transform, false);
            _cursorRect = cursorGo.GetComponent<RectTransform>();
            _cursorRect.sizeDelta = new Vector2(28f, 28f);
            _cursorRing = cursorGo.GetComponent<UnityEngine.UI.Image>();
            _cursorRing.color = new Color(0.24f, 0.84f, 1.0f, 0.48f);
            _cursorRing.raycastTarget = false;

            var dotGo = new GameObject("Dot", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            dotGo.transform.SetParent(cursorGo.transform, false);
            var dotRt = dotGo.GetComponent<RectTransform>();
            dotRt.sizeDelta = new Vector2(10f, 10f);
            _cursorDot = dotGo.GetComponent<UnityEngine.UI.Image>();
            _cursorDot.color = Color.white;
            _cursorDot.raycastTarget = false;

            SetCursorVisible(false);
        }

        private void SetCursorVisible(bool visible)
        {
            if (_cursorRect != null && _cursorRect.gameObject.activeSelf != visible)
            {
                _cursorRect.gameObject.SetActive(visible);
            }
        }

        private void UpdateCursorVisual(Vector2 screenPos, bool pinching)
        {
            if (_cursorRect == null) return;
            SetCursorVisible(true);
            _cursorRect.position = screenPos;
            if (_cursorRing != null)
            {
                _cursorRing.color = pinching
                    ? new Color(0.18f, 0.96f, 0.68f, 0.88f)
                    : new Color(0.24f, 0.84f, 1.0f, 0.55f);
                _cursorRect.localScale = pinching ? Vector3.one * 0.78f : Vector3.one;
            }
            if (_cursorDot != null)
            {
                _cursorDot.color = pinching ? NexoraTheme.AccentEmerald : Color.white;
            }
        }
    }
}
