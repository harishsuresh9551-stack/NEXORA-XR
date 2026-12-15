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
}
