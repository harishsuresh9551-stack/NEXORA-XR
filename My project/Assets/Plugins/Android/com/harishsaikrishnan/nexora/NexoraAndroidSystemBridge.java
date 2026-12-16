package com.harishsaikrishnan.nexora;

import android.app.Activity;
import android.app.Fragment;
import android.app.FragmentTransaction;
import android.content.ContentResolver;
import android.content.Context;
import android.content.Intent;
import android.content.IntentFilter;
import android.database.Cursor;
import android.net.Uri;
import android.os.BatteryManager;
import android.os.Build;
import android.os.Bundle;
import android.os.PowerManager;
import android.provider.OpenableColumns;
import android.speech.RecognitionListener;
import android.speech.RecognizerIntent;
import android.speech.SpeechRecognizer;
import android.util.Log;

import com.unity3d.player.UnityPlayer;

import java.io.File;
import java.io.FileOutputStream;
import java.io.InputStream;
import java.util.ArrayList;
import java.util.Locale;

/**
 * Native Android system integration bridge for NEXORA XR:
 * - Scoped-Storage System File Picker (ACTION_OPEN_DOCUMENT)
 * - Offline-preferred Android SpeechRecognizer voice commands
 * - Live Battery / Thermal telemetry
 * - External secure browser intent launcher
 */
public final class NexoraAndroidSystemBridge {
    private static final String TAG = "NexoraAndroidBridge";
    private static final int REQ_OPEN_DOCUMENT = 9412;

    private static SpeechRecognizer sSpeechRecognizer;
    private static String sVoiceCallbackObject = "";
    private static String sPickerCallbackObject = "";
    private static String sPickerCallbackMethod = "OnSystemFilePicked";

    private NexoraAndroidSystemBridge() {}

    // ------------------------------------------------------------------------
    // 1. System File Picker (Scoped Storage ACTION_OPEN_DOCUMENT)
    // ------------------------------------------------------------------------
    public static void openDocumentPicker(final Activity activity, final String mimeType, final String callbackObject, final String callbackMethod) {
        if (activity == null) return;
        sPickerCallbackObject = callbackObject != null ? callbackObject : "";
        sPickerCallbackMethod = callbackMethod != null ? callbackMethod : "OnSystemFilePicked";

        activity.runOnUiThread(() -> {
            try {
                PickerFragment frag = new PickerFragment();
                Bundle args = new Bundle();
                args.putString("mime", mimeType != null && !mimeType.isEmpty() ? mimeType : "*/*");
                frag.setArguments(args);

                FragmentTransaction ft = activity.getFragmentManager().beginTransaction();
                ft.add(frag, "NexoraPickerFragment_" + System.currentTimeMillis());
                ft.commitAllowingStateLoss();
            } catch (Throwable t) {
                Log.w(TAG, "Picker launch failed: " + t.getMessage());
                sendPickerResult("");
            }
        });
    }

    private static void sendPickerResult(String path) {
        if (sPickerCallbackObject != null && !sPickerCallbackObject.isEmpty()) {
            UnityPlayer.UnitySendMessage(sPickerCallbackObject, sPickerCallbackMethod, path != null ? path : "");
        }
    }

    public static final class PickerFragment extends Fragment {
        @Override
        public void onCreate(Bundle savedInstanceState) {
            super.onCreate(savedInstanceState);
            try {
                String mime = getArguments() != null ? getArguments().getString("mime", "*/*") : "*/*";
                Intent intent = new Intent(Intent.ACTION_OPEN_DOCUMENT);
                intent.addCategory(Intent.CATEGORY_OPENABLE);
                intent.setType(mime);
                intent.addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION);
                startActivityForResult(intent, REQ_OPEN_DOCUMENT);
            } catch (Throwable t) {
                Log.w(TAG, "ACTION_OPEN_DOCUMENT failed: " + t.getMessage());
                sendPickerResult("");
                detachSelf();
            }
        }

        @Override
        public void onActivityResult(int requestCode, int resultCode, Intent data) {
            super.onActivityResult(requestCode, resultCode, data);
            if (requestCode != REQ_OPEN_DOCUMENT) return;

            String copiedPath = "";
            if (resultCode == Activity.RESULT_OK && data != null && data.getData() != null && getActivity() != null) {
                copiedPath = copyUriToCache(getActivity(), data.getData());
            }
            sendPickerResult(copiedPath);
            detachSelf();
        }

        private void detachSelf() {
            try {
                if (getActivity() != null && !getActivity().isFinishing()) {
                    getActivity().getFragmentManager().beginTransaction().remove(this).commitAllowingStateLoss();
                }
            } catch (Throwable ignored) {}
        }
    }

    private static String copyUriToCache(Context context, Uri uri) {
        try {
            ContentResolver cr = context.getContentResolver();
            String fileName = queryDisplayName(cr, uri);
            if (fileName == null || fileName.isEmpty()) {
                fileName = "picked_" + System.currentTimeMillis();
            }
            File cacheDir = new File(context.getCacheDir(), "nexora_picked");
            if (!cacheDir.exists()) cacheDir.mkdirs();

            File outFile = new File(cacheDir, sanitizeFileName(fileName));
            try (InputStream in = cr.openInputStream(uri);
                 FileOutputStream out = new FileOutputStream(outFile)) {
                if (in == null) return "";
                byte[] buf = new byte[16384];
                int n;
                while ((n = in.read(buf)) > 0) {
                    out.write(buf, 0, n);
                }
                out.flush();
            }
            return outFile.getAbsolutePath();
        } catch (Throwable t) {
            Log.w(TAG, "Failed copying picked document: " + t.getMessage());
            return "";
        }
    }

    private static String queryDisplayName(ContentResolver cr, Uri uri) {
        try (Cursor c = cr.query(uri, null, null, null, null)) {
            if (c != null && c.moveToFirst()) {
                int idx = c.getColumnIndex(OpenableColumns.DISPLAY_NAME);
                if (idx >= 0) return c.getString(idx);
            }
        } catch (Throwable ignored) {}
        return null;
    }

    private static String sanitizeFileName(String name) {
        return name.replaceAll("[^a-zA-Z0-9._-]", "_");
    }

    // ------------------------------------------------------------------------
    // 2. Android SpeechRecognizer (Offline-Preferred Voice Commands)
    // ------------------------------------------------------------------------
    public static boolean isSpeechRecognitionAvailable(Context context) {
        try {
            return context != null && SpeechRecognizer.isRecognitionAvailable(context);
        } catch (Throwable t) {
            return false;
        }
    }

    public static void startVoiceListening(final Activity activity, final boolean preferOffline, final String callbackObject) {
        if (activity == null) return;
        sVoiceCallbackObject = callbackObject != null ? callbackObject : "";

        activity.runOnUiThread(() -> {
            try {
                if (!SpeechRecognizer.isRecognitionAvailable(activity)) {
                    sendVoiceState("UNAVAILABLE");
                    return;
                }
                if (sSpeechRecognizer != null) {
                    sSpeechRecognizer.destroy();
                    sSpeechRecognizer = null;
                }
                sSpeechRecognizer = SpeechRecognizer.createSpeechRecognizer(activity);
                sSpeechRecognizer.setRecognitionListener(new RecognitionListener() {
                    @Override public void onReadyForSpeech(Bundle params) { sendVoiceState("LISTENING"); }
                    @Override public void onBeginningOfSpeech() { sendVoiceState("SPEAKING"); }
                    @Override public void onRmsChanged(float rmsdB) {}
                    @Override public void onBufferReceived(byte[] buffer) {}
                    @Override public void onEndOfSpeech() { sendVoiceState("PROCESSING"); }
                    @Override public void onError(int error) { sendVoiceState("ERROR:" + error); }
                    @Override public void onPartialResults(Bundle partialResults) {}
                    @Override public void onEvent(int eventType, Bundle params) {}

                    @Override
                    public void onResults(Bundle results) {
                        ArrayList<String> matches = results != null
                                ? results.getStringArrayList(SpeechRecognizer.RESULTS_RECOGNITION)
                                : null;
                        if (matches != null && !matches.isEmpty() && sVoiceCallbackObject != null && !sVoiceCallbackObject.isEmpty()) {
                            UnityPlayer.UnitySendMessage(sVoiceCallbackObject, "OnAndroidSpeechRecognized", matches.get(0));
                        }
                        sendVoiceState("IDLE");
                    }
                });

                Intent intent = new Intent(RecognizerIntent.ACTION_RECOGNIZE_SPEECH);
                intent.putExtra(RecognizerIntent.EXTRA_LANGUAGE_MODEL, RecognizerIntent.LANGUAGE_MODEL_FREE_FORM);
                intent.putExtra(RecognizerIntent.EXTRA_LANGUAGE, Locale.getDefault().toString());
                intent.putExtra(RecognizerIntent.EXTRA_MAX_RESULTS, 1);
                if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.M) {
                    intent.putExtra(RecognizerIntent.EXTRA_PREFER_OFFLINE, preferOffline);
                }
                sSpeechRecognizer.startListening(intent);
            } catch (Throwable t) {
                Log.w(TAG, "SpeechRecognizer start failed: " + t.getMessage());
                sendVoiceState("ERROR:" + t.getMessage());
            }
        });
    }

    public static void stopVoiceListening(final Activity activity) {
        if (activity == null) return;
        activity.runOnUiThread(() -> {
            try {
                if (sSpeechRecognizer != null) {
                    sSpeechRecognizer.stopListening();
                }
                sendVoiceState("IDLE");
            } catch (Throwable ignored) {}
        });
    }

    private static void sendVoiceState(String state) {
        if (sVoiceCallbackObject != null && !sVoiceCallbackObject.isEmpty()) {
            UnityPlayer.UnitySendMessage(sVoiceCallbackObject, "OnAndroidSpeechState", state != null ? state : "");
        }
    }

    // ------------------------------------------------------------------------
    // 3. Battery & Thermal Telemetry + External Secure Browser Intent
    // ------------------------------------------------------------------------
    public static String getDeviceTelemetryJson(Context context) {
        int pct = -1;
        float tempC = 0f;
        boolean charging = false;
        int thermal = 0;

        try {
            if (context != null) {
                Intent bat = context.registerReceiver(null, new IntentFilter(Intent.ACTION_BATTERY_CHANGED));
                if (bat != null) {
                    int level = bat.getIntExtra(BatteryManager.EXTRA_LEVEL, -1);
                    int scale = bat.getIntExtra(BatteryManager.EXTRA_SCALE, 100);
                    if (level >= 0 && scale > 0) pct = Math.round((level * 100f) / scale);
                    tempC = bat.getIntExtra(BatteryManager.EXTRA_TEMPERATURE, 0) / 10f;
                    int status = bat.getIntExtra(BatteryManager.EXTRA_STATUS, -1);
                    charging = status == BatteryManager.BATTERY_STATUS_CHARGING || status == BatteryManager.BATTERY_STATUS_FULL;
                }
                if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
                    PowerManager pm = (PowerManager) context.getSystemService(Context.POWER_SERVICE);
                    if (pm != null) thermal = pm.getCurrentThermalStatus();
                }
            }
        } catch (Throwable ignored) {}

        return String.format(Locale.US, "{\"batteryPct\":%d,\"tempC\":%.1f,\"charging\":%s,\"thermalStatus\":%d}",
                pct, tempC, charging ? "true" : "false", thermal);
    }

    public static boolean openExternalUrl(Context context, String url) {
        if (context == null || url == null || url.trim().isEmpty()) return false;
        try {
            String trimmed = url.trim();
            if (!trimmed.startsWith("https://") && !trimmed.startsWith("http://")) {
                trimmed = "https://" + trimmed;
            }
            Intent intent = new Intent(Intent.ACTION_VIEW, Uri.parse(trimmed));
            intent.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK);
            context.startActivity(intent);
            return true;
        } catch (Throwable t) {
            Log.w(TAG, "Browser open failed: " + t.getMessage());
            return false;
        }
    }
}
