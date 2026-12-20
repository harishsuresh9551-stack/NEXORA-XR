using System;
using UnityEngine;
using Nexora.Core;

#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine.Android;
#endif

namespace Nexora.Input
{
    /// <summary>
    /// Modular voice command dispatcher using native Android SpeechRecognizer (preferring offline packs,
    /// falling back gracefully if device/network unavailable) + direct text command invocation for tests.
    /// Requests RECORD_AUDIO only when user explicitly invokes listening.
    /// </summary>
    public sealed class NexoraVoiceCommandController : MonoBehaviour
    {
        private Func<string, bool> _onCommandAction;
        public string ListeningState { get; private set; } = "IDLE";
        public string LastTranscript { get; private set; } = string.Empty;
        public string LastExecutedAction { get; private set; } = string.Empty;
        public string EngineDisclosure => "Android SpeechRecognizer (prefers offline model; device may use network if offline pack missing)";

        public event Action<string, string> StatusUpdated;

        public void Initialize(Func<string, bool> onNormalizedCommand)
        {
            _onCommandAction = onNormalizedCommand;
            // Ensures Unity manifest merger declares optional RECORD_AUDIO for SpeechRecognizer when built on Android
            _ = Microphone.devices;
        }

        public void ToggleListening()
        {
            if (ListeningState == "LISTENING" || ListeningState == "SPEAKING")
            {
                AndroidSystemBridge.Instance.StopVoiceRecognition();
                ListeningState = "IDLE";
                StatusUpdated?.Invoke(ListeningState, "Voice paused");
                return;
            }

#if UNITY_ANDROID && !UNITY_EDITOR
            if (!Permission.HasUserAuthorizedPermission(Permission.Microphone))
            {
                var cb = new PermissionCallbacks();
                cb.PermissionGranted += _ => BeginAndroidSpeechSession();
                cb.PermissionDenied += _ =>
                {
                    ListeningState = "MIC_DENIED";
                    StatusUpdated?.Invoke(ListeningState, "Microphone permission denied");
                };
                Permission.RequestUserPermission(Permission.Microphone, cb);
                return;
            }
            BeginAndroidSpeechSession();
#else
            ListeningState = AndroidSystemBridge.Instance.IsSpeechRecognitionAvailable() ? "LISTENING" : "EDITOR_N/A";
            StatusUpdated?.Invoke(ListeningState, "Voice recognition runs on Android hardware");
#endif
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        private void BeginAndroidSpeechSession()
        {
            ListeningState = "LISTENING";
            StatusUpdated?.Invoke(ListeningState, "Listening...");
            AndroidSystemBridge.Instance.StartVoiceRecognition(
                NexoraTheme.DefaultVoiceOfflineOnly,
                transcript =>
                {
                    LastTranscript = transcript ?? string.Empty;
                    ExecuteVoicePhrase(LastTranscript);
                },
                state =>
                {
                    ListeningState = state ?? "IDLE";
                    StatusUpdated?.Invoke(ListeningState, string.IsNullOrEmpty(LastTranscript) ? ListeningState : LastTranscript);
                });
        }
#endif

        public bool ExecuteVoicePhrase(string rawPhrase)
        {
            if (string.IsNullOrWhiteSpace(rawPhrase)) return false;
            LastTranscript = rawPhrase.Trim();
            string p = LastTranscript.ToLowerInvariant();

            string cmd = null;
            if (p.Contains("open note")) cmd = "open_notes";
            else if (p.Contains("open cinema") || p.Contains("open media") || p.Contains("open video")) cmd = "open_media";
            else if (p.Contains("open calc")) cmd = "open_calc";
            else if (p.Contains("open whiteboard") || p.Contains("open board")) cmd = "open_whiteboard";
            else if (p.Contains("open gallery") || p.Contains("open photo")) cmd = "open_gallery";
            else if (p.Contains("open pdf") || p.Contains("open doc")) cmd = "open_docs";
            else if (p.Contains("open 3d") || p.Contains("open model")) cmd = "open_models";
            else if (p.Contains("open clock") || p.Contains("open calendar")) cmd = "open_clock";
            else if (p.Contains("open youtube") || p.Equals("youtube")) cmd = "open_youtube";
            else if (p.Contains("open keyboard") || p.Contains("show keyboard")) cmd = "open_keyboard";
            else if (p.Contains("open browser") || p.Contains("open web")) cmd = "open_browser";
            else if (p.Contains("open setting")) cmd = "open_settings";
            else if (p.Contains("close window") || p.Contains("close app")) cmd = "close_window";
            else if (p.Contains("increase screen") || p.Contains("bigger screen") || p.Contains("make it bigger") || p.Contains("zoom in")) cmd = "increase_screen";
            else if (p.Contains("decrease screen") || p.Contains("smaller screen") || p.Contains("make it smaller") || p.Contains("zoom out")) cmd = "decrease_screen";
            else if (p.Contains("recenter") || p.Contains("reset view")) cmd = "recenter";
            else if (p.Contains("arrange") || p.Contains("smart grid")) cmd = "arrange";
            else if (p.Contains("play video") || p.Contains("play media")) cmd = "play_video";
            else if (p.Contains("pause video") || p.Contains("pause media")) cmd = "pause_video";
            else if (p.Contains("hide interface") || p.Contains("hide hud") || p.Contains("hide ui")) cmd = "hide_hud";
            else if (p.Contains("show interface") || p.Contains("show hud") || p.Contains("show ui")) cmd = "show_hud";
            else if (p.Contains("headset mode") || p.Contains("mixed reality")) cmd = "headset_mode";
            else if (p.Contains("immersive vr") || p.Contains("vr mode")) cmd = "vr_mode";
            else if (p.Contains("desk mode") || p.Contains("front camera")) cmd = "desk_mode";
            else if (p.Contains("ar mode") || p.Contains("rear camera") || p.Contains("spatial mode")) cmd = "ar_mode";

            bool ok = cmd != null && (_onCommandAction?.Invoke(cmd) ?? false);
            LastExecutedAction = cmd ?? "unrecognized";
            StatusUpdated?.Invoke(ListeningState, ok ? $"Voice: {cmd}" : $"Unrecognized: {LastTranscript}");
            return ok;
        }
    }
}
