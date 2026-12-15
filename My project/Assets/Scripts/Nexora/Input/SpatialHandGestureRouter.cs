using UnityEngine;
using UnityEngine.InputSystem.EnhancedTouch;
using Nexora.Spatial;
using Touch = UnityEngine.InputSystem.EnhancedTouch.Touch;

namespace Nexora.Input
{
    /// <summary>
    /// Bridges any ISpatialHandTracker (e.g. ARCore/MediaPipe CPU frame bridge) to ISpatialInteractable windows
    /// while yielding gracefully whenever physical touchscreen interaction is active.
    /// </summary>
    public sealed class SpatialHandGestureRouter : MonoBehaviour
    {
        private readonly GestureFilterPipeline _filter = new GestureFilterPipeline();
        private ISpatialHandTracker _provider;
        private ISpatialInteractable _hovered;
        private ISpatialInteractable _grabbed;

        public string ActiveProviderName => _provider != null && _provider.IsAvailable
            ? _provider.ProviderName
            : "Touchscreen Primary (Hand Adapter Ready)";

        public bool IsHandTrackingActive => _provider != null && _provider.IsAvailable;

        public void RegisterProvider(ISpatialHandTracker provider)
        {
            _provider = provider;
            _filter.Reset();
        }

        private void Update()
        {
            // Touchscreen always takes reliable priority over air gestures if fingers touch screen
            if (Touch.activeTouches.Count > 0 || _provider == null || !_provider.IsAvailable)
            {
                ReleaseActiveHandState();
                return;
            }

            if (!_provider.TryGetLatestHand(out var rawFrame))
            {
                ReleaseActiveHandState();
                return;
            }

            var filtered = _filter.Step(rawFrame);
            if (!filtered.HasHand)
            {
                ReleaseActiveHandState();
                return;
            }

            Camera cam = Camera.main;
            if (cam == null) return;
            Ray ray = new Ray(cam.transform.position, (filtered.SmoothedPointerWorld - cam.transform.position).normalized);

            if (filtered.PinchDown && _hovered != null)
            {
                _grabbed = _hovered;
                _grabbed.BeginSpatialDrag(ray, SpatialInteractionKind.Move);
            }
            else if (filtered.IsPinching && _grabbed != null)
            {
                _grabbed.UpdateSpatialDrag(ray, SpatialInteractionKind.Move);
            }
            else if (filtered.PinchUp && _grabbed != null)
            {
                _grabbed.EndSpatialDrag();
                _grabbed = null;
            }
            else if (_grabbed == null)
            {
                ISpatialInteractable nextHover = Physics.Raycast(ray, out RaycastHit hit, 12f)
                    ? hit.collider.GetComponentInParent<ISpatialInteractable>()
                    : null;

                if (_hovered != nextHover)
                {
                    _hovered?.SetHoverHighlight(false);
                    _hovered = nextHover;
                    _hovered?.SetHoverHighlight(true);
                }
            }
        }

        private void ReleaseActiveHandState()
        {
            if (_grabbed != null)
            {
                _grabbed.EndSpatialDrag();
                _grabbed = null;
            }
            if (_hovered != null)
            {
                _hovered.SetHoverHighlight(false);
                _hovered = null;
            }
        }
    }
}
