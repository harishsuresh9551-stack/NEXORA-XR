# NEXORA XR

**Mixed-Reality Spatial Computing Headset & Smartphone OS for Android**  
Designed by **HARISH SAI KRISHNAN**

---

## Overview

**NEXORA XR** transforms an ordinary Android smartphone and an affordable VR headset enclosure into a hands-free Mixed-Reality (MR) spatial computer built with **Unity 6.7 LTS (`6000.7.0f1`)**, **AR Foundation (`6.7.1`)**, **Google ARCore XR Plug-in (`6.7.1`)**, **Universal Render Pipeline (`17.7.0`)**, and **Input System (`6.7.0`)**.

Four unified operating modes switch dynamically at runtime without reloading scenes:
1. **Headset Mixed Reality Mode (Primary, `NEXORA_XR_Headset.unity`):** Binocular side-by-side stereoscopic rendering with `NEXORA/VrBarrelDistortion` lens correction, OLED black bezels, `AttitudeSensor` 3DoF head tracking, shared rear-camera passthrough, and controller-free 21-joint MediaPipe air-hand interaction.
2. **Immersive VR Mode:** Full 360° Virtual Theater & Nebula environment for Virtual Cinema and distraction-free spatial computing.
3. **Handheld AR Mode (`NEXORA_XR_Workspace.unity`):** Fullscreen ARCore 6DoF plane detection, depth occlusion, light estimation, and world-anchored floating windows.
4. **Desk Stand Mode:** Front-facing camera hands-free operation while mounted on a desk stand.

---

## Architecture & Key Modules

All core runtime C# systems live inside the `Nexora.Runtime` assembly ([My project/Assets/Scripts/Nexora/](My%20project/Assets/Scripts/Nexora/)):

| Layer | Scripts | Responsibilities |
|---|---|---|
| **Core & Visuals** | `NexoraTheme.cs`, `ProceduralGlassSprites.cs`, `NexoraAudioSynth.cs` | Color/spacing tokens, procedural SDF 9-slice rounded glass panels, specular rims, soft shadows, and procedural UI/timer chimes |
| **XR & Headset Stereo Engine** | `NexoraAREnvironment.cs`, `ARPlaneVisualizerLite.cs`, `ExperimentalImmersiveVrController.cs`, `NexoraVrLensDistortion.shader` | Unified 4-mode lifecycle (`HeadsetMixedReality`, `ImmersiveVr`, `HandheldAr`, `DeskMode`), binocular SBS left/right eye cameras (`IPD`, `FOV`, `K1`/`K2` lens barrel warp, zoom, 4 viewer profiles, OLED black mask), `AttitudeSensor` / gyro 3DoF head tracking, rear `WebCamTexture` passthrough quad, 6DoF ARCore plane/anchor/depth occlusion, environmental light estimation, and head-gaze dwell fallback |
| **MediaPipe, WebView & Native Bridge** | `ISpatialHandTracker.cs`, `GestureFilterPipeline.cs`, `MediaPipeAndroidHandTracker.cs`, `SpatialHandGestureRouter.cs`, `HeadsetVirtualHandVisualizer.cs`, `ArCameraCpuFrameProvider.cs`, `NexoraHandLandmarkerBridge.java`, `AndroidWebViewTextureBridge.cs`, `NexoraOffscreenWebViewPlugin.java`, `NexoraVoiceCommandController.cs`, `NexoraAutonomousAgent.cs`, `NexoraAndroidSystemBridge.java` | Single-stream camera acquisition (`ArCoreRearCpu`, `HeadsetRearWebCam`, `DeskFrontWebCam`), Android `com.google.mediapipe:tasks-vision:0.10.26.1` (2-hand × 21-landmark async runner), stereo 3D cursor + virtual hand skeleton visualizer, Android `VirtualDisplay` + `Presentation` + `ImageReader` offscreen Chromium WebView texture streaming (`Canvas` fallback), `SpeechRecognizer` voice control, `ACTION_OPEN_DOCUMENT` picker, and adaptive render scaling |
| **Spatial UI & Apps** | `SpatialWindow.cs`, `CurvedPanelEffect.cs`, `WorkspaceLayoutStore.cs`, `WindowChromeFactory.cs`, `NexoraWorkspaceController.cs`, `MediaPlayerApp.cs`, `YouTubeApp.cs`, `SpatialBrowserApp.cs`, `SpatialVirtualKeyboard.cs`, `GalleryApp.cs`, `DocumentReaderApp.cs`, `WhiteboardApp.cs`, `ModelViewerApp.cs`, `LauncherController.cs`, `DiagnosticsApp.cs`, `CurvedDockController.cs`, `NotesApp.cs`, `CalculatorApp.cs`, `ClockApp.cs`, `SettingsApp.cs` | 14+ productivity & spatial OS modules: **NEXORA YouTube** (search, categories, HTML5 playback/seek, Cinema mode), multi-tab **Spatial Browser** (offscreen Chromium texture + tabs/bookmarks/drag scroll), **Virtual Keyboard** (air-pinch QWERTY + Shift + `123/#+=`), Curved **Media Cinema** (flat/curved geometry, distance steppers, backdrop dim), **Gallery**, **PDF Reader**, **Whiteboard**, **3D Viewer**, **Notes**, **Calculator**, **Clock & Calendar**, **Settings**, **Diagnostics** (hidden by default), **App Launcher**, and 14-pod **Curved Dock** |

Automated Unity Editor tooling lives under [My project/Assets/Editor/](My%20project/Assets/Editor/):
- `ProjectBootstrap/PackageInstaller.cs` — Headless UPM resolver for XR Management, AR Foundation, and ARCore
- `Nexora/NexoraProjectConfigurator.cs` — Automated Android (`IL2CPP`, `ARM64`, API 26+, Landscape, OpenGLES3/Vulkan), XR Plug-in Management (`ARCoreLoader` optional), and URP (`ARBackgroundRendererFeature` + `ARCommandBufferSupportRendererFeature`) configuration
- `Nexora/NexoraAndroidManifestPostprocessor.cs` — `IPostGenerateGradleAndroidProject` injector guaranteeing `CAMERA`, `INTERNET`, `RECORD_AUDIO`, `HIGH_SAMPLING_RATE_SENSORS`, `READ_MEDIA_VIDEO`, `READ_MEDIA_IMAGES`, `READ_EXTERNAL_STORAGE` (`maxSdkVersion="32"`), optional `android.hardware.camera.ar`, and Android 11+ `<queries>` (`android.speech.RecognitionService`, `https` `ACTION_VIEW`)
- `Nexora/NexoraSceneAndBuildAutomation.cs` — Procedural scene/prefab generator (`NEXORA_XR_Headset.unity` as primary scene index `0`, `NEXORA_XR_Workspace.unity` as scene index `1`) and Android APK build automation (`Builds/Android/NEXORA-XR.apk`, package `com.harish.nexoraxr`)

---

## Screenshots & LinkedIn Showcase Visuals

### Unity PlayMode Stereo SBS & Spatial Renders
| Binocular Headset SBS Lens Distortion | Headset YouTube, Chrome & Virtual Keyboard |
|---|---|
| ![Headset Stereo SBS](docs/screenshots/nexora-headset-sbs.png) | ![Headset M6 YouTube Browser](docs/screenshots/nexora-headset-m6.png) |

| Animated Startup Welcome | Default Mixed-Reality Cockpit |
|---|---|
| ![Startup Experience](docs/screenshots/nexora-startup.png) | ![Default Workspace](docs/screenshots/nexora-default.png) |

| Gallery & PDF Reader | Spatial Whiteboard & 3D Viewer |
|---|---|
| ![Gallery and Docs](docs/screenshots/nexora-gallery-docs.png) | ![Whiteboard and 3D](docs/screenshots/nexora-board-3d.png) |

### Architecture & Product Showcase Deck ([docs/linkedin_showcase/](docs/linkedin_showcase/))
- [01_nexora_xr_hero_overview.png](docs/linkedin_showcase/01_nexora_xr_hero_overview.png) — Hero Smartphone + VR Headset Spatial Overview
- [02_frontend_spatial_ui_architecture.png](docs/linkedin_showcase/02_frontend_spatial_ui_architecture.png) — Frontend & Spatial UI Architecture (`Unity 6.7` + URP SBS)
- [03_backend_cv_android_pipeline.png](docs/linkedin_showcase/03_backend_cv_android_pipeline.png) — Backend, MediaPipe CV & Offscreen Chromium Pipeline
- [04_how_ar_works_on_phone.png](docs/linkedin_showcase/04_how_ar_works_on_phone.png) — How Mixed-Reality AR & 21-Joint Hand Tracking Work
- [05_youtube_and_chrome_spatial_browsing.png](docs/linkedin_showcase/05_youtube_and_chrome_spatial_browsing.png) — YouTube & Chrome Spatial Web Browsing with Virtual Keyboard
- [06_vr_headset_and_ecosystem.png](docs/linkedin_showcase/06_vr_headset_and_ecosystem.png) — Wearable VR Headset Mode & Complete Spatial OS Ecosystem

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

# Run EditMode & PlayMode automated tests (keep Unity Hub running for local licensing IPC; omit -nographics)
Start-Process -FilePath $unity -ArgumentList "-batchmode","-projectPath","`"$proj`"","-runTests","-testPlatform","EditMode","-testResults","`"$proj\Logs\EditModeResults.xml`"" -NoNewWindow -Wait
Start-Process -FilePath $unity -ArgumentList "-batchmode","-projectPath","`"$proj`"","-runTests","-testPlatform","PlayMode","-testResults","`"$proj\Logs\PlayModeResults.xml`"" -NoNewWindow -Wait

# Build Final Android APK (Builds/Android/NEXORA-XR.apk)
Start-Process -FilePath $unity -ArgumentList "-batchmode","-quit","-projectPath","`"$proj`"","-executeMethod","Nexora.Editor.NexoraSceneAndBuildAutomation.BuildDevelopmentApk","-logFile","`"$proj\Logs\unity_apk_build.log`"" -NoNewWindow -Wait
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
