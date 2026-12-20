using UnityEngine;

namespace Nexora.Input
{
    public enum HandChirality
    {
        Unknown,
        Left,
        Right
    }

    public enum RecognizedHandPose
    {
        None,
        Pointing,
        Pinch,
        DoublePinch,
        TwoFingerScroll,
        ThumbsUp,
        OpenPalm,
        PalmUp,
        DualOpenPalmRecenter,
        ClosedFist,
        SwipeLeft,
        SwipeRight,
        SwipeUp,
        SwipeDown
    }

    public enum AirCursorState
    {
        Idle,
        Hover,
        Selected,
        Dragging,
        Scrolling,
        TrackingLost
    }

    public struct HandFrameData
    {
        public bool HasHand;
        public HandChirality Chirality;
        public float Confidence;
        public Vector3 WristWorld;
        public Vector3 IndexTipWorld;
        public Vector3 ThumbTipWorld;
        public Vector3 MiddleKnuckleWorld;
        public Vector3 IndexKnuckleWorld;
        public Vector3 PinkyKnuckleWorld;
        public Vector2 ViewportPointer;
        public double TimestampSeconds;
    }

    /// <summary>
    /// Full 21-landmark representation for a single detected hand in normalized viewport coords
    /// plus projected spatial world anchor points.
    /// </summary>
    public sealed class SingleHandLandmarks
    {
        public const int LandmarkCount = 21;

        public bool IsTracked;
        public HandChirality Chirality;
        public float Confidence;
        public readonly Vector3[] NormalizedLandmarks = new Vector3[LandmarkCount];

        // Quick semantic helpers using MediaPipe standard 21-keypoint indices:
        // 0=Wrist, 4=ThumbTip, 5=IndexMCP, 6=IndexPIP, 8=IndexTip, 9=MiddleMCP, 10=MiddlePIP, 12=MiddleTip,
        // 13=RingMCP, 14=RingPIP, 16=RingTip, 17=PinkyMCP, 18=PinkyPIP, 20=PinkyTip
        public Vector3 WristNorm => NormalizedLandmarks[0];
        public Vector3 ThumbTipNorm => NormalizedLandmarks[4];
        public Vector3 IndexMcpNorm => NormalizedLandmarks[5];
        public Vector3 IndexTipNorm => NormalizedLandmarks[8];
        public Vector3 MiddleMcpNorm => NormalizedLandmarks[9];
        public Vector3 PinkyMcpNorm => NormalizedLandmarks[17];

        public float ComputeNormalizedPinchRatio()
        {
            float spanA = Vector2.Distance(NormalizedLandmarks[0], NormalizedLandmarks[9]);
            float spanB = Vector2.Distance(NormalizedLandmarks[5], NormalizedLandmarks[17]);
            float palm = Mathf.Max(0.03f, (spanA + spanB) * 0.5f);
            return Vector2.Distance(NormalizedLandmarks[4], NormalizedLandmarks[8]) / palm;
        }

        public int CountExtendedFingers()
        {
            Vector2 wrist = NormalizedLandmarks[0];
            int extended = 0;
            // Index (8 vs 6), Middle (12 vs 10), Ring (16 vs 14), Pinky (20 vs 18)
            int[] tips = { 8, 12, 16, 20 };
            int[] pips = { 6, 10, 14, 18 };
            for (int i = 0; i < 4; i++)
            {
                float dTip = Vector2.Distance(wrist, NormalizedLandmarks[tips[i]]);
                float dPip = Vector2.Distance(wrist, NormalizedLandmarks[pips[i]]);
                if (dTip > dPip * 1.14f) extended++;
            }
            return extended;
        }

        public bool IsClosedFist()
        {
            Vector2 wrist = NormalizedLandmarks[0];
            float palmRef = Mathf.Max(0.03f, Vector2.Distance(wrist, NormalizedLandmarks[9]));
            int[] tips = { 8, 12, 16, 20 };
            for (int i = 0; i < 4; i++)
            {
                float dTip = Vector2.Distance(wrist, NormalizedLandmarks[tips[i]]);
                if (dTip > palmRef * 1.15f) return false;
            }
            return true;
        }

        public bool IsTwoFingerScrollPose()
        {
            Vector2 wrist = NormalizedLandmarks[0];
            bool idxExt = Vector2.Distance(wrist, NormalizedLandmarks[8]) > Vector2.Distance(wrist, NormalizedLandmarks[6]) * 1.14f;
            bool midExt = Vector2.Distance(wrist, NormalizedLandmarks[12]) > Vector2.Distance(wrist, NormalizedLandmarks[10]) * 1.14f;
            bool ringCurl = Vector2.Distance(wrist, NormalizedLandmarks[16]) <= Vector2.Distance(wrist, NormalizedLandmarks[14]) * 1.06f;
            bool pinkyCurl = Vector2.Distance(wrist, NormalizedLandmarks[20]) <= Vector2.Distance(wrist, NormalizedLandmarks[18]) * 1.06f;
            return idxExt && midExt && ringCurl && pinkyCurl;
        }

        public Vector2 GetTwoFingerMidpointNorm()
        {
            return new Vector2(
                (NormalizedLandmarks[8].x + NormalizedLandmarks[12].x) * 0.5f,
                (NormalizedLandmarks[8].y + NormalizedLandmarks[12].y) * 0.5f);
        }

        public bool IsThumbsUpPose()
        {
            Vector2 wrist = NormalizedLandmarks[0];
            float palmRef = Mathf.Max(0.03f, Vector2.Distance(wrist, NormalizedLandmarks[9]));
            // All 4 non-thumb fingers folded toward palm
            int[] tips = { 8, 12, 16, 20 };
            for (int i = 0; i < 4; i++)
            {
                if (Vector2.Distance(wrist, NormalizedLandmarks[tips[i]]) > palmRef * 1.22f) return false;
            }
            // Thumb clearly extended upward above thumb MCP/index MCP (smaller normalized Y = higher in image)
            float thumbUpDelta = NormalizedLandmarks[5].y - NormalizedLandmarks[4].y;
            float thumbClearance = Vector2.Distance(NormalizedLandmarks[4], NormalizedLandmarks[5]);
            return thumbUpDelta > palmRef * 0.42f && thumbClearance > palmRef * 0.62f;
        }

        public Vector3 ComputePalmNormal()
        {
            Vector3 vA = NormalizedLandmarks[5] - NormalizedLandmarks[0];
            Vector3 vB = NormalizedLandmarks[17] - NormalizedLandmarks[0];
            Vector3 n = Vector3.Cross(vA, vB);
            return n.sqrMagnitude > 1e-6f ? n.normalized : Vector3.forward;
        }

        public bool IsPalmFacingCamera()
        {
            Vector3 n = ComputePalmNormal();
            float palmRef = Mathf.Max(0.03f, Vector2.Distance(NormalizedLandmarks[0], NormalizedLandmarks[9]));
            float verticalSpan = NormalizedLandmarks[0].y - NormalizedLandmarks[9].y; // positive = fingers pointing up
            return Mathf.Abs(n.z) >= 0.38f && verticalSpan >= palmRef * 0.42f;
        }

        public bool IsPalmUpPose()
        {
            if (CountExtendedFingers() < 4 || IsClosedFist()) return false;
            float palmRef = Mathf.Max(0.03f, Vector2.Distance(NormalizedLandmarks[0], NormalizedLandmarks[9]));
            float verticalSpan = Mathf.Abs(NormalizedLandmarks[0].y - NormalizedLandmarks[9].y);
            float fingerSlopeY = Mathf.Abs(NormalizedLandmarks[8].y - NormalizedLandmarks[0].y);
            return verticalSpan < palmRef * 0.55f && fingerSlopeY < palmRef * 0.85f;
        }

        public void CopyFrom(SingleHandLandmarks other)
        {
            IsTracked = other.IsTracked;
            Chirality = other.Chirality;
            Confidence = other.Confidence;
            System.Array.Copy(other.NormalizedLandmarks, NormalizedLandmarks, LandmarkCount);
        }
    }

    public sealed class DualHandFrameData
    {
        public readonly SingleHandLandmarks[] Hands = { new SingleHandLandmarks(), new SingleHandLandmarks() };
        public int ActiveCount;
        public float InferenceLatencyMs;
        public double TimestampSeconds;
    }

    /// <summary>
    /// Hardware-agnostic hand tracking provider supporting both single-hand legacy consumers and full
    /// 21-landmark dual-hand tracking (Android MediaPipe Tasks Vision over ARCore CPU frames).
    /// </summary>
    public interface ISpatialHandTracker
    {
        string ProviderName { get; }
        bool IsAvailable { get; }
        float InferenceLatencyMs { get; }
        int DetectedHandCount { get; }
        bool TryGetLatestHand(out HandFrameData frame);
        bool TryGetLatestDualHands(DualHandFrameData outFrame);
    }
}
