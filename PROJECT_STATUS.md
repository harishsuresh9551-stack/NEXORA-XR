# NEXORA XR — Project Status

**Application:** NEXORA XR  
**Designed by:** HARISH SAI KRISHNAN  
**Package:** `com.harish.nexoraxr` (`1.0.0`, `versionCode 3`, ARM64, Android API 26–36)  
**Engine & Stack:** Unity `6000.7.0f1` (Unity 6.7 LTS), URP `17.7.0`, AR Foundation `6.7.1`, Google ARCore XR Plugin `6.7.1`, XR Plug-in Management `6.0.0`, Input System `6.7.0`  
**Branch / Repository:** `main` — `https://github.com/harishsuresh9551-stack/NEXORA-XR`

---

## Completed & Verified Features (Editor Tests + APK Build Passing)

- **Headset Mixed Reality Primary Mode (`NEXORA_XR_Headset.unity`, Scene Index 0):** Binocular side-by-side stereo eye cameras (`VrLeftEyeCamera`, `VrRightEyeCamera` at `960–1280px` RTs + `HeadCenterRayCamera`), `NEXORA/VrBarrelDistortion` lens warp shader (`_K1`, `_K2`, `_Zoom`, pure `(0,0,0)` OLED bezel mask), 4 viewer profiles (`CardboardV2`, `GenericVrBox`, `WideFovHeadset`, `FlatSplit`), `AttitudeSensor` / gyro 3DoF tracking + yaw recenter, single-stream `HeadsetRearWebCam` (`1280x720`) passthrough quad, and head-gaze dwell fallback (suppressed when hands tracked).
- **Multi-Mode AR & Desk Pipelines (`NEXORA_XR_Workspace.unity`, Scene Index 1):** Dynamic switching between **Headset Mixed Reality**, **Immersive 360 VR**, **Handheld 6DoF AR** (`ARSession`, H/V plane detection, `ARAnchor`, depth occlusion, light estimation), and **Desk Stand Front Camera** mode with strict 2-frame hardware camera lock release (`ArCameraCpuFrameProvider.cs`).
- **Controller-Free Hand Tracking & Stereo Visualizer:** Async Android `MediaPipe Tasks Vision 0.10.26.1` (`NexoraHandLandmarkerBridge.java` + `224x168` RGBA `sbyte[]`), `OneEuroScalarFilter`, pinch hysteresis/dwell, 3D stereo cursor + optional 21-joint wireframe skeletons (`HeadsetVirtualHandVisualizer.cs`), `Index` pointing, `Pinch` click/drag, `Two-hand` resize/rotate, `Two-finger` scroll, `Open palm` Launcher, `Palm up` Dock toggle, `Closed fist` minimize, `Thumbs up` media play/pause, `Double pinch` maximize, and `Dual open-palm` workspace recenter.
- **Offscreen Chromium Spatial Browser, YouTube & Air Keyboard:**
  - `NexoraOffscreenWebViewPlugin.java` (`VirtualDisplay` + `Presentation` + `ImageReader` RGBA + automatic `Canvas` fallback) & `AndroidWebViewTextureBridge.cs`.
  - `SpatialBrowserApp.cs` (up to 4 tabs, Back/Fwd/Reload, omnibox search, bookmarks, `SpatialWebSurfaceInput` `MotionEvent` click/drag/two-finger scroll).
  - `YouTubeApp.cs` (`https://m.youtube.com` search, categories, HTML5 `<video>` Play/Pause/`-10s`/`+10s`/Mute, Cinema expansion & room dimming).
  - `SpatialVirtualKeyboard.cs` (3D floating QWERTY + Shift + `123/#+=` + `.com`/`https://`, target routing into Browser URL, YouTube Search, Web `<input>`, and Notes).
- **Spatial Productivity Apps & Virtual Cinema:** Media Player (Curved/Flat geometry toggle, distance `-/+`, backdrop switch, room dim, local file scan & picker), Spatial Whiteboard (transparent PNG export, rainbow brush, shapes, air strokes), 3D Viewer (`.obj` import, wireframe, AR spawn), PDF Reader (`PdfRenderer`), Gallery, Notes (JSON storage), Calculator, Clock/Stopwatch/Timer/Calendar, Settings (Headset Optics + Mode selector), Diagnostics (hidden by default), and 14-pod Curved Dock.
- **Original LinkedIn Showcase & Docs Visuals:** 6 `1920x1080` non-AI engineering/product PNG slides in `docs/linkedin_showcase/` + stereo PlayMode captures in `docs/screenshots/`.

## Unfinished, Partial, or Hardware-Gated Items

- **Physical Hardware Retest of Latest Headset MR / Offscreen WebView Build (`PENDING DEVICE RECONNECT`):** Core Handheld AR 6DoF + MediaPipe (`~54.7ms`) were verified on `vivo / iQOO I2221` (Android 16 ARM64) prior to the Headset Primary / Offscreen WebView milestones; `iQOO I2221` Wireless ADB (`192.168.1.4:45607`) was disconnected during this build session, so physical headset SBS alignment, live Chromium `VirtualDisplay` frame rate on `I2221`, and gesture UX on the `2026-12-20` APK remain `IMPLEMENTED BUT UNTESTED` on phone silicon.
- **Release Keystore Signing (`PARTIALLY IMPLEMENTED`):** `Builds/Android/NEXORA-XR.apk` is built with `BuildOptions.Development` and debug signing rather than a Play Store release keystore.

## Known Errors & Warnings

- Zero active Unity C#, Java/Gradle, or AndroidManifest build errors (`EditMode 16/16`, `PlayMode 2/2`, `BuildDevelopmentApk ExitCode 0`).

## Latest Verified Test Results

- **EditMode (`Logs/editmode_m6_4.xml`):** `16/16` passed (`0` failed, `0` skipped).
- **PlayMode (`Logs/playmode_m6_4.xml`):** `2/2` passed (`WorkspaceScene` & `HeadsetScene`, `0` failed, `0` skipped).

## Latest APK Build Information

- **File Paths:** `Builds/Android/NEXORA-XR.apk` and `My project/Builds/Android/NEXORA-XR.apk`
- **Build Configuration:** `Development` build (`BuildOptions.Development`), debug-signed
- **Timestamp:** `2026-12-20 17:24:36` (local)
- **File Size:** `84,370,468` bytes (`80.46 MB`)
- **SHA-256:** `3C786114B75AE00D32E799058A10994F5DB2769927FAD2F7979B1A9FD373AB4E`
- **Package & Arch:** `com.harish.nexoraxr`, `versionName 1.0.0`, `versionCode 3`, `arm64-v8a`

## Next Actionable Milestone

- Reconnect `iQOO I2221` via USB debugging or Wireless ADB (`adb install -r Builds/Android/NEXORA-XR.apk`), inspect live `Unity` / `NexoraWebView` / `NexoraMediaPipe` logcat, verify binocular passthrough + offscreen Chromium YouTube/Browser + Virtual Keyboard typing on device, and publish prerelease on GitHub Releases once verified on phone.
