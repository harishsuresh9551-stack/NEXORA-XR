using System;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Nexora.Core;

namespace Nexora.Spatial
{
    public enum SpatialWindowState
    {
        Closed,
        Minimized,
        Open
    }

    /// <summary>
    /// World-space translucent spatial glass window supporting smooth spring open/close/minimize animations,
    /// spherical 3D drag, pinch-to-zoom scaling, rotation, focus elevation, and extensible pointer hooks.
    /// </summary>
    [RequireComponent(typeof(Canvas), typeof(CanvasGroup), typeof(GraphicRaycaster))]
    public sealed class SpatialWindow : MonoBehaviour, ISpatialInteractable
    {
        [Header("Window Identity")]
        [SerializeField] private string windowId;
        [SerializeField] private string displayTitle;
        [SerializeField] private bool startOpen = true;
        [SerializeField] private bool allowClose = true;

        [Header("Spatial Bounds")]
        [SerializeField] private float minScale = 0.55f;
        [SerializeField] private float maxScale = 1.85f;

        private Canvas _canvas;
        private CanvasGroup _canvasGroup;
        private BoxCollider _collider;
        private RectTransform _rectTransform;
        private UnityEngine.UI.Image _glassBodyImage;
        private UnityEngine.UI.Image _borderImage;
        private UnityEngine.UI.Image _shadowImage;
        private TextMeshProUGUI _scaleBadge;

        private Vector3 _defaultLocalPos;
        private Quaternion _defaultLocalRot;
        private Vector3 _defaultLocalScale = Vector3.one;

        private Vector3 _targetLocalPos;
        private Quaternion _targetLocalRot;
        private float _userScale = 1.0f;
        private float _workspaceScaleMultiplier = 1.0f;
        private float _animScale = 1.0f;
        private float _targetAnimScale = 1.0f;
        private float _alpha = 1.0f;
        private float _targetAlpha = 1.0f;
        private float _glassOpacity = 0.82f;
        private float _badgeTimer;

        private SpatialWindowState _state = SpatialWindowState.Open;
        private bool _hovered;
        private bool _isDragging;
        private bool _isMaximized;
        private float _preMaxScale = 1.0f;
        private bool _followView;
        private Transform _worldParent;
        private Camera _worldCamera;
        private float _followHeightOffset = 0.05f;
        private float _followDistance = 1.32f;
        private UnityEngine.UI.Image _followBtnImg;
        private UnityEngine.UI.Image _maxBtnImg;

        // Drag solver state
        private Vector3 _dragPlaneNormal;
        private float _dragDistance;
        private Vector3 _dragGrabOffsetWorld;
        private Vector3 _dragStartHitWorld;
        private Quaternion _dragStartRot;
        private float _dragStartScale;
        private SpatialInteractionKind _activeKind;

        public string WindowId => windowId;
        public string DisplayTitle => displayTitle;
        public Transform SpatialTransform => transform;
        public bool IsOpen => _state == SpatialWindowState.Open;
        public SpatialWindowState State => _state;
        public float UserScale => _userScale;
        public bool IsMaximized => _isMaximized;
        public bool IsViewFollowing => _followView;
        public Vector3 TargetLocalPos => _targetLocalPos;
        public Quaternion TargetLocalRot => _targetLocalRot;

        public event Action<SpatialWindow, SpatialWindowState> StateChanged;
        public event Action<SpatialWindow> Focused;
        public event Action<SpatialWindow> DragEnded;

        public void InitializeWindow(
            string id,
            string title,
            bool openInitially,
            bool canClose,
            Vector2 pixelSize,
            float worldMetersPerPixel,
            Vector3 localPos,
            Quaternion localRot,
            UnityEngine.UI.Image glassBody,
            UnityEngine.UI.Image border,
            UnityEngine.UI.Image shadow,
            TextMeshProUGUI scaleBadge)
        {
            windowId = id;
            displayTitle = title;
            startOpen = openInitially;
            allowClose = canClose;

            _canvas = GetComponent<Canvas>();
            _canvas.renderMode = RenderMode.WorldSpace;

            _canvasGroup = GetComponent<CanvasGroup>();
            _rectTransform = GetComponent<RectTransform>();
            _rectTransform.sizeDelta = pixelSize;

            _defaultLocalPos = localPos;
            _defaultLocalRot = localRot;
            _defaultLocalScale = Vector3.one * worldMetersPerPixel;

            _targetLocalPos = localPos;
            _targetLocalRot = localRot;
            _worldParent = transform.parent;
            _followHeightOffset = localPos.y;
            transform.localPosition = localPos;
            transform.localRotation = localRot;
            transform.localScale = _defaultLocalScale;

            _collider = GetComponent<BoxCollider>();
            if (_collider == null) _collider = gameObject.AddComponent<BoxCollider>();
            _collider.size = new Vector3(pixelSize.x, pixelSize.y, 18f);
            _collider.center = Vector3.zero;

            _glassBodyImage = glassBody;
            _borderImage = border;
            _shadowImage = shadow;
            _scaleBadge = scaleBadge;

            ApplyInitialStateImmediate(openInitially ? SpatialWindowState.Open : SpatialWindowState.Closed);
        }

        private void Awake()
        {
            if (_canvas == null) _canvas = GetComponent<Canvas>();
            if (_canvasGroup == null) _canvasGroup = GetComponent<CanvasGroup>();
            if (_rectTransform == null) _rectTransform = GetComponent<RectTransform>();
            if (_collider == null) _collider = GetComponent<BoxCollider>();
        }

        private void Update()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);

            // Smooth optional body/gaze-follow mode without rigid head-locked discomfort
            if (_followView && _state == SpatialWindowState.Open && !_isDragging && _worldCamera != null)
            {
                Vector3 flatFwd = _worldCamera.transform.forward;
                flatFwd.y = 0f;
                if (flatFwd.sqrMagnitude < 0.001f) flatFwd = Vector3.forward;
                flatFwd.Normalize();

                Vector3 desiredWorldPos = _worldCamera.transform.position + flatFwd * _followDistance + Vector3.up * _followHeightOffset;
                Quaternion desiredWorldRot = Quaternion.LookRotation(flatFwd, Vector3.up);
                float followT = 1f - Mathf.Exp(-4.2f * dt);

                if (_worldParent != null)
                {
                    Vector3 targetInParent = _worldParent.InverseTransformPoint(desiredWorldPos);
                    Quaternion rotInParent = Quaternion.Inverse(_worldParent.rotation) * desiredWorldRot;
                    _targetLocalPos = Vector3.Lerp(_targetLocalPos, targetInParent, followT);
                    _targetLocalRot = Quaternion.Slerp(_targetLocalRot, rotInParent, followT);
                }
                else
                {
                    _targetLocalPos = Vector3.Lerp(_targetLocalPos, desiredWorldPos, followT);
                    _targetLocalRot = Quaternion.Slerp(_targetLocalRot, desiredWorldRot, followT);
                }
            }

            float t = 1f - Mathf.Exp(-14f * dt);

            transform.localPosition = Vector3.Lerp(transform.localPosition, _targetLocalPos, t);
            transform.localRotation = Quaternion.Slerp(transform.localRotation, _targetLocalRot, t);

            _animScale = Mathf.Lerp(_animScale, _targetAnimScale, t);
            _alpha = Mathf.Lerp(_alpha, _targetAlpha, t);

            float finalScale = Mathf.Max(0.001f, _userScale * _workspaceScaleMultiplier * _animScale);
            transform.localScale = _defaultLocalScale * finalScale;

            if (_canvasGroup != null)
            {
                _canvasGroup.alpha = _alpha;
                bool interactable = _state == SpatialWindowState.Open && _alpha > 0.2f;
                _canvasGroup.interactable = interactable;
                _canvasGroup.blocksRaycasts = interactable;
            }

            if (_collider != null)
            {
                _collider.enabled = _state == SpatialWindowState.Open;
            }

            if (_scaleBadge != null)
            {
                if (_badgeTimer > 0f)
                {
                    _badgeTimer -= dt;
                    _scaleBadge.gameObject.SetActive(true);
                }
                else if (_scaleBadge.gameObject.activeSelf && !_isDragging)
                {
                    _scaleBadge.gameObject.SetActive(false);
                }
            }
        }

        public void SetWorldCamera(Camera cam)
        {
            _worldCamera = cam;
            if (_canvas != null)
            {
                _canvas.worldCamera = cam;
            }
        }

        public void SetChromeControlIndicators(UnityEngine.UI.Image followImg, UnityEngine.UI.Image maxImg)
        {
            _followBtnImg = followImg;
            _maxBtnImg = maxImg;
            RefreshChromeIndicators();
        }

        public void ToggleViewFollow()
        {
            _followView = !_followView;
            ShowBadge(_followView ? "Follow On" : "World Lock");
            RefreshChromeIndicators();
        }

        public void ToggleMaximize()
        {
            if (!_isMaximized)
            {
                _preMaxScale = _userScale;
                _userScale = Mathf.Min(maxScale, Mathf.Max(1.38f, _userScale + 0.30f));
                _isMaximized = true;
                ShowBadge("Maximized");
            }
            else
            {
                _userScale = Mathf.Clamp(_preMaxScale, minScale, maxScale);
                _isMaximized = false;
                ShowBadge($"Scale {Mathf.RoundToInt(_userScale * 100f)}%");
            }
            FocusWindow();
            RefreshChromeIndicators();
        }

        private void RefreshChromeIndicators()
        {
            if (_followBtnImg != null)
            {
                _followBtnImg.color = _followView ? new Color(0.14f, 0.56f, 0.78f, 0.94f) : NexoraTheme.TextSecondary;
            }
            if (_maxBtnImg != null)
            {
                _maxBtnImg.color = _isMaximized ? new Color(0.14f, 0.56f, 0.78f, 0.94f) : NexoraTheme.AccentCyan;
            }
        }

        public void SetSortingOrder(int order)
        {
            if (_canvas != null)
            {
                _canvas.overrideSorting = true;
                _canvas.sortingOrder = order;
            }
        }

        public void SetUserScaleDirect(float targetScale)
        {
            _userScale = Mathf.Clamp(targetScale, minScale, maxScale);
            ShowBadge($"Size {Mathf.RoundToInt(_userScale * 100f)}%");
        }

        public void SetGlassOpacity(float opacity)
        {
            _glassOpacity = Mathf.Clamp(opacity, 0.35f, 0.96f);
            if (_glassBodyImage != null)
            {
                Color c = NexoraTheme.GlassDarkBase;
                c.a = _glassOpacity;
                _glassBodyImage.color = c;
            }
            if (_shadowImage != null)
            {
                Color s = NexoraTheme.SoftShadowColor;
                s.a = _glassOpacity * 0.58f;
                _shadowImage.color = s;
            }
        }

        public void SetWorkspaceScale(float scale)
        {
            _workspaceScaleMultiplier = Mathf.Clamp(scale, 0.65f, 1.45f);
        }

        public void ApplyInitialStateImmediate(SpatialWindowState initial)
        {
            _state = initial;
            _targetAnimScale = initial == SpatialWindowState.Open ? 1f : 0.72f;
            _animScale = _targetAnimScale;
            _targetAlpha = initial == SpatialWindowState.Open ? 1f : 0f;
            _alpha = _targetAlpha;
            if (_canvasGroup != null)
            {
                _canvasGroup.alpha = _alpha;
                _canvasGroup.interactable = initial == SpatialWindowState.Open;
                _canvasGroup.blocksRaycasts = initial == SpatialWindowState.Open;
            }
            if (_collider != null) _collider.enabled = initial == SpatialWindowState.Open;
        }

        public void OpenWindow()
        {
            if (_state == SpatialWindowState.Open)
            {
                FocusWindow();
                return;
            }

            _state = SpatialWindowState.Open;
            _targetAnimScale = 1f;
            _targetAlpha = 1f;
            FocusWindow();
            StateChanged?.Invoke(this, _state);
        }

        public void MinimizeWindow()
        {
            if (_state == SpatialWindowState.Minimized) return;
            _state = SpatialWindowState.Minimized;
            _targetAnimScale = 0.72f;
            _targetAlpha = 0f;
            StateChanged?.Invoke(this, _state);
        }

        public void CloseWindow()
        {
            if (!allowClose)
            {
                MinimizeWindow();
                return;
            }
            if (_state == SpatialWindowState.Closed) return;
            _state = SpatialWindowState.Closed;
            _targetAnimScale = 0.68f;
            _targetAlpha = 0f;
            StateChanged?.Invoke(this, _state);
        }

        public void ToggleWindow()
        {
            if (_state == SpatialWindowState.Open) MinimizeWindow();
            else OpenWindow();
        }

        public void ResetTransformToDefault()
        {
            _followView = false;
            _isMaximized = false;
            _preMaxScale = 1.0f;
            _targetLocalPos = _defaultLocalPos;
            _targetLocalRot = _defaultLocalRot;
            _userScale = 1.0f;
            _state = startOpen ? SpatialWindowState.Open : SpatialWindowState.Closed;
            _targetAnimScale = _state == SpatialWindowState.Open ? 1f : 0.72f;
            _targetAlpha = _state == SpatialWindowState.Open ? 1f : 0f;
            RefreshChromeIndicators();
            StateChanged?.Invoke(this, _state);
        }

        public void SetHoverHighlight(bool hovered)
        {
            _hovered = hovered;
            RefreshBorderColor();
        }

        public void FocusWindow()
        {
            if (_canvas != null)
            {
                // Keep window above siblings smoothly via subtle forward nudge on selection if desired
                Focused?.Invoke(this);
            }
            RefreshBorderColor();
        }

        public void ApplySpatialScaleDelta(float scaleFactor)
        {
            _userScale = Mathf.Clamp(_userScale * scaleFactor, minScale, maxScale);
            ShowBadge($"Scale {Mathf.RoundToInt(_userScale * 100f)}%");
        }

        public void ApplySpatialRotationDelta(float yawDegrees, float pitchDegrees = 0f)
        {
            Quaternion deltaYaw = Quaternion.Euler(pitchDegrees, yawDegrees, 0f);
            _targetLocalRot = _targetLocalRot * deltaYaw;
            ShowBadge("Oriented");
        }

        public void StepScale(float delta)
        {
            _userScale = Mathf.Clamp(_userScale + delta, minScale, maxScale);
            ShowBadge($"Scale {Mathf.RoundToInt(_userScale * 100f)}%");
        }

        public void AdjustDistance(float deltaMeters)
        {
            Vector3 radialDir = new Vector3(_targetLocalPos.x, 0f, _targetLocalPos.z + 1.45f).normalized;
            if (radialDir.sqrMagnitude < 0.001f) radialDir = Vector3.forward;
            Vector3 candidate = _targetLocalPos + radialDir * deltaMeters;
            candidate.z = Mathf.Clamp(candidate.z, -0.75f, 1.35f);
            _targetLocalPos = candidate;
            ShowBadge($"Depth {1.45f + candidate.z:0.00}m");
        }

        public void SetPoseDirect(Vector3 localPos, Quaternion localRot, float userScale, SpatialWindowState state, string badge = null)
        {
            _targetLocalPos = localPos;
            _targetLocalRot = localRot;
            _userScale = Mathf.Clamp(userScale, minScale, maxScale);
            if (_state != state)
            {
                _state = state;
                _targetAnimScale = _state == SpatialWindowState.Open ? 1f : 0.72f;
                _targetAlpha = _state == SpatialWindowState.Open ? 1f : 0f;
                StateChanged?.Invoke(this, _state);
            }
            if (!string.IsNullOrEmpty(badge)) ShowBadge(badge);
        }

        public void BeginSpatialDrag(Ray pointerRay, SpatialInteractionKind kind)
        {
            _isDragging = true;
            _activeKind = kind;
            FocusWindow();

            _dragPlaneNormal = -transform.forward;
            var plane = new Plane(_dragPlaneNormal, transform.position);
            if (plane.Raycast(pointerRay, out float enter))
            {
                _dragStartHitWorld = pointerRay.GetPoint(enter);
                _dragGrabOffsetWorld = transform.position - _dragStartHitWorld;
                _dragDistance = Vector3.Distance(pointerRay.origin, transform.position);
            }
            else
            {
                _dragDistance = 1.45f;
                _dragStartHitWorld = pointerRay.GetPoint(_dragDistance);
                _dragGrabOffsetWorld = Vector3.zero;
            }

            _dragStartRot = _targetLocalRot;
            _dragStartScale = _userScale;
            RefreshBorderColor();
        }

        public void UpdateSpatialDrag(Ray pointerRay, SpatialInteractionKind kind)
        {
            if (!_isDragging) return;
            Transform parent = transform.parent;

            if (kind == SpatialInteractionKind.Move)
            {
                // Spherical arc movement at constant comfortable depth so dragging stays ergonomic around the user
                Vector3 hitWorld = pointerRay.origin + pointerRay.direction.normalized * _dragDistance + _dragGrabOffsetWorld;
                if (parent != null)
                {
                    Vector3 localPos = parent.InverseTransformPoint(hitWorld);
                    localPos.y = Mathf.Clamp(localPos.y, -0.55f, 0.72f);
                    localPos.z = Mathf.Clamp(localPos.z, -0.95f, 1.35f);
                    _targetLocalPos = localPos;

                    // Gently orient panel toward local origin (user eye axis) so curved workspace stays legible
                    Vector3 toUser = new Vector3(-localPos.x, 0f, -localPos.z - 0.1f);
                    if (toUser.sqrMagnitude > 0.001f)
                    {
                        _targetLocalRot = Quaternion.LookRotation(-toUser.normalized, Vector3.up);
                    }
                }
                ShowBadge("Moving");
            }
            else if (kind == SpatialInteractionKind.Rotate)
            {
                var plane = new Plane(_dragPlaneNormal, transform.position);
                if (plane.Raycast(pointerRay, out float enter))
                {
                    Vector3 curHit = pointerRay.GetPoint(enter);
                    Vector3 localDelta = transform.InverseTransformVector(curHit - _dragStartHitWorld);
                    float yaw = Mathf.Clamp(-localDelta.x * 160f, -65f, 65f);
                    float pitch = Mathf.Clamp(localDelta.y * 90f, -30f, 30f);
                    _targetLocalRot = _dragStartRot * Quaternion.Euler(pitch, yaw, 0f);
                }
                ShowBadge("Rotating");
            }
            else if (kind == SpatialInteractionKind.Resize)
            {
                var plane = new Plane(_dragPlaneNormal, transform.position);
                if (plane.Raycast(pointerRay, out float enter))
                {
                    Vector3 curHit = pointerRay.GetPoint(enter);
                    Vector3 localDelta = transform.InverseTransformVector(curHit - _dragStartHitWorld);
                    float factor = 1f + (localDelta.x - localDelta.y) * 0.0018f;
                    _userScale = Mathf.Clamp(_dragStartScale * factor, minScale, maxScale);
                }
                ShowBadge($"Size {Mathf.RoundToInt(_userScale * 100f)}%");
            }
        }

        public void EndSpatialDrag()
        {
            _isDragging = false;
            RefreshBorderColor();
            DragEnded?.Invoke(this);
        }

        private void ShowBadge(string msg)
        {
            if (_scaleBadge == null) return;
            _scaleBadge.text = msg;
            _badgeTimer = 0.85f;
        }

        private void RefreshBorderColor()
        {
            if (_borderImage == null) return;
            if (_isDragging)
            {
                _borderImage.color = NexoraTheme.AccentCyan;
            }
            else if (_hovered)
            {
                _borderImage.color = new Color(NexoraTheme.AccentCyan.r, NexoraTheme.AccentCyan.g, NexoraTheme.AccentCyan.b, 0.72f);
            }
            else
            {
                _borderImage.color = NexoraTheme.GlassBorderSpec;
            }
        }
    }
}
