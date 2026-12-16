using System;
using UnityEngine;

namespace Nexora.Core
{
    [Serializable]
    public struct DeviceThermalBatteryTelemetry
    {
        public int batteryPct;
        public float tempC;
        public bool charging;
        public int thermalStatus; // 0=None, 1=Light, 2=Moderate, 3=Severe+
    }

    /// <summary>
    /// Reusable singleton MonoBehaviour wrapping Android native capabilities
    /// (Scoped Storage ACTION_OPEN_DOCUMENT picker, SpeechRecognizer, Battery/Thermal telemetry, External Browser).
    /// Fails gracefully in Unity Editor so all callers remain portable and warning-free.
    /// </summary>
    public sealed class AndroidSystemBridge : MonoBehaviour
    {
        private const string JavaClass = "com.harishsaikrishnan.nexora.NexoraAndroidSystemBridge";

        private static AndroidSystemBridge _instance;
        private Action<string> _pendingFileCallback;
        private Action<string> _pendingSpeechResult;
        private Action<string> _pendingSpeechState;

        public static AndroidSystemBridge Instance
        {
            get
            {
                if (_instance == null)
                {
                    var go = new GameObject("NexoraAndroidSystemBridge");
                    DontDestroyOnLoad(go);
                    _instance = go.AddComponent<AndroidSystemBridge>();
                }
                return _instance;
            }
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;
        }

        public bool IsNativePickerSupported => !Application.isEditor && Application.platform == RuntimePlatform.Android;

        public void OpenSystemFilePicker(string mimeType, Action<string> onFilePathReady)
        {
            _pendingFileCallback = onFilePathReady;
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using var cls = new AndroidJavaClass(JavaClass);
                using var up = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                AndroidJavaObject activity = up.GetStatic<AndroidJavaObject>("currentActivity");
                cls.CallStatic("openDocumentPicker", activity, mimeType ?? "*/*", gameObject.name, nameof(OnSystemFilePicked));
                return;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[NEXORA Bridge] Picker unavailable: {ex.Message}");
            }
#endif
            _pendingFileCallback?.Invoke(string.Empty);
            _pendingFileCallback = null;
        }

        // Invoked from Android Java Fragment via UnitySendMessage
        public void OnSystemFilePicked(string path)
        {
            var cb = _pendingFileCallback;
            _pendingFileCallback = null;
            cb?.Invoke(path ?? string.Empty);
        }

        public bool IsSpeechRecognitionAvailable()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using var cls = new AndroidJavaClass(JavaClass);
                using var up = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                AndroidJavaObject activity = up.GetStatic<AndroidJavaObject>("currentActivity");
                return cls.CallStatic<bool>("isSpeechRecognitionAvailable", activity);
            }
            catch { return false; }
#else
            return false;
#endif
        }

        public void StartVoiceRecognition(bool preferOffline, Action<string> onRecognized, Action<string> onStateChanged)
        {
            _pendingSpeechResult = onRecognized;
            _pendingSpeechState = onStateChanged;

#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using var cls = new AndroidJavaClass(JavaClass);
                using var up = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                AndroidJavaObject activity = up.GetStatic<AndroidJavaObject>("currentActivity");
                cls.CallStatic("startVoiceListening", activity, preferOffline, gameObject.name);
                return;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[NEXORA Bridge] SpeechRecognizer error: {ex.Message}");
            }
#endif
            _pendingSpeechState?.Invoke("UNAVAILABLE");
        }

        public void StopVoiceRecognition()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using var cls = new AndroidJavaClass(JavaClass);
                using var up = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                AndroidJavaObject activity = up.GetStatic<AndroidJavaObject>("currentActivity");
                cls.CallStatic("stopVoiceListening", activity);
            }
            catch { }
#endif
            _pendingSpeechState?.Invoke("IDLE");
        }

        public void OnAndroidSpeechRecognized(string text) => _pendingSpeechResult?.Invoke(text ?? string.Empty);
        public void OnAndroidSpeechState(string state) => _pendingSpeechState?.Invoke(state ?? "IDLE");

        public DeviceThermalBatteryTelemetry QueryTelemetry()
        {
            var fallback = new DeviceThermalBatteryTelemetry
            {
                batteryPct = SystemInfo.batteryLevel >= 0f ? Mathf.RoundToInt(SystemInfo.batteryLevel * 100f) : -1,
                tempC = 0f,
                charging = SystemInfo.batteryStatus == BatteryStatus.Charging || SystemInfo.batteryStatus == BatteryStatus.Full,
                thermalStatus = 0
            };

#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using var cls = new AndroidJavaClass(JavaClass);
                using var up = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                AndroidJavaObject activity = up.GetStatic<AndroidJavaObject>("currentActivity");
                string json = cls.CallStatic<string>("getDeviceTelemetryJson", activity);
                if (!string.IsNullOrEmpty(json))
                {
                    return JsonUtility.FromJson<DeviceThermalBatteryTelemetry>(json);
                }
            }
            catch { }
#endif
            return fallback;
        }

        public bool OpenExternalSecureBrowser(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return false;
            string clean = url.Trim();
            if (!clean.StartsWith("https://", StringComparison.OrdinalIgnoreCase) &&
                !clean.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
            {
                clean = "https://" + clean;
            }

#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using var cls = new AndroidJavaClass(JavaClass);
                using var up = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                AndroidJavaObject activity = up.GetStatic<AndroidJavaObject>("currentActivity");
                if (cls.CallStatic<bool>("openExternalUrl", activity, clean)) return true;
            }
            catch { }
#endif
            Application.OpenURL(clean);
            return true;
        }
    }
}
