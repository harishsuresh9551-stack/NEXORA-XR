# Changelog

All notable milestones in **NEXORA XR** (`Designed by HARISH SAI KRISHNAN`) are documented in this file.

## [1.0.1-dev] - 2026-12-16
### Added & Improved
- **Animated Startup Experience & App Lifecycle:** Added animated translucent startup splash card (`NEXORA XR · Designed by HARISH SAI KRISHNAN` with smooth progress fill on `ScreenSpaceCamera`) plus `OnApplicationPause` lifecycle handling across `NexoraWorkspaceController`, `NexoraAREnvironment`, and `ArCameraCpuFrameProvider` (auto-pausing media, saving layout, resetting CPU frame bridge, and re-checking Android Camera permissions on resume).
- **Spatial Window Controls (`F` & `M`):** Added per-window smooth **View-Following (`F`)** vs **World-Locked** toggle and **Maximize (`M`)** chrome buttons cleanly in `WindowChromeFactory` & `SpatialWindow`.
- **AIRSCRIBE Spatial Whiteboard Upgrades:** Added **Rainbow Brush**, **Shape Tools** (`Free`, `Line`, `Circle`, `Rect` with live drag preview), and **Transparent Canvas (`alpha = 0`) + Transparent PNG Export** alongside frosted slate backdrop toggle (`ClearBG`/`SlateBG`).
- **Notes Safety & Verification:** Added 3-second two-tap inline **`Delete -> Confirm?`** guard in `NotesApp`, expanded `NexoraEditModeTests` (**12/12 passed**) and `NexoraPlayModeTests` (**1/1 passed**, `16.56 ms` / `60.4 FPS`), rebuilt `Builds/Android/NEXORA-XR.apk` (`83,930,882` bytes / `80.04 MB`, SHA-256 `43E527D96E37D1D0338A65C9A69C24AF040F29EF425476FF37851608AFADE6F6`), and preserved `NEXORA-XR-v1.0.0-backup.apk`.

## [1.0.0] - 2026-12-16
### Added
- **App Identity & Packaging:** Finalized Android package identifier `com.harish.nexoraxr`, output APK path `Builds/Android/NEXORA-XR.apk` (`66,550,414` bytes / `63.47 MB`, SHA-256 `F89B51298B35DE3B4C7AEDE5CE24CDBEF1078FAEFF01079F76DD49C0194E33E2`, Development build), procedural `512x512` Spatial Portal app icon (`NexoraAppIcon.png`), `1024x512` Spatial Horizon splash asset (`NexoraSplashLogo.png`), and `NexoraAndroidManifestPostprocessor.cs` guaranteeing `CAMERA`, `RECORD_AUDIO`, `READ_MEDIA_VIDEO`, `READ_MEDIA_IMAGES`, `READ_EXTERNAL_STORAGE (maxSdkVersion=32)`, optional `android.hardware.camera.ar`, and Android 11+ `<queries>` (`android.speech.RecognitionService`, `https` `ACTION_VIEW`).
- **UI Polish & Verification:** Updated `WindowChromeFactory` single-line auto-sizing button pills (`ModelViewerApp`, `GalleryApp`, `DocumentReaderApp`), raised default glass panel opacity to `0.90f` for multi-window legibility, fixed wireframe mesh disposal and index-format parity in `ModelViewerApp`, and added 30-frame/memory telemetry checks to `NexoraPlayModeTests`.
- **Core AR Enhancements:** Integrated `AROcclusionManager` depth-based occlusion toggle (`EnvironmentDepthMode.Fastest` / graceful hardware check), real-time AR camera environmental light estimation (`averageBrightness`, `averageColorTemperature`, `mainLightDirection`), and live tracking quality scoring (`0–100%`).
- **Android MediaPipe & Gesture Engine:** Bundled `com.google.mediapipe:tasks-vision:0.10.26.1` (`libmediapipe_tasks_vision_jni.so` ARM64 + uncompressed `hand_landmarker.task`), asynchronous `NexoraHandLandmarkerBridge.java` over throttled ARCore `XRCpuImage.ConvertAsync` frames, virtual air cursor, pinch select/drag, two-handed pinch scale & rotation, open palm hold (Launcher), closed fist hold (Hide UI), swipe left/right (App switcher), swipe up/down (Scroll), deliberate double pinch (Secondary action), pinch-and-move air drawing on Whiteboard, calibration, and touchscreen priority fallback.
- **Spatial Browser, Voice & Autonomous Intelligence:**
  - `SpatialBrowserApp`: Secure external Android HTTPS browser integration + quick bookmarks + history.
  - `NexoraVoiceCommandController`: Offline-preferred Android `SpeechRecognizer` with runtime-gated `RECORD_AUDIO` permission, Mic status indicator, and 18 voice commands.
  - `NexoraAutonomousAgent`: Spatial collision avoidance, tracking/distance recentering suggestions, and FPS/battery/Android-thermal adaptive URP render scaling.
- **App Feature Completeness:** Added Audio Volume slider & System Video Picker (`ACTION_OPEN_DOCUMENT`) to Media Player; Slideshow, Rotate 90°, and Photo Picker to Gallery; Note Search Filter to Notes; Redo stack & air-pinch drawing to Whiteboard; `.obj` local mesh parser, System File Picker, and URP-safe triangle-edge Wireframe overlay to 3D Model Viewer; Privacy Data Clear, Depth Occlusion, Auto AI, and Quality Tier controls to Settings; and live Memory/Thermal/Light/Tracking telemetry to Diagnostics.
- **Experimental Immersive VR Mode:** Added stereoscopic split-screen cameras (`IPD` + barrel lens `K1` distortion shader), `AttitudeSensor` gyroscope head tracking, 360° equirectangular nebula/media dome, head-controlled gaze dwell selection, and seated-use safety notice (keeping handheld AR default and never duplicating monocular camera frames).

## [0.2.0-alpha] - 2026-12-15
### Added
- Added Gallery, PDF & Doc Reader (`android.graphics.pdf.PdfRenderer`), Spatial Whiteboard, Interactive 3D Model Viewer, persistent Calendar reminders, curved Vision screen mesh effect, depth (`D-/D+`) chrome controls, and `ISpatialHandTracker` modular architecture.

## [0.1.0-alpha] - 2026-12-15
### Added
- Initialized NEXORA XR on Unity `6000.7.0f1` with AR Foundation `6.7.1`, Google ARCore `6.7.1`, URP `17.7.0`, Input System `6.7.0`, fullscreen rear-camera passthrough, world anchors, surface reticle, floating glass cockpit, Media Player, Notes, Calculator, Clock, Settings, and Diagnostics.
