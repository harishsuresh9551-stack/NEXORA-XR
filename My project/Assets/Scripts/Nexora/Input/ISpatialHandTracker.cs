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
        OpenPalm,
        ClosedFist,
        SwipeLeft,
        SwipeRight,
        SwipeUp,
        SwipeDown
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
