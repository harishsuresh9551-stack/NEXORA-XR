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
| **XR Environment** | `NexoraAREnvironment.cs`, `ARPlaneVisualizerLite.cs` | Fullscreen rear-camera passthrough, Android runtime camera permission request, 6DoF ARCore tracking & recovery, horizontal/vertical plane detection, live 3D surface placement reticle, world-space anchors (`TryAddAnchorAsync` / `AttachAnchor`), and unsupported-device fallback |
| **Spatial & Hand Input** | `ISpatialInteractable.cs`, `SpatialWindow.cs`, `CurvedPanelEffect.cs`, `SpatialGestureController.cs`, `ISpatialHandTracker.cs`, `GestureFilterPipeline.cs`, `SpatialHandGestureRouter.cs`, `ArCameraCpuFrameProvider.cs` | Cylindrical 3D curved media screen, spherical window drag, two-finger pinch-to-zoom (`0.55x–1.85x`), `D-/D+` depth adjust, twist/button rotation, focus sorting, spring animations, One-Euro jitter filter, palm-normalized pinch hysteresis, accidental-input suppression, and ARCore CPU frame bridge yielding cleanly to touchscreen primary input |
| **UI & Workspace** | `WindowChromeFactory.cs`, `NexoraWorkspaceController.cs` | Curved spatial cockpit assembly, top minimal branding bar, window chrome controls (`D-`, `D+`, `R`, `S-`, `+`, `-`, `X`), Cinema mode, Recenter, Reset Workspace, reusable ScrollViews, and collapsible Hide/Restore HUD overlay |
| **Applications** | `MediaPlayerApp.cs`, `GalleryApp.cs`, `DocumentReaderApp.cs`, `WhiteboardApp.cs`, `ModelViewerApp.cs`, `LauncherController.cs`, `DiagnosticsApp.cs`, `CurvedDockController.cs`, `NotesApp.cs`, `CalculatorApp.cs`, `ClockApp.cs`, `SettingsApp.cs` | Curved Media Player (`VideoPlayer` + `RenderTexture` + interactive `Files` local storage drawer + Cinema expand), Image Gallery (`Pictures/DCIM` + whiteboard snapshot viewer), PDF & Doc Reader (`android.graphics.pdf.PdfRenderer` + bundled manuals), Spatial Whiteboard (interpolated brush/glow/eraser + undo + PNG export), Interactive 3D Model Viewer (orbit stage + Spawn in AR room), Scrollable App Launcher, real FPS/AR/Input Diagnostics, 11-pod Curved Dock, JSON Notes, scientific Calculator, Clock/Stopwatch/Timer + persistent Calendar (`nexora_events.json`), and `PlayerPrefs` Settings (`Translucency`, `Scale`, `Workspace Distance 0.90m–2.60m`) |

Automated Unity Editor tooling lives under [My project/Assets/Editor/](My%20project/Assets/Editor/):
- `ProjectBootstrap/PackageInstaller.cs` — Headless UPM resolver for XR Management, AR Foundation, and ARCore
- `Nexora/NexoraProjectConfigurator.cs` — Automated Android (`IL2CPP`, `ARM64`, API 26+, Landscape, OpenGLES3/Vulkan), XR Plug-in Management (`ARCoreLoader` optional), and URP (`ARBackgroundRendererFeature` + `ARCommandBufferSupportRendererFeature`) configuration
- `Nexora/NexoraSceneAndBuildAutomation.cs` — Procedural scene/prefab generator (`NEXORA_XR_Workspace.unity`) and Android APK build automation (`Builds/Android/NEXORA-XR-alpha.apk`)

---

## Controls

- **Tap controls / dock / launcher icons:** Launch, focus, minimize, or interact with any app window (`GraphicRaycaster` + `InputSystemUIInputModule`).
- **Drag top bar or bottom grab pill:** Move windows freely around your spatial arc.
- **Two-finger pinch & twist:** Scale (`55%–185%`) or rotate any spatial window.
- **Window chrome buttons:** `D-` / `D+` (push/pull viewing depth), `R` (rotate), `S-` / `+` (scale), `-` (minimize to dock), `X` (close).
- **Bottom Curved Dock:** Quick toggle for all 9 spatial apps (`Media`, `Gallery`, `Docs`, `Notes`, `Board`, `3D`, `Calc`, `Clock`, `Settings`), **Recenter**, and **Hide UI** (with a subtle bottom restore pill).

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
Run tests or build `Builds/Android/NEXORA-XR-alpha.apk` directly via Unity batchmode:

```powershell
$unity = "C:\Program Files\Unity\Hub\Editor\6000.7.0f1\Editor\Unity.exe"
$proj  = "$PWD\My project"

# Run EditMode & PlayMode automated tests
Start-Process -FilePath $unity -ArgumentList "-batchmode","-projectPath","`"$proj`"","-runTests","-testPlatform","EditMode","-testResults","`"$proj\Logs\editmode.xml`"" -Wait
Start-Process -FilePath $unity -ArgumentList "-batchmode","-projectPath","`"$proj`"","-runTests","-testPlatform","PlayMode","-testResults","`"$proj\Logs\playmode.xml`"" -Wait

# Build Development Android APK
Start-Process -FilePath $unity -ArgumentList "-batchmode","-quit","-projectPath","`"$proj`"","-executeMethod","Nexora.Editor.NexoraSceneAndBuildAutomation.BuildDevelopmentApk","-logFile","`"$proj\Logs\android-build.log`"" -Wait
```

### Install on Android Device
```sh
adb install -r Builds/Android/NEXORA-XR-alpha.apk
```

---

## Validation Status

- **Editor EditMode & PlayMode Validation:** Verified automated tests pass (`NexoraEditModeTests` and `NexoraPlayModeTests`), confirming scene assembly, URP/XR configuration, calculator evaluation, notes & calendar persistence, One-Euro pinch hysteresis filtering, all 11 spatial windows (Media Files drawer, Gallery, Docs, Whiteboard, 3D Model Viewer, Clock Calendar, Settings, Calculator, Notes, Launcher, Diagnostics), Cinema mode, and Android APK packaging (`package=com.harishsaikrishnan.nexoraxr`, `arm64-v8a`, `CAMERA` permission, `com.google.ar.core`).
- **Physical Smartphone Testing:** Live rear-camera passthrough rendering, physical 6DoF plane/anchor drift stability, Android `PdfRenderer` & scoped-storage file browsing, multi-touch pinch feel, and unsupported-device behavior require running the APK on a physical Android phone.
