using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.EnhancedTouch;
using Touch = UnityEngine.InputSystem.EnhancedTouch.Touch;

namespace Nexora.Spatial
{
    /// <summary>
    /// Handles touchscreen spatial manipulation:
    /// - Single-finger drag on window grab handles (move / rotate / resize) or tagged frame drag zones
    /// - Two-finger touchscreen pinch-to-zoom & twist rotation on spatial windows
    /// - Editor Mouse wheel/drag fallback for rapid validation
    /// Designed against ISpatialInteractable so future hand tracking plugs into the exact same methods.
    /// </summary>
    public sealed class SpatialGestureController : MonoBehaviour
    {
        [SerializeField] private Camera targetCamera;

        private readonly List<RaycastResult> _uiResults = new List<RaycastResult>(12);
        private PointerEventData _pointerData;
        private ISpatialInteractable _activeDragTarget;
        private SpatialInteractionKind _activeDragKind;
        private int _activeFingerId = -1;

        // Multi-touch pinch & twist state
        private SpatialWindow _pinchTarget;
        private float _prevPinchDist;
        private float _prevPinchAngle;

        public void SetTargetCamera(Camera cam)
        {
            targetCamera = cam;
        }

        private void OnEnable()
        {
            EnhancedTouchSupport.Enable();
        }

        private void OnDisable()
        {
            if (_activeDragTarget != null)
            {
                _activeDragTarget.EndSpatialDrag();
                _activeDragTarget = null;
            }
            EnhancedTouchSupport.Disable();
        }

        private void Update()
        {
            if (targetCamera == null) targetCamera = Camera.main;
            if (targetCamera == null) return;

            var touches = Touch.activeTouches;
            if (touches.Count >= 2)
            {
                HandleTwoFingerPinchAndTwist(touches[0], touches[1]);
                return;
            }

            _pinchTarget = null;

            if (touches.Count == 1)
            {
                HandleSingleTouch(touches[0]);
            }
            else
            {
                if (_activeDragTarget != null && _activeFingerId >= 0)
                {
                    _activeDragTarget.EndSpatialDrag();
                    _activeDragTarget = null;
                    _activeFingerId = -1;
                }
                HandleMouseFallback();
            }
        }

        private void HandleSingleTouch(Touch touch)
        {
            var phase = touch.phase;
            Vector2 pos = touch.screenPosition;

            if (phase == UnityEngine.InputSystem.TouchPhase.Began)
            {
                TryBeginDragAtScreenPoint(pos, touch.touchId);
            }
            else if ((phase == UnityEngine.InputSystem.TouchPhase.Moved || phase == UnityEngine.InputSystem.TouchPhase.Stationary) &&
                     _activeDragTarget != null && touch.touchId == _activeFingerId)
            {
                _activeDragTarget.UpdateSpatialDrag(targetCamera.ScreenPointToRay(pos), _activeDragKind);
            }
            else if ((phase == UnityEngine.InputSystem.TouchPhase.Ended || phase == UnityEngine.InputSystem.TouchPhase.Canceled) &&
                     _activeDragTarget != null && touch.touchId == _activeFingerId)
            {
                _activeDragTarget.EndSpatialDrag();
                _activeDragTarget = null;
                _activeFingerId = -1;
            }
        }

        private void HandleTwoFingerPinchAndTwist(Touch t0, Touch t1)
        {
            if (_activeDragTarget != null)
            {
                _activeDragTarget.EndSpatialDrag();
                _activeDragTarget = null;
                _activeFingerId = -1;
            }

            Vector2 p0 = t0.screenPosition;
            Vector2 p1 = t1.screenPosition;
            float dist = Vector2.Distance(p0, p1);
            float angle = Mathf.Atan2(p1.y - p0.y, p1.x - p0.x) * Mathf.Rad2Deg;

            if (_pinchTarget == null)
            {
                Vector2 midpoint = (p0 + p1) * 0.5f;
                _pinchTarget = FindSpatialWindowAt(midpoint) ?? FindSpatialWindowAt(p0) ?? FindSpatialWindowAt(p1);
                _prevPinchDist = dist;
                _prevPinchAngle = angle;
                if (_pinchTarget != null) _pinchTarget.FocusWindow();
                return;
            }

            if (dist > 10f && _prevPinchDist > 10f)
            {
                float ratio = dist / _prevPinchDist;
                if (Mathf.Abs(ratio - 1f) > 0.002f)
                {
                    _pinchTarget.ApplySpatialScaleDelta(ratio);
                }
            }

            float angleDelta = Mathf.DeltaAngle(_prevPinchAngle, angle);
            if (Mathf.Abs(angleDelta) > 0.25f)
            {
                _pinchTarget.ApplySpatialRotationDelta(-angleDelta * 0.55f);
            }

            _prevPinchDist = dist;
            _prevPinchAngle = angle;
        }

        private void HandleMouseFallback()
        {
            var mouse = Mouse.current;
            if (mouse == null) return;

            Vector2 pos = mouse.position.ReadValue();

            if (mouse.leftButton.wasPressedThisFrame)
            {
                TryBeginDragAtScreenPoint(pos, -99);
            }
            else if (mouse.leftButton.isPressed && _activeDragTarget != null && _activeFingerId == -99)
            {
                _activeDragTarget.UpdateSpatialDrag(targetCamera.ScreenPointToRay(pos), _activeDragKind);
            }
            else if (mouse.leftButton.wasReleasedThisFrame && _activeDragTarget != null && _activeFingerId == -99)
            {
                _activeDragTarget.EndSpatialDrag();
                _activeDragTarget = null;
                _activeFingerId = -1;
            }

            // Mouse wheel zoom over any hovered SpatialWindow (with Ctrl held or directly over window frame)
            float scrollY = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scrollY) > 0.01f)
            {
                var kb = Keyboard.current;
                if (kb != null && (kb.ctrlKey.isPressed || kb.shiftKey.isPressed))
                {
                    var win = FindSpatialWindowAt(pos);
                    if (win != null)
                    {
                        float factor = scrollY > 0 ? 1.07f : 0.935f;
                        win.ApplySpatialScaleDelta(factor);
                    }
                }
            }
        }

        private void TryBeginDragAtScreenPoint(Vector2 screenPos, int fingerId)
        {
            if (EventSystem.current == null) return;
            _pointerData ??= new PointerEventData(EventSystem.current);
            _pointerData.position = screenPos;

            _uiResults.Clear();
            EventSystem.current.RaycastAll(_pointerData, _uiResults);

            if (_uiResults.Count > 0)
            {
                var hitGo = _uiResults[0].gameObject;
                bool overControl = hitGo.GetComponentInParent<UnityEngine.UI.Selectable>() != null ||
                                   hitGo.GetComponentInParent<UnityEngine.UI.ScrollRect>() != null;
                var dragHandle = !overControl ? hitGo.GetComponentInParent<SpatialDragHandle>() : hitGo.GetComponent<SpatialDragHandle>();
                if (dragHandle != null && dragHandle.TargetWindow != null)
                {
                    _activeDragTarget = dragHandle.TargetWindow;
                    _activeDragKind = dragHandle.Kind;
                    _activeFingerId = fingerId;
                    _activeDragTarget.BeginSpatialDrag(targetCamera.ScreenPointToRay(screenPos), _activeDragKind);
                    return;
                }

                // Focus window when interacting with any button inside it
                var win = hitGo.GetComponentInParent<SpatialWindow>();
                if (win != null) win.FocusWindow();
                return;
            }

            // Fallback: 3D physics raycast if touching collider edge outside UI elements
            var ray = targetCamera.ScreenPointToRay(screenPos);
            if (Physics.Raycast(ray, out RaycastHit hit, 12f))
            {
                var interactable = hit.collider.GetComponentInParent<ISpatialInteractable>();
                if (interactable != null)
                {
                    _activeDragTarget = interactable;
                    _activeDragKind = SpatialInteractionKind.Move;
                    _activeFingerId = fingerId;
                    _activeDragTarget.BeginSpatialDrag(ray, SpatialInteractionKind.Move);
                }
            }
        }

        private SpatialWindow FindSpatialWindowAt(Vector2 screenPos)
        {
            if (EventSystem.current != null)
            {
                _pointerData ??= new PointerEventData(EventSystem.current);
                _pointerData.position = screenPos;
                _uiResults.Clear();
                EventSystem.current.RaycastAll(_pointerData, _uiResults);
                if (_uiResults.Count > 0)
                {
                    var win = _uiResults[0].gameObject.GetComponentInParent<SpatialWindow>();
                    if (win != null) return win;
                }
            }

            var ray = targetCamera.ScreenPointToRay(screenPos);
            if (Physics.Raycast(ray, out RaycastHit hit, 12f))
            {
                return hit.collider.GetComponentInParent<SpatialWindow>();
            }
            return null;
        }
    }

    /// <summary>
    /// Marks UI elements (grab pills, header bars, rotate handles, resize corners) as spatial manipulation targets.
    /// </summary>
    public sealed class SpatialDragHandle : MonoBehaviour
    {
        public SpatialWindow TargetWindow;
        public SpatialInteractionKind Kind = SpatialInteractionKind.Move;
    }
}
