using UnityEngine;

namespace Nexora.Core
{
    public static class NexoraTheme
    {
        public const string BrandTitle = "NEXORA XR";
        public const string BrandCredit = "Designed by HARISH SAI KRISHNAN";

        public const string PrefGlassOpacity = "nexora.glass_opacity";
        public const string PrefWorkspaceScale = "nexora.workspace_scale";
        public const string PrefWorkspaceDistance = "nexora.workspace_distance";
        public const string PrefTargetFps = "nexora.target_fps";
        public const string PrefShowPlanes = "nexora.show_planes";
        public const string PrefSnapToSurface = "nexora.snap_surface";
        public const string PrefSoundFx = "nexora.sound_fx";
        public const string PrefClock24Hour = "nexora.clock_24h";
        public const string PrefGestureSensitivity = "nexora.gesture_sensitivity";
        public const string PrefPinchThreshold = "nexora.pinch_threshold";
        public const string PrefMirrorHandX = "nexora.mirror_hand_x";
        public const string PrefCurvatureAmount = "nexora.curvature_amount";
        public const string PrefWindowSnap = "nexora.window_snap";
        public const string PrefVrIpdMm = "nexora.vr_ipd_mm";
        public const string PrefVrDistortionK1 = "nexora.vr_dist_k1";
        public const string PrefDepthOcclusion = "nexora.depth_occlusion";
        public const string PrefGraphicsTier = "nexora.graphics_tier";
        public const string PrefAutonomousAssist = "nexora.autonomous_assist";
        public const string PrefVoiceOfflineOnly = "nexora.voice_offline_only";

        public static readonly Color GlassDarkBase = new Color(0.050f, 0.070f, 0.130f, 0.85f);
        public static readonly Color GlassHeaderFill = new Color(0.085f, 0.115f, 0.210f, 0.90f);
        public static readonly Color GlassSurfaceCard = new Color(0.095f, 0.130f, 0.230f, 0.78f);
        public static readonly Color GlassDockBase = new Color(0.045f, 0.065f, 0.125f, 0.88f);
        public static readonly Color GlassBorderSpec = new Color(0.70f, 0.86f, 1.0f, 0.34f);
        public static readonly Color SoftShadowColor = new Color(0.0f, 0.02f, 0.07f, 0.48f);

        public static readonly Color AccentCyan = new Color(0.24f, 0.84f, 1.0f, 1f);
        public static readonly Color AccentPurple = new Color(0.62f, 0.42f, 1.0f, 1f);
        public static readonly Color AccentEmerald = new Color(0.18f, 0.90f, 0.62f, 1f);
        public static readonly Color AccentAmber = new Color(1.0f, 0.72f, 0.24f, 1f);
        public static readonly Color AccentCoral = new Color(1.0f, 0.36f, 0.46f, 1f);

        public static readonly Color ButtonNormal = new Color(0.14f, 0.19f, 0.33f, 0.82f);
        public static readonly Color ButtonHighlight = new Color(0.22f, 0.34f, 0.56f, 0.94f);
        public static readonly Color ButtonPressed = new Color(0.20f, 0.64f, 0.86f, 0.96f);

        public static readonly Color TextPrimary = new Color(0.95f, 0.97f, 1.0f, 1f);
        public static readonly Color TextSecondary = new Color(0.72f, 0.80f, 0.94f, 0.92f);
        public static readonly Color TextMuted = new Color(0.55f, 0.64f, 0.80f, 0.85f);

        public static float DefaultGlassOpacity => PlayerPrefs.GetFloat(PrefGlassOpacity, 0.90f);
        public static float DefaultWorkspaceScale => PlayerPrefs.GetFloat(PrefWorkspaceScale, 1.0f);
        public static float DefaultWorkspaceDistance => PlayerPrefs.GetFloat(PrefWorkspaceDistance, 1.45f);
        public static int DefaultTargetFps => PlayerPrefs.GetInt(PrefTargetFps, 60);
        public static bool DefaultShowPlanes => PlayerPrefs.GetInt(PrefShowPlanes, 1) == 1;
        public static bool DefaultSnapToSurface => PlayerPrefs.GetInt(PrefSnapToSurface, 0) == 1;
        public static bool DefaultSoundFx => PlayerPrefs.GetInt(PrefSoundFx, 1) == 1;
        public static float DefaultGestureSensitivity => PlayerPrefs.GetFloat(PrefGestureSensitivity, 1.15f);
        public static float DefaultPinchThreshold => PlayerPrefs.GetFloat(PrefPinchThreshold, 0.28f);
        public static bool DefaultMirrorHandX => PlayerPrefs.GetInt(PrefMirrorHandX, 0) == 1;
        public static float DefaultCurvatureAmount => PlayerPrefs.GetFloat(PrefCurvatureAmount, 1.0f);
        public static bool DefaultWindowSnap => PlayerPrefs.GetInt(PrefWindowSnap, 1) == 1;
        public static float DefaultVrIpdMm => PlayerPrefs.GetFloat(PrefVrIpdMm, 63.0f);
        public static float DefaultVrDistortionK1 => PlayerPrefs.GetFloat(PrefVrDistortionK1, 0.22f);
        public static bool DefaultDepthOcclusion => PlayerPrefs.GetInt(PrefDepthOcclusion, 1) == 1;
        public static int DefaultGraphicsTier => PlayerPrefs.GetInt(PrefGraphicsTier, 1); // 0=Eco, 1=Balanced, 2=High
        public static bool DefaultAutonomousAssist => PlayerPrefs.GetInt(PrefAutonomousAssist, 1) == 1;
        public static bool DefaultVoiceOfflineOnly => PlayerPrefs.GetInt(PrefVoiceOfflineOnly, 1) == 1;
    }
}
