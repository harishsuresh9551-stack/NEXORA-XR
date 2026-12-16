# NEXORA XR

**Mixed-Reality Spatial Computing Workspace for Android**  
Designed by **HARISH SAI KRISHNAN**

---

## Overview

**NEXORA XR** is a native Android Mixed-Reality (MR) workspace built with **Unity 6.7 LTS (`6000.7.0f1`)**, **AR Foundation (`6.7.1`)**, **Google ARCore XR Plug-in (`6.7.1`)**, **Universal Render Pipeline (`17.7.0`)**, and **Input System (`6.7.0`)**.

It renders the smartphone's live rear camera feed fullscreen in landscape orientation and anchors a curved, translucent floating spatial cockpit directly into physical 3D space—combining spatial window manipulation with practical everyday productivity apps. On devices without ARCore support, the application launches in a clearly indicated **3D Spatial Fallback Mode**.

---

## Architecture & Key Modules

All core runtime C# systems live inside the `Nexora.Runtime` assembly ([My project/Assets/Scripts/Nexora/](My%20project/Assets/Scripts/Nexora/)):

| Layer | Scripts | Responsibilities |
|---|---|---|
| **Core & Visuals** | `NexoraTheme.cs`, `ProceduralGlassSprites.cs`, `NexoraAudioSynth.cs` | Color/spacing tokens, procedural SDF 9-slice rounded glass panels, specular rims, soft shadows, and procedural UI/timer chimes |
| **XR & Experimental VR** | `NexoraAREnvironment.cs`, `ARPlaneVisualizerLite.cs`, `ExperimentalImmersiveVrController.cs`, `NexoraVrLensDistortion.shader` | Fullscreen rear-camera passthrough, Android runtime camera permission, 6DoF ARCore tracking & recovery, H/V plane detection, environmental light estimation, depth occlusion (`AROcclusionManager`), tracking quality scoring, world anchors, unsupported fallback, and optional **Stereoscopic SBS VR Mode** (dual eye cameras, IMU gyro tracking, barrel lens K1/IPD controls, gaze dwell selection, 360° dome, and safety notice) |
| **MediaPipe, Voice & AI** | `ISpatialHandTracker.cs`, `GestureFilterPipeline.cs`, `MediaPipeAndroidHandTracker.cs`, `SpatialHandGestureRouter.cs`, `ArCameraCpuFrameProvider.cs`, `NexoraHandLandmarkerBridge.java`, `NexoraVoiceCommandController.cs`, `NexoraAutonomousAgent.cs`, `NexoraAndroidSystemBridge.java` | Android `com.google.mediapipe:tasks-vision:0.10.26.1` (`HandLandmarker` 2-hand × 21-landmark async runner over ARCore `XRCpuImage` RGBA frames), full gesture state machine, Android `SpeechRecognizer` voice commands, Android `ACTION_OPEN_DOCUMENT` picker, thermal/battery telemetry, spatial overlap avoidance, and adaptive quality scaling |
| **Spatial UI & Apps** | `SpatialWindow.cs`, `CurvedPanelEffect.cs`, `WorkspaceLayoutStore.cs`, `WindowChromeFactory.cs`, `NexoraWorkspaceController.cs`, `MediaPlayerApp.cs`, `GalleryApp.cs`, `DocumentReaderApp.cs`, `WhiteboardApp.cs`, `ModelViewerApp.cs`, `SpatialBrowserApp.cs`, `LauncherController.cs`, `DiagnosticsApp.cs`, `CurvedDockController.cs`, `NotesApp.cs`, `CalculatorApp.cs`, `ClockApp.cs`, `SettingsApp.cs` | 10+ productivity & utility modules: Curved Cinema Media Player (local scan, picker, volume, speed), Gallery (slideshow, rotate, zoom), PDF & Doc Reader (`PdfRenderer`), Whiteboard (air drawing, undo/redo, PNG export), 3D Viewer (`.obj` import, wireframe, AR spawn), Searchable Notes, Scientific Calculator, Clock & Calendar, Secure External Browser Companion, Scrollable Launcher, 12-pod Curved Dock, Privacy/Settings, and Live Diagnostics |

Automated Unity Editor tooling lives under [My project/Assets/Editor/](My%20project/Assets/Editor/):
- `ProjectBootstrap/PackageInstaller.cs` — Headless UPM resolver for XR Management, AR Foundation, and ARCore
- `Nexora/NexoraProjectConfigurator.cs` — Automated Android (`IL2CPP`, `ARM64`, API 26+, Landscape, OpenGLES3/Vulkan), XR Plug-in Management (`ARCoreLoader` optional), and URP (`ARBackgroundRendererFeature` + `ARCommandBufferSupportRendererFeature`) configuration
- `Nexora/NexoraAndroidManifestPostprocessor.cs` — `IPostGenerateGradleAndroidProject` injector guaranteeing `CAMERA`, `RECORD_AUDIO`, `READ_MEDIA_VIDEO`, `READ_MEDIA_IMAGES`, `READ_EXTERNAL_STORAGE` (`maxSdkVersion="32"`), optional `android.hardware.camera.ar`, and Android 11+ `<queries>` (`android.speech.RecognitionService`, `https` `ACTION_VIEW`)
- `Nexora/NexoraSceneAndBuildAutomation.cs` — Procedural scene/prefab generator (`NEXORA_XR_Workspace.unity`) and Android APK build automation (`Builds/Android/NEXORA-XR.apk`, package `com.harish.nexoraxr`)

---

## Screenshots (Captured from Unity PlayMode Renders)

| Animated Startup Welcome | Default Mixed-Reality Cockpit |
|---|---|
| ![Startup Experience](docs/screenshots/nexora-startup.png) | ![Default Workspace](docs/screenshots/nexora-default.png) |

| Spatial Apps & Browser Companion | Clock & Calendar / Settings |
|---|---|
| ![Spatial Browser](docs/screenshots/nexora-browser-apps.png) | ![Clock and Settings](docs/screenshots/nexora-clock-settings.png) |

| Gallery & PDF Reader | AIRSCRIBE Whiteboard & 3D Viewer |
|---|---|
| ![Gallery and Docs](docs/screenshots/nexora-gallery-docs.png) | ![Whiteboard and 3D](docs/screenshots/nexora-board-3d.png) |

---

## Controls

- **Hand Gestures (Android MediaPipe 2-Hand / 21-Landmark):**
  - **Index finger:** Virtual air cursor.
  - **Thumb + Index pinch / move:** Click UI buttons or drag spatial windows (`Window Snap` aligns shelves/siblings on release).
  - **Two-handed pinch / rotation:** Scale or rotate the focused spatial window.
  - **Open palm hold (0.45s):** Open App Launcher.
  - **Closed fist hold (0.55s):** Hide / toggle interface HUD.
  - **Swipe Left / Right & Up / Down:** Cycle applications horizontally or scroll focused `ScrollRect` vertically.
  - **Deliberate Double Pinch:** Trigger secondary action (Cinema toggle, 3D wireframe toggle, or quick resize).
  - **Pinch + Move on Whiteboard:** Draw strokes directly in air space.
- **Voice Control (`Mic` in Top Bar):** Offline-preferred Android `SpeechRecognizer` supporting commands such as `"Open notes"`, `"Open cinema"`, `"Open whiteboard"`, `"Open calculator"`, `"Open browser"`, `"Increase screen size"`, `"Play video"`, `"Pause video"`, `"Recenter workspace"`, `"Hide interface"`, and `"Show interface"`.
- **Touchscreen Fallback (Always Prioritized):** Single-finger drag/tap, two-finger pinch & twist, and Editor mouse look/scroll.
- **Window chrome & Workspace Controls:** `D-` / `D+` (viewing depth), `R` (rotate), `S-` / `+` (scale), `M` (maximize/restore), `F` (toggle smooth view-following vs world-locked anchor), `-` (minimize), `X` (close), plus **Smart Arrange Grid**, **Save Layout** (`nexora_workspace_layout.json`), and **Experimental SBS VR Mode** (`IPD`, `Lens K1`, `Gaze Dwell`, `360 Dome`, `Recenter`).
- **Bottom Curved Dock:** Quick toggle for `Media`, `Gallery`, `Docs`, `Notes`, `Board`, `3D`, `Calc`, `Clock`, `Web`, `Settings`, **Recenter**, and **Hide UI**.

---

## Project Setup & Building Locally

### Prerequisites
- **Unity `6000.7.0f1` (Unity 6.7 LTS)** with **Android Build Support** (Android SDK, NDK, OpenJDK 17, Gradle).
- ARCore-capable Android smartphone (`Android 8.0+ / API 26+`, ARM64) for full 6DoF physical testing.

### Open in Unity Editor
1. Clone this repository and open `My project/` in **Unity `6000.7.0f1`**.
2. Open scene `Assets/Scenes/NEXORA_XR_Workspace.unity`.
3. Press **Play** to inspect the Editor Spatial Preview (hold right-mouse button to look around and inspect 3D window depth).

### Headless CLI Automation (Windows PowerShell)
Run tests or build `Builds/Android/NEXORA-XR.apk` directly via Unity batchmode:

```powershell
$unity = "C:\Program Files\Unity\Hub\Editor\6000.7.0f1\Editor\Unity.exe"
$proj  = "$PWD\My project"

# Run EditMode & PlayMode automated tests (keep Unity Hub running for local licensing IPC)
Start-Process -FilePath $unity -ArgumentList "-batchmode","-nographics","-projectPath","`"$proj`"","-runTests","-testPlatform","EditMode","-testResults","`"$proj\Logs\EditModeResults.xml`"" -NoNewWindow -Wait
Start-Process -FilePath $unity -ArgumentList "-batchmode","-projectPath","`"$proj`"","-runTests","-testPlatform","PlayMode","-testResults","`"$proj\Logs\PlayModeResults.xml`"" -NoNewWindow -Wait

# Build Final Android APK (Builds/Android/NEXORA-XR.apk)
Start-Process -FilePath $unity -ArgumentList "-batchmode","-nographics","-quit","-projectPath","`"$proj`"","-executeMethod","Nexora.Editor.NexoraSceneAndBuildAutomation.BuildDevelopmentApk","-logFile","`"$proj\Logs\unity_apk_build.log`"" -NoNewWindow -Wait
```

### Install on Android Device
```sh
adb install -r Builds/Android/NEXORA-XR.apk
```

See [CHANGELOG.md](CHANGELOG.md) and [PROJECT_STATUS.md](PROJECT_STATUS.md) for release history and verification status.

---

## Build & Validation Status

- **Verified APK Artifact (`Development Build` / Debug-Signed):**
  - **Paths:** `Builds/Android/NEXORA-XR.apk` & `My project/Builds/Android/NEXORA-XR.apk` (previous build preserved at `Builds/Android/NEXORA-XR-v1.0.0-backup.apk`)
  - **Package:** `com.harish.nexoraxr` (`versionName 1.0.0`, `versionCode 3`, `arm64-v8a`, `minSdkVersion 26`, `targetSdkVersion 36`, `UnityPlayerGameActivity`)
  - **Size & Timestamp:** `83,930,882` bytes (`80.04 MB`), built `2026-12-16 19:41:28`
  - **SHA-256:** `43E527D96E37D1D0338A65C9A69C24AF040F29EF425476FF37851608AFADE6F6`
  - **Verified Manifest Permissions & Queries:** `CAMERA`, `RECORD_AUDIO`, `READ_MEDIA_VIDEO`, `READ_MEDIA_IMAGES`, `READ_EXTERNAL_STORAGE (maxSdkVersion=32)`, `INTERNET`, `MODIFY_AUDIO_SETTINGS`, `BLUETOOTH`, `ACCESS_NETWORK_STATE`, `android.hardware.camera.ar (required=false)`, `<queries>` (`android.speech.RecognitionService`, `https` `ACTION_VIEW`, `com.google.ar.core`)
  - **Verified Packaged Libraries & Assets:** `libil2cpp.so`, `libunity.so`, `libUnityARCore.so`, `libarcore_sdk_c.so`, `libarcore_sdk_jni.so`, `libmediapipe_tasks_vision_jni.so`, `classes.dex`–`classes8.dex`, and uncompressed `assets/Nexora/hand_landmarker.task` (`7,819,105` bytes).
- **Editor EditMode & PlayMode Validation:**
  - `NexoraEditModeTests`: **12/12 passed** (`0.437s`, 0 failed, 0 skipped).
  - `NexoraPlayModeTests`: **1/1 passed** (`7.906s`, 0 failed, 0 skipped).
  - **Measured Unity Editor PlayMode Baseline (Windows D3D12, `1920x1080` capture):** `16.56 ms` avg frame time (`60.4 FPS` over 30 frames), `62.4 MB` managed heap (`711.3 MB` Editor-process total allocated memory). Editor measurements do not include Android ARCore camera, MediaPipe native TFLite inference, or Android GPU memory overhead.
- **Physical Smartphone Testing Requirements (Pending Attached Hardware):**
  - Requires an ARM64 Android smartphone (`Android 8.0+` / API 26+, Google Play Services for AR installed, rear camera, microphone) connected via USB debugging (`adb devices` currently lists zero attached devices).
  - Physical hardware checklist after `adb install -r Builds/Android/NEXORA-XR.apk`:
    1. Grant Camera, Microphone, and Media permissions and confirm live fullscreen rear-camera passthrough and 6DoF world-locked window anchoring (plus recovery on camera obstruction/resume).
    2. Verify MediaPipe hand tracking throughput/latency, pinch drag/scale/rotate, and `Whiteboard` air drawing under indoor lighting, ensuring touchscreen controls work cleanly if hands leave frame.
    3. Verify Android `SpeechRecognizer` voice commands, `ACTION_OPEN_DOCUMENT` media/PDF/photo/OBJ pickers, `PdfRenderer` document paging, external HTTPS browser launch, thermal/FPS diagnostics, and Experimental SBS VR (`AttitudeSensor` IMU) seated controls.
