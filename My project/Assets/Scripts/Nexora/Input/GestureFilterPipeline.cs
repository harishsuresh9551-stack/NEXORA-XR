using System;
using UnityEngine;

namespace Nexora.Input
{
    public sealed class OneEuroScalarFilter
    {
        private bool _initialized;
        private float _prevRaw;
        private float _prevFiltered;
        private float _prevVel;
        private double _prevTime;

        public float Update(float raw, double timeSeconds, float minCutoff = 2.0f, float beta = 18.0f, float dCutoff = 12.0f)
        {
            if (!_initialized || timeSeconds - _prevTime > 0.25)
            {
                _initialized = true;
                _prevRaw = raw;
                _prevFiltered = raw;
                _prevVel = 0f;
                _prevTime = timeSeconds;
                return raw;
            }

            float dt = Mathf.Max(0.001f, (float)(timeSeconds - _prevTime));
            float rawVel = (raw - _prevRaw) / dt;
            float alphaD = Alpha(dCutoff, dt);
            float vel = Mathf.Lerp(_prevVel, rawVel, alphaD);
            float cutoff = minCutoff + beta * Mathf.Abs(vel);
            float filtered = Mathf.Lerp(_prevFiltered, raw, Alpha(cutoff, dt));

            _prevRaw = raw;
            _prevFiltered = filtered;
            _prevVel = vel;
            _prevTime = timeSeconds;
            return filtered;
        }

        public void Reset() => _initialized = false;

        private static float Alpha(float cutoff, float dt)
        {
            float tau = 1f / (2f * Mathf.PI * Mathf.Max(0.01f, cutoff));
            return 1f / (1f + tau / dt);
        }
    }

    public struct FilteredHandGestureState
    {
        public bool HasHand;
        public Vector3 SmoothedPointerWorld;
        public float PinchRatio;
        public bool IsPinching;
        public bool PinchDown;
        public bool PinchUp;
    }

    /// <summary>
    /// Normalized hand-size pinch detection with hysteresis, One-Euro jitter smoothing,
    /// and accidental click suppression (dwell & minimum travel stability).
    /// </summary>
    public sealed class GestureFilterPipeline
    {
        private readonly OneEuroScalarFilter _fx = new OneEuroScalarFilter();
        private readonly OneEuroScalarFilter _fy = new OneEuroScalarFilter();
        private readonly OneEuroScalarFilter _fz = new OneEuroScalarFilter();

        private readonly float _pinchCloseRatio;
        private readonly float _pinchReleaseRatio;
        private readonly float _minHoldSeconds;

        private bool _pinching;
        private double _pinchStartTime;
        private Vector3 _pinchAnchorPos;
        private bool _pinchConfirmed;

        public GestureFilterPipeline(float pinchCloseRatio = 0.28f, float pinchReleaseRatio = 0.41f, float minHoldSeconds = 0.04f)
        {
            _pinchCloseRatio = pinchCloseRatio;
            _pinchReleaseRatio = pinchReleaseRatio;
            _minHoldSeconds = minHoldSeconds;
        }

        public static float ComputeNormalizedPinchRatio(in HandFrameData frame)
        {
            float spanA = Vector3.Distance(frame.WristWorld, frame.MiddleKnuckleWorld);
            float spanB = Vector3.Distance(frame.IndexKnuckleWorld, frame.PinkyKnuckleWorld);
            float palmSpan = Mathf.Max(0.02f, (spanA + spanB) * 0.5f);
            return Vector3.Distance(frame.ThumbTipWorld, frame.IndexTipWorld) / palmSpan;
        }

        public FilteredHandGestureState Step(in HandFrameData frame)
        {
            if (!frame.HasHand || frame.Confidence < 0.45f)
            {
                bool wasConfirmed = _pinchConfirmed;
                Reset();
                return new FilteredHandGestureState { HasHand = false, PinchUp = wasConfirmed };
            }

            Vector3 smoothed = new Vector3(
                _fx.Update(frame.IndexTipWorld.x, frame.TimestampSeconds),
                _fy.Update(frame.IndexTipWorld.y, frame.TimestampSeconds),
                _fz.Update(frame.IndexTipWorld.z, frame.TimestampSeconds));

            float ratio = ComputeNormalizedPinchRatio(frame);
            float threshold = _pinching ? _pinchReleaseRatio : _pinchCloseRatio;
            bool nextPinch = ratio < threshold;

            bool pinchDown = false;
            bool pinchUp = false;

            if (nextPinch && !_pinching)
            {
                _pinchStartTime = frame.TimestampSeconds;
                _pinchAnchorPos = smoothed;
                _pinchConfirmed = false;
            }
            else if (nextPinch && _pinching && !_pinchConfirmed)
            {
                // Accidental-input prevention: require hold dwell and small jitter threshold before confirming pinch
                if (frame.TimestampSeconds - _pinchStartTime >= _minHoldSeconds &&
                    Vector3.Distance(smoothed, _pinchAnchorPos) < 0.08f)
                {
                    _pinchConfirmed = true;
                    pinchDown = true;
                }
            }
            else if (!nextPinch && _pinching)
            {
                pinchUp = _pinchConfirmed;
                _pinchConfirmed = false;
            }

            _pinching = nextPinch;

            return new FilteredHandGestureState
            {
                HasHand = true,
                SmoothedPointerWorld = smoothed,
                PinchRatio = ratio,
                IsPinching = _pinchConfirmed,
                PinchDown = pinchDown,
                PinchUp = pinchUp
            };
        }

        public void Reset()
        {
            _fx.Reset();
            _fy.Reset();
            _fz.Reset();
            _pinching = false;
            _pinchConfirmed = false;
        }
    }

    public struct DualHandGestureOutput
    {
        public bool HasPrimaryHand;
        public bool HasDualHands;
        public Vector2 SmoothedViewportPointer;
        public bool IsPinching;
        public bool PinchDown;
        public bool PinchUp;
        public bool DoublePinchTriggered;
        public bool DualPinching;
        public float DualScaleRatioDelta;
        public float DualRotationDeltaDeg;
        public bool OpenPalmTriggered;
        public bool PalmUpTriggered;
        public bool RecenterTriggered;
        public bool ClosedFistTriggered;
        public int SwipeDirection; // -1 = Left, +1 = Right, 0 = None
        public int VerticalSwipeDirection; // -1 = Down, +1 = Up, 0 = None
        public bool ScrollActive;
        public Vector2 ScrollDelta;
        public bool ThumbsUpTriggered;
        public RecognizedHandPose ActivePose;
        public float LastPrimaryPinchRatio;
    }

    /// <summary>
    /// Full dual-hand 21-landmark gesture recognizer with hysteresis, One-Euro pointer smoothing,
    /// aspect-preserving camera mapping, two-finger smooth scrolling, thumbs-up media control,
    /// accidental-activation dwell guards, and sensitivity scaling.
    /// </summary>
    public sealed class DualHandGestureEvaluator
    {
        private readonly OneEuroScalarFilter _ptrX = new OneEuroScalarFilter();
        private readonly OneEuroScalarFilter _ptrY = new OneEuroScalarFilter();

        private float _pinchCloseRatio = 0.28f;
        private float _pinchReleaseRatio = 0.41f;
        private float _sensitivity = 1.15f;
        private float _cameraAspect = 4f / 3f;
        private float _screenAspect = 16f / 9f;
        private bool _autoCalibrate = true;

        private bool _pinchRaw;
        private bool _pinchConfirmed;
        private double _pinchStartTime;
        private Vector2 _pinchAnchorPtr;

        private bool _dualPinchActive;
        private float _prevDualDist;
        private float _prevDualAngleDeg;

        private double _palmHoldStart = -1.0;
        private bool _palmFired;
        private double _palmUpHoldStart = -1.0;
        private bool _palmUpFired;
        private double _recenterHoldStart = -1.0;
        private bool _recenterFired;
        private double _lastRecenterCooldown = -10.0;
        private double _fistHoldStart = -1.0;
        private bool _fistFired;
        private double _thumbsUpHoldStart = -1.0;
        private bool _thumbsUpFired;
        private double _lastThumbsUpCooldown = -10.0;

        private bool _scrollActive;
        private Vector2 _prevScrollMid;

        private double _lastPinchDownTime = -10.0;
        private Vector2 _lastPinchDownPtr;

        private Vector2 _prevSwipeAnchor;
        private double _prevSwipeTime = -1.0;
        private double _lastSwipeTriggered = -10.0;

        public void SetCalibration(float pinchCloseRatio, float sensitivity)
        {
            _pinchCloseRatio = Mathf.Clamp(pinchCloseRatio, 0.16f, 0.44f);
            _pinchReleaseRatio = Mathf.Clamp(_pinchCloseRatio + 0.13f, 0.28f, 0.60f);
            _sensitivity = Mathf.Clamp(sensitivity, 0.60f, 1.85f);
        }

        public void ConfigureCameraMapping(float cameraAspect, float screenAspect, bool autoCalibrate)
        {
            if (cameraAspect > 0.2f && cameraAspect < 5f) _cameraAspect = cameraAspect;
            if (screenAspect > 0.2f && screenAspect < 5f) _screenAspect = screenAspect;
            _autoCalibrate = autoCalibrate;
        }

        private Vector2 RemapAspectAndSensitivity(float normX, float normYTopDown)
        {
            float vx = normX;
            float vy = 1f - normYTopDown;

            // Match aspect-fill cropping of the camera background so pointer reaches all screen corners naturally
            if (_screenAspect > _cameraAspect + 0.02f)
            {
                float visibleYFrac = Mathf.Clamp(_cameraAspect / _screenAspect, 0.35f, 1f);
                vy = 0.5f + (vy - 0.5f) / visibleYFrac;
            }
            else if (_cameraAspect > _screenAspect + 0.02f)
            {
                float visibleXFrac = Mathf.Clamp(_screenAspect / _cameraAspect, 0.35f, 1f);
                vx = 0.5f + (vx - 0.5f) / visibleXFrac;
            }

            vx = Mathf.Clamp01(0.5f + (vx - 0.5f) * _sensitivity);
            vy = Mathf.Clamp01(0.5f + (vy - 0.5f) * _sensitivity);
            return new Vector2(vx, vy);
        }

        public DualHandGestureOutput Evaluate(DualHandFrameData frame)
        {
            var output = new DualHandGestureOutput { DualScaleRatioDelta = 1.0f };
            if (frame == null || frame.ActiveCount == 0)
            {
                if (_pinchConfirmed) output.PinchUp = true;
                ResetState();
                return output;
            }

            SingleHandLandmarks h0 = frame.Hands[0].IsTracked ? frame.Hands[0] : frame.Hands[1];
            SingleHandLandmarks h1 = (frame.Hands[0].IsTracked && frame.Hands[1].IsTracked) ? frame.Hands[1] : null;
            if (h0 == null || !h0.IsTracked)
            {
                if (_pinchConfirmed) output.PinchUp = true;
                ResetState();
                return output;
            }

            double t = frame.TimestampSeconds;
            output.HasPrimaryHand = true;

            // 1. Index finger pointing virtual cursor with aspect-preserving remap + adjustable sensitivity
            Vector3 tip = h0.IndexTipNorm;
            Vector2 mapped = RemapAspectAndSensitivity(tip.x, tip.y);
            Vector2 smoothedPtr = new Vector2(_ptrX.Update(mapped.x, t), _ptrY.Update(mapped.y, t));
            output.SmoothedViewportPointer = smoothedPtr;

            // 2. Evaluate closed fist, thumbs up, and two-finger scroll before pinch to avoid accidental clicks
            bool fist = h0.IsClosedFist();
            bool thumbsUp = h0.IsThumbsUpPose();
            bool twoFinger = !fist && !thumbsUp && !_pinchConfirmed && h0.IsTwoFingerScrollPose();
            float ratio0 = h0.ComputeNormalizedPinchRatio();
            output.LastPrimaryPinchRatio = ratio0;
            bool nextPinch0 = !fist && !thumbsUp && !twoFinger && ratio0 < (_pinchRaw ? _pinchReleaseRatio : _pinchCloseRatio);
            if (nextPinch0 && !_pinchRaw)
            {
                _pinchStartTime = t;
                _pinchAnchorPtr = smoothedPtr;
                _pinchConfirmed = false;
            }
            else if (nextPinch0 && _pinchRaw && !_pinchConfirmed)
            {
                if (t - _pinchStartTime >= 0.04 && Vector2.Distance(smoothedPtr, _pinchAnchorPtr) < 0.08f)
                {
                    _pinchConfirmed = true;
                    output.PinchDown = true;

                    double sincePrev = t - _lastPinchDownTime;
                    if (sincePrev >= 0.12 && sincePrev <= 0.52 && Vector2.Distance(smoothedPtr, _lastPinchDownPtr) < 0.09f)
                    {
                        output.DoublePinchTriggered = true;
                        _lastPinchDownTime = -10.0;
                    }
                    else
                    {
                        _lastPinchDownTime = t;
                        _lastPinchDownPtr = smoothedPtr;
                    }
                }
            }
            else if (!nextPinch0 && _pinchRaw)
            {
                output.PinchUp = _pinchConfirmed;
                _pinchConfirmed = false;
            }
            _pinchRaw = nextPinch0;
            output.IsPinching = _pinchConfirmed;

            // 3. Dual-hand gestures: Two-hand pinch resize/rotate OR Dual Open Palms -> Dedicated Recenter
            if (h1 != null && h1.IsTracked)
            {
                output.HasDualHands = true;
                bool pinch1 = h1.ComputeNormalizedPinchRatio() < _pinchReleaseRatio;
                if ((_pinchConfirmed || nextPinch0) && pinch1)
                {
                    Vector2 pA = new Vector2(h0.IndexTipNorm.x, 1f - h0.IndexTipNorm.y);
                    Vector2 pB = new Vector2(h1.IndexTipNorm.x, 1f - h1.IndexTipNorm.y);
                    float dist = Vector2.Distance(pA, pB);
                    float ang = Mathf.Atan2(pB.y - pA.y, pB.x - pA.x) * Mathf.Rad2Deg;

                    if (!_dualPinchActive)
                    {
                        _dualPinchActive = true;
                        _prevDualDist = Mathf.Max(0.05f, dist);
                        _prevDualAngleDeg = ang;
                    }
                    else if (dist > 0.05f && _prevDualDist > 0.05f)
                    {
                        float ratioScale = dist / _prevDualDist;
                        if (Mathf.Abs(ratioScale - 1f) > 0.008f)
                            output.DualScaleRatioDelta = Mathf.Clamp(ratioScale, 0.85f, 1.15f);

                        float rotDelta = Mathf.DeltaAngle(_prevDualAngleDeg, ang);
                        if (Mathf.Abs(rotDelta) > 0.75f)
                            output.DualRotationDeltaDeg = Mathf.Clamp(-rotDelta * 0.75f, -15f, 15f);

                        _prevDualDist = dist;
                        _prevDualAngleDeg = ang;
                    }
                    output.DualPinching = true;
                    output.ActivePose = RecognizedHandPose.Pinch;
                    _palmHoldStart = -1.0;
                    _palmUpHoldStart = -1.0;
                    _recenterHoldStart = -1.0;
                    _fistHoldStart = -1.0;
                    return output;
                }

                if (!fist && !h1.IsClosedFist() && h0.CountExtendedFingers() >= 4 && h1.CountExtendedFingers() >= 4)
                {
                    if (_recenterHoldStart < 0.0)
                    {
                        _recenterHoldStart = t;
                        _recenterFired = false;
                    }
                    else if (!_recenterFired && t - _recenterHoldStart >= 0.60 && t - _lastRecenterCooldown >= 1.5)
                    {
                        _recenterFired = true;
                        _lastRecenterCooldown = t;
                        output.RecenterTriggered = true;
                    }
                    output.ActivePose = RecognizedHandPose.DualOpenPalmRecenter;
                    _palmHoldStart = -1.0;
                    _palmUpHoldStart = -1.0;
                    _fistHoldStart = -1.0;
                    return output;
                }
            }
            _dualPinchActive = false;
            _recenterHoldStart = -1.0;
            _recenterFired = false;

            if (output.DoublePinchTriggered)
            {
                output.ActivePose = RecognizedHandPose.DoublePinch;
                _palmHoldStart = -1.0;
                _fistHoldStart = -1.0;
                return output;
            }

            if (output.IsPinching)
            {
                output.ActivePose = RecognizedHandPose.Pinch;
                _palmHoldStart = -1.0;
                _fistHoldStart = -1.0;
                _thumbsUpHoldStart = -1.0;
                _scrollActive = false;
                return output;
            }

            // 4. Two-finger continuous scrolling (Index + Middle extended, Ring + Pinky curled)
            if (twoFinger)
            {
                Vector2 rawMid = h0.GetTwoFingerMidpointNorm();
                Vector2 mid = new Vector2(rawMid.x, 1f - rawMid.y);
                if (!_scrollActive)
                {
                    _scrollActive = true;
                    _prevScrollMid = mid;
                }
                else
                {
                    Vector2 delta = mid - _prevScrollMid;
                    _prevScrollMid = mid;
                    if (delta.sqrMagnitude > 0.000015f)
                    {
                        output.ScrollDelta = new Vector2(
                            Mathf.Clamp(delta.x * 2.2f, -0.25f, 0.25f),
                            Mathf.Clamp(delta.y * 2.8f, -0.25f, 0.25f));
                    }
                }
                output.ScrollActive = true;
                output.ActivePose = RecognizedHandPose.TwoFingerScroll;
                _palmHoldStart = -1.0;
                _fistHoldStart = -1.0;
                _thumbsUpHoldStart = -1.0;
                return output;
            }
            _scrollActive = false;

            // 5. Thumbs-up hold (>= 0.45s, 1.0s cooldown) -> Toggle Media / YouTube Play/Pause
            if (thumbsUp)
            {
                if (_thumbsUpHoldStart < 0.0)
                {
                    _thumbsUpHoldStart = t;
                    _thumbsUpFired = false;
                }
                else if (!_thumbsUpFired && t - _thumbsUpHoldStart >= 0.45 && t - _lastThumbsUpCooldown >= 1.0)
                {
                    _thumbsUpFired = true;
                    _lastThumbsUpCooldown = t;
                    output.ThumbsUpTriggered = true;
                }
                output.ActivePose = RecognizedHandPose.ThumbsUp;
                _palmHoldStart = -1.0;
                _fistHoldStart = -1.0;
                return output;
            }
            _thumbsUpHoldStart = -1.0;
            _thumbsUpFired = false;

            // 6. Open palm hold facing camera (>= 0.48s) -> Open Launcher
            int extended = h0.CountExtendedFingers();
            if (_autoCalibrate && extended >= 4 && !fist && ratio0 > 0.42f && ratio0 < 1.30f)
            {
                float targetClose = Mathf.Clamp(ratio0 * 0.34f, 0.22f, 0.33f);
                _pinchCloseRatio = Mathf.Lerp(_pinchCloseRatio, targetClose, 0.015f);
                _pinchReleaseRatio = Mathf.Clamp(_pinchCloseRatio + 0.13f, 0.32f, 0.56f);
            }

            if (extended >= 4 && !fist && h0.IsPalmUpPose())
            {
                if (_palmUpHoldStart < 0.0)
                {
                    _palmUpHoldStart = t;
                    _palmUpFired = false;
                }
                else if (!_palmUpFired && t - _palmUpHoldStart >= 0.45)
                {
                    _palmUpFired = true;
                    output.PalmUpTriggered = true;
                }
                output.ActivePose = RecognizedHandPose.PalmUp;
                _palmHoldStart = -1.0;
                _palmFired = false;
            }
            else if (extended >= 4 && !fist && h0.IsPalmFacingCamera())
            {
                _palmUpHoldStart = -1.0;
                _palmUpFired = false;
                if (_palmHoldStart < 0.0)
                {
                    _palmHoldStart = t;
                    _palmFired = false;
                }
                else if (!_palmFired && t - _palmHoldStart >= 0.48)
                {
                    _palmFired = true;
                    output.OpenPalmTriggered = true;
                }
                output.ActivePose = RecognizedHandPose.OpenPalm;
            }
            else
            {
                _palmHoldStart = -1.0;
                _palmFired = false;
                _palmUpHoldStart = -1.0;
                _palmUpFired = false;
            }

            // 7. Closed fist hold (>= 0.55s) -> Minimize focused window
            if (fist)
            {
                if (_fistHoldStart < 0.0)
                {
                    _fistHoldStart = t;
                    _fistFired = false;
                }
                else if (!_fistFired && t - _fistHoldStart >= 0.55)
                {
                    _fistFired = true;
                    output.ClosedFistTriggered = true;
                }
                output.ActivePose = RecognizedHandPose.ClosedFist;
            }
            else
            {
                _fistHoldStart = -1.0;
                _fistFired = false;
            }

            // 8. Swipe left / right -> Switch applications (when not gripping fist or palm held)
            if (!fist)
            {
                Vector2 wristPtr = new Vector2(h0.WristNorm.x, 1f - h0.WristNorm.y);
                if (_prevSwipeTime < 0.0 || t - _prevSwipeTime > 0.24)
                {
                    _prevSwipeAnchor = wristPtr;
                    _prevSwipeTime = t;
                }
                else if (t - _prevSwipeTime >= 0.07 && t - _lastSwipeTriggered >= 0.85)
                {
                    Vector2 delta = wristPtr - _prevSwipeAnchor;
                    float dt = (float)(t - _prevSwipeTime);
                    float vx = delta.x / Mathf.Max(0.02f, dt);
                    float vy = delta.y / Mathf.Max(0.02f, dt);

                    if (Mathf.Abs(vx) > 0.95f && Mathf.Abs(delta.x) > 0.13f && Mathf.Abs(vy) < Mathf.Abs(vx) * 0.55f)
                    {
                        output.SwipeDirection = vx > 0f ? 1 : -1;
                        output.ActivePose = output.SwipeDirection > 0 ? RecognizedHandPose.SwipeRight : RecognizedHandPose.SwipeLeft;
                        _lastSwipeTriggered = t;
                        _prevSwipeAnchor = wristPtr;
                        _prevSwipeTime = t;
                    }
                    else if (Mathf.Abs(vy) > 0.90f && Mathf.Abs(delta.y) > 0.12f && Mathf.Abs(vx) < Mathf.Abs(vy) * 0.55f)
                    {
                        output.VerticalSwipeDirection = vy > 0f ? 1 : -1;
                        output.ActivePose = output.VerticalSwipeDirection > 0 ? RecognizedHandPose.SwipeUp : RecognizedHandPose.SwipeDown;
                        _lastSwipeTriggered = t;
                        _prevSwipeAnchor = wristPtr;
                        _prevSwipeTime = t;
                    }
                }
            }

            if (output.ActivePose == RecognizedHandPose.None)
            {
                output.ActivePose = RecognizedHandPose.Pointing;
            }
            return output;
        }

        public void ResetState()
        {
            _ptrX.Reset();
            _ptrY.Reset();
            _pinchRaw = false;
            _pinchConfirmed = false;
            _dualPinchActive = false;
            _palmHoldStart = -1.0;
            _palmFired = false;
            _palmUpHoldStart = -1.0;
            _palmUpFired = false;
            _recenterHoldStart = -1.0;
            _recenterFired = false;
            _fistHoldStart = -1.0;
            _fistFired = false;
            _thumbsUpHoldStart = -1.0;
            _thumbsUpFired = false;
            _scrollActive = false;
            _prevSwipeTime = -1.0;
        }
    }
}
