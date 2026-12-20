using System.Collections;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.XR.ARFoundation;
using Nexora.Apps;
using Nexora.Core;
using Nexora.Input;
using Nexora.Spatial;
using Nexora.UI;
using Nexora.XR;

namespace Nexora.Tests.PlayMode
{
    public sealed class NexoraPlayModeTests
    {
        private static bool _ietWarningExpectedOnce;

        private static void ExpectIetSignInWarningOnce()
        {
            if (!_ietWarningExpectedOnce)
            {
                _ietWarningExpectedOnce = true;
                LogAssert.Expect(LogType.Warning, new Regex(@"User not signed in.*tutorials progress.*"));
            }
        }

        [UnityTest]
        public IEnumerator WorkspaceScene_InitializesAllSpatialAppsControlsAndFallbackNoticeCleanly()
        {
            // When running PlayMode on Windows Editor without XR Simulation loader on Standalone,
            // ARFoundation managers emit benign warnings for each missing mobile XR subsystem.
            for (int i = 0; i < 7; i++)
            {
                LogAssert.Expect(LogType.Warning, new Regex(@"^No active UnityEngine\.XR\..*"));
            }
            ExpectIetSignInWarningOnce();

            yield return SceneManager.LoadSceneAsync("Assets/Scenes/NEXORA_XR_Workspace.unity", LoadSceneMode.Single);
            yield return null;
            yield return null;

            Assert.AreEqual(1, Object.FindObjectsByType<EventSystem>().Length, "Exactly one EventSystem required.");
            var eventSystem = Object.FindAnyObjectByType<EventSystem>();
            Assert.IsNotNull(eventSystem.GetComponent<InputSystemUIInputModule>(), "Must use InputSystemUIInputModule.");

            Assert.IsNotNull(Object.FindAnyObjectByType<ARSession>());
            Assert.IsNotNull(Object.FindAnyObjectByType<XROrigin>());
            var env = Object.FindAnyObjectByType<NexoraAREnvironment>();
            Assert.IsNotNull(env);
            Assert.IsFalse(string.IsNullOrEmpty(env.GetStatusSummary()));

            var controller = Object.FindAnyObjectByType<NexoraWorkspaceController>();
            Assert.IsNotNull(controller);

            Canvas.ForceUpdateCanvases();

            var windows = Object.FindObjectsByType<SpatialWindow>(FindObjectsInactive.Include);
            Assert.GreaterOrEqual(windows.Length, 12, "Expected Media, Launcher, Diagnostics, Gallery, Docs, Notes, Whiteboard, Models, Calc, Clock, Browser, and Settings windows.");

            foreach (var win in windows)
            {
                var rt = win.GetComponent<RectTransform>();
                Assert.Greater(rt.rect.width, 100f, $"Window {win.WindowId} width invalid.");
                Assert.Greater(rt.rect.height, 100f, $"Window {win.WindowId} height invalid.");
            }

            // Exercise functional apps directly
            var media = Object.FindAnyObjectByType<MediaPlayerApp>(FindObjectsInactive.Include);
            Assert.IsNotNull(media);
            Assert.IsTrue(media.HasLoadedClips, "Media player must load clips.");

            var notes = Object.FindAnyObjectByType<NotesApp>(FindObjectsInactive.Include);
            Assert.IsNotNull(notes);
            Assert.GreaterOrEqual(notes.Store.Notes.Count, 1);

            var calc = Object.FindAnyObjectByType<CalculatorApp>(FindObjectsInactive.Include);
            Assert.IsNotNull(calc);
            calc.PressKey("(");
            calc.PressKey("8");
            calc.PressKey("+");
            calc.PressKey("4");
            calc.PressKey(")");
            calc.PressKey("×");
            calc.PressKey("5");
            calc.PressKey("=");

            var diag = Object.FindAnyObjectByType<DiagnosticsApp>(FindObjectsInactive.Include);
            Assert.IsNotNull(diag);

            var gallery = Object.FindAnyObjectByType<GalleryApp>(FindObjectsInactive.Include);
            Assert.IsNotNull(gallery);
            Assert.GreaterOrEqual(gallery.ImageCount, 4, "Gallery should populate bundled spatial showcase visuals.");

            var docs = Object.FindAnyObjectByType<DocumentReaderApp>(FindObjectsInactive.Include);
            Assert.IsNotNull(docs);
            Assert.GreaterOrEqual(docs.DocumentCount, 2, "Document reader should include bundled NEXORA documentation.");

            var whiteboard = Object.FindAnyObjectByType<WhiteboardApp>(FindObjectsInactive.Include);
            Assert.IsNotNull(whiteboard);
            Assert.IsNotNull(whiteboard.BoardTexture);
            Assert.IsTrue(whiteboard.IsTransparentCanvas);
            Assert.AreEqual(0f, whiteboard.BoardTexture.GetPixel(0, 0).a, 1e-4f, "Whiteboard corner should default to transparent alpha=0 for PNG export.");

            var modelViewer = Object.FindAnyObjectByType<ModelViewerApp>(FindObjectsInactive.Include);
            Assert.IsNotNull(modelViewer);

            // Verify animated startup overlay appears briefly and fades smoothly into cockpit
            var cam = env.MainCamera;
            Assert.IsNotNull(cam);
            Assert.IsTrue(controller.IsStartupOverlayActive, "Animated startup welcome card should appear on boot.");
            CaptureCameraToTempPng(cam, 1920, 1080, "Logs/UIReview/nexora-startup.png");
            yield return new WaitForSecondsRealtime(1.25f);
            Assert.IsFalse(controller.IsStartupOverlayActive, "Startup overlay should dismiss cleanly into workspace.");

            CaptureCameraToTempPng(cam, 1920, 1080, "Logs/UIReview/nexora-default.png");

            media.ToggleFilesDrawer();
            yield return new WaitForSecondsRealtime(0.25f);
            CaptureCameraToTempPng(cam, 1920, 1080, "Logs/UIReview/nexora-media-files.png");
            media.ToggleFilesDrawer();

            // Open Gallery & PDF Docs side-by-side and inspect layout
            controller.OpenOrToggleWindow("gallery");
            controller.OpenOrToggleWindow("docs");
            yield return new WaitForSecondsRealtime(0.55f);
            CaptureCameraToTempPng(cam, 1920, 1080, "Logs/UIReview/nexora-gallery-docs.png");
            controller.OpenOrToggleWindow("gallery");
            controller.OpenOrToggleWindow("docs");

            // Open Whiteboard + 3D Viewer, test Rainbow + Shape tools + free stroke + AR model spawn, and inspect
            controller.OpenOrToggleWindow("whiteboard");
            controller.OpenOrToggleWindow("models");
            whiteboard.SetBrushMode(WhiteboardApp.BrushMode.Rainbow);
            whiteboard.BeginStrokeUv(new Vector2(0.18f, 0.30f));
            whiteboard.MoveStrokeUv(new Vector2(0.82f, 0.72f));
            whiteboard.EndStrokeUv();
            whiteboard.CycleShapeTool(); // Line
            whiteboard.CycleShapeTool(); // Circle
            whiteboard.BeginStrokeUv(new Vector2(0.32f, 0.25f));
            whiteboard.MoveStrokeUv(new Vector2(0.68f, 0.78f));
            whiteboard.EndStrokeUv();
            whiteboard.CycleShapeTool(); // Rect
            whiteboard.CycleShapeTool(); // Back to Free
            whiteboard.SetBrushMode(WhiteboardApp.BrushMode.Pen);
            modelViewer.SelectModel(1);
            modelViewer.SpawnCurrentModelInRoom();
            yield return new WaitForSecondsRealtime(0.55f);
            CaptureCameraToTempPng(cam, 1920, 1080, "Logs/UIReview/nexora-board-3d.png");
            whiteboard.Undo();
            whiteboard.Undo();
            controller.OpenOrToggleWindow("whiteboard");
            controller.OpenOrToggleWindow("models");

            // Open Notes + Calc and verify classic tools cleanly
            controller.OpenOrToggleWindow("notes");
            controller.OpenOrToggleWindow("calc");
            yield return new WaitForSecondsRealtime(0.55f);
            CaptureCameraToTempPng(cam, 1920, 1080, "Logs/UIReview/nexora-apps-open.png");
            controller.OpenOrToggleWindow("notes");
            controller.OpenOrToggleWindow("calc");

            // Measure real PlayMode frame timing and memory allocation across 30 rendered frames
            var perfWatch = System.Diagnostics.Stopwatch.StartNew();
            for (int f = 0; f < 30; f++)
            {
                yield return null;
            }
            perfWatch.Stop();
            double avgFrameMs = perfWatch.Elapsed.TotalMilliseconds / 30.0;
            double approxFps = avgFrameMs > 0.0 ? 1000.0 / avgFrameMs : 0.0;
            double totalAllocMb = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() / (1024.0 * 1024.0);
            double gcHeapMb = System.GC.GetTotalMemory(false) / (1024.0 * 1024.0);
            string perfLine = $"[NEXORA Perf] 30-frame avg={avgFrameMs:F2} ms ({approxFps:F1} FPS), TotalAllocated={totalAllocMb:F1} MB, ManagedHeap={gcHeapMb:F1} MB";
            TestContext.Out.WriteLine(perfLine);
            Assert.Greater(avgFrameMs, 0.0);
            Assert.Greater(totalAllocMb, 0.0);

            // Exercise Clock & Calendar (with interactive Calendar tab open) + Settings side-by-side
            var clockApp = Object.FindAnyObjectByType<ClockApp>(FindObjectsInactive.Include);
            Assert.IsNotNull(clockApp);
            var settingsApp = Object.FindAnyObjectByType<SettingsApp>(FindObjectsInactive.Include);
            Assert.IsNotNull(settingsApp);
            controller.OpenOrToggleWindow("clock");
            clockApp.OpenCalendarTab();
            controller.OpenOrToggleWindow("settings");
            yield return new WaitForSecondsRealtime(0.55f);
            CaptureCameraToTempPng(cam, 1920, 1080, "Logs/UIReview/nexora-clock-settings.png");
            controller.OpenOrToggleWindow("clock");
            controller.OpenOrToggleWindow("settings");
            controller.OpenOrToggleWindow("notes");
            controller.OpenOrToggleWindow("calc");

            // Verify Cinema mode toggle scales Media center and minimizes side panels cleanly
            media.ToggleCinema();
            yield return new WaitForSecondsRealtime(0.25f);
            var mediaWin = System.Array.Find(windows, w => w.WindowId == "media");
            Assert.Greater(mediaWin.UserScale, 1.25f);
            media.ToggleCinema();
            yield return null;

            var notesWin = System.Array.Find(windows, w => w.WindowId == "notes");
            Assert.IsTrue(notesWin.IsOpen);
            notesWin.ApplySpatialScaleDelta(1.25f);
            Assert.Greater(notesWin.UserScale, 1.0f);

            controller.SetHudVisible(false);
            yield return null;
            controller.SetHudVisible(true);
            yield return null;

            notesWin.ToggleMaximize();
            Assert.IsTrue(notesWin.IsMaximized);
            notesWin.ToggleMaximize();
            notesWin.ToggleViewFollow();
            Assert.IsTrue(notesWin.IsViewFollowing);
            notesWin.ToggleViewFollow();
            env.OnAppResumed();

            // Exercise Spatial Browser, Voice Command execution, Model Wireframe, Gallery Slideshow, Whiteboard Redo, & Autonomous Assist
            var browser = Object.FindAnyObjectByType<SpatialBrowserApp>(FindObjectsInactive.Include);
            Assert.IsNotNull(browser);
            browser.Navigate("https://github.com/harishsuresh9551-stack/NEXORA-XR", launchExternal: false);
            Assert.AreEqual(1, browser.History.Count);
            controller.OpenOrToggleWindow("browser");
            yield return new WaitForSecondsRealtime(0.45f);
            CaptureCameraToTempPng(cam, 1920, 1080, "Logs/UIReview/nexora-browser-apps.png");
            controller.OpenOrToggleWindow("browser");

            var voice = Object.FindAnyObjectByType<NexoraVoiceCommandController>(FindObjectsInactive.Include);
            Assert.IsNotNull(voice);
            Assert.IsTrue(voice.ExecuteVoicePhrase("open calc"));
            Assert.IsTrue(voice.ExecuteVoicePhrase("recenter workspace"));

            var autoAgent = Object.FindAnyObjectByType<NexoraAutonomousAgent>(FindObjectsInactive.Include);
            Assert.IsNotNull(autoAgent);
            autoAgent.ResolveOpenWindowOverlaps();

            modelViewer.ToggleWireframe();
            gallery.ToggleSlideshow();
            gallery.RotateImage90();
            whiteboard.Redo();

            // Exercise Smart Grid arrangement, app cycling, simulated MediaPipe hand tracking, and Experimental SBS VR mode
            int arrangedCount = controller.ArrangeSmartGrid();
            Assert.GreaterOrEqual(arrangedCount, 3);
            controller.CycleActiveApplication(1);
            yield return null;

            var tracker = Object.FindAnyObjectByType<MediaPipeAndroidHandTracker>(FindObjectsInactive.Include);
            var handRouter = Object.FindAnyObjectByType<SpatialHandGestureRouter>(FindObjectsInactive.Include);
            Assert.IsNotNull(tracker);
            Assert.IsNotNull(handRouter);
            var simFrame = new DualHandFrameData { TimestampSeconds = Time.unscaledTimeAsDouble, InferenceLatencyMs = 11.4f, ActiveCount = 1 };
            simFrame.Hands[0].IsTracked = true;
            simFrame.Hands[0].Chirality = HandChirality.Right;
            simFrame.Hands[0].Confidence = 0.96f;
            for (int lm = 0; lm < SingleHandLandmarks.LandmarkCount; lm++) simFrame.Hands[0].NormalizedLandmarks[lm] = new Vector3(0.5f, 0.5f, 0f);
            simFrame.Hands[0].NormalizedLandmarks[4] = new Vector3(0.45f, 0.52f, 0f);
            simFrame.Hands[0].NormalizedLandmarks[8] = new Vector3(0.54f, 0.44f, 0f);
            tracker.InjectSimulatedFrame(simFrame);
            yield return null;
            Assert.IsTrue(handRouter.IsHandTrackingActive);
            Assert.AreEqual(1, handRouter.DetectedHandCount);
            tracker.ClearSimulation();
            yield return null;

            var vr = Object.FindAnyObjectByType<ExperimentalImmersiveVrController>(FindObjectsInactive.Include);
            Assert.IsNotNull(vr);
            vr.SetVrActive(true);
            vr.SetIpdMillimeters(65f);
            vr.SetDistortionK1(0.26f);
            vr.CycleDomeMode();
            yield return null;
            Assert.IsTrue(vr.IsVrActive);
            Assert.IsFalse(cam.enabled, "Monocular AR camera must disable inside Experimental Stereoscopic VR Mode.");
            vr.SetVrActive(false);
            yield return null;
            Assert.IsTrue(cam.enabled, "AR camera must re-enable when exiting VR back to handheld AR.");

            controller.ResetSpatialWorkspace();
            yield return null;
            Assert.IsFalse(notesWin.IsOpen, "Reset should restore Notes to default docked state.");

            _ = Regex.Escape(""); // keeps System.Text.RegularExpressions referenced cleanly if extended
        }

        [UnityTest]
        public IEnumerator HeadsetScene_InitializesStereoPassthroughGyroAndWorldCursorCleanly()
        {
            ExpectIetSignInWarningOnce();

            int prevMode = PlayerPrefs.GetInt(NexoraTheme.PrefPrimaryOperatingMode, (int)NexoraOperatingMode.HeadsetMixedReality);
            PlayerPrefs.SetInt(NexoraTheme.PrefPrimaryOperatingMode, (int)NexoraOperatingMode.HeadsetMixedReality);
            PlayerPrefs.Save();

            try
            {
                yield return SceneManager.LoadSceneAsync("Assets/Scenes/NEXORA_XR_Headset.unity", LoadSceneMode.Single);
                yield return null;
                yield return null;

                var env = Object.FindAnyObjectByType<NexoraAREnvironment>();
                Assert.IsNotNull(env);
                Assert.AreEqual(NexoraOperatingMode.HeadsetMixedReality, env.ActiveOperatingMode);
                Assert.IsFalse(env.MainCamera.enabled, "Monocular camera must remain disabled in Headset Mixed Reality.");

                var vr = Object.FindAnyObjectByType<ExperimentalImmersiveVrController>();
                Assert.IsNotNull(vr);
                Assert.IsTrue(vr.IsVrActive, "Headset MR must activate stereo SBS rendering at boot.");
                Assert.IsNotNull(vr.CenterRayCamera);
                Assert.IsNotNull(vr.HeadPivotTransform);

                var rigRoot = GameObject.Find("NexoraHeadsetStereoRig");
                Assert.IsNotNull(rigRoot);
                var leftCam = GameObject.Find("VrLeftEyeCamera")?.GetComponent<Camera>();
                var rightCam = GameObject.Find("VrRightEyeCamera")?.GetComponent<Camera>();
                Assert.IsNotNull(leftCam);
                Assert.IsNotNull(rightCam);
                Assert.IsTrue(leftCam.enabled && rightCam.enabled);
                Assert.IsNotNull(leftCam.targetTexture);
                Assert.IsNotNull(rightCam.targetTexture);
                Assert.AreNotSame(leftCam.targetTexture, rightCam.targetTexture);

                var tracker = Object.FindAnyObjectByType<MediaPipeAndroidHandTracker>(FindObjectsInactive.Include);
                var handRouter = Object.FindAnyObjectByType<SpatialHandGestureRouter>(FindObjectsInactive.Include);
                var handVis = Object.FindAnyObjectByType<HeadsetVirtualHandVisualizer>(FindObjectsInactive.Include);
                Assert.IsNotNull(tracker);
                Assert.IsNotNull(handRouter);
                Assert.IsNotNull(handVis);

                var simFrame = new DualHandFrameData { TimestampSeconds = Time.unscaledTimeAsDouble, InferenceLatencyMs = 10.5f, ActiveCount = 1 };
                simFrame.Hands[0].IsTracked = true;
                simFrame.Hands[0].Chirality = HandChirality.Right;
                simFrame.Hands[0].Confidence = 0.96f;
                for (int lm = 0; lm < SingleHandLandmarks.LandmarkCount; lm++) simFrame.Hands[0].NormalizedLandmarks[lm] = new Vector3(0.5f, 0.5f, 0f);
                simFrame.Hands[0].NormalizedLandmarks[4] = new Vector3(0.42f, 0.54f, 0f);
                simFrame.Hands[0].NormalizedLandmarks[8] = new Vector3(0.50f, 0.42f, 0f);
                tracker.InjectSimulatedFrame(simFrame);

                yield return new WaitForSecondsRealtime(1.30f); // let startup card dismiss cleanly into workspace

                Assert.IsTrue(handVis.IsWorldCursorVisible, "3D WorldSpace stereo hand cursor must render while hand is tracked in Headset MR.");

                // Render both left & right eye textures and composite side-by-side SBS frame for visual inspection
                CaptureStereoEyesSideBySide(leftCam, rightCam, 1920, 1080, "Logs/UIReview/nexora-headset-sbs.png");

                // Exercise Milestone 6 & 7: Spatial Browser (multi-tab), YouTube, Virtual Keyboard, & Virtual Cinema
                var controller = Object.FindAnyObjectByType<NexoraWorkspaceController>();
                Assert.IsNotNull(controller);
                var browser = Object.FindAnyObjectByType<SpatialBrowserApp>(FindObjectsInactive.Include);
                var yt = Object.FindAnyObjectByType<YouTubeApp>(FindObjectsInactive.Include);
                var kb = Object.FindAnyObjectByType<SpatialVirtualKeyboard>(FindObjectsInactive.Include);
                var media = Object.FindAnyObjectByType<MediaPlayerApp>(FindObjectsInactive.Include);
                Assert.IsNotNull(browser);
                Assert.IsNotNull(yt);
                Assert.IsNotNull(kb);
                Assert.IsNotNull(media);

                controller.OpenOrToggleWindow("browser");
                browser.AddTab("https://www.wikipedia.org", "Wiki", selectNow: true);
                Assert.AreEqual(2, browser.TabCount);
                controller.OpenOrToggleWindow("youtube");
                yt.SearchYouTube("spatial computing");
                Assert.IsTrue(yt.CurrentUrl.Contains("search_query=spatial"));
                controller.OpenOrToggleWindow("keyboard");
                kb.TypeKey("v");
                kb.TypeKey("r");
                media.ToggleCurveGeometry();
                Assert.IsFalse(media.IsCurvedGeometry);
                media.ToggleCurveGeometry();
                Assert.IsTrue(media.IsCurvedGeometry);

                yield return new WaitForSecondsRealtime(0.45f);
                CaptureStereoEyesSideBySide(leftCam, rightCam, 1920, 1080, "Logs/UIReview/nexora-headset-m6.png");

                controller.OpenOrToggleWindow("keyboard");
                controller.OpenOrToggleWindow("youtube");
                controller.OpenOrToggleWindow("browser");

                vr.CycleViewerProfile();
                vr.RecenterHeadOrientation();
                controller.ToggleDockVisibility();
                yield return null;
                controller.ToggleDockVisibility();
                tracker.ClearSimulation();
                yield return null;
            }
            finally
            {
                PlayerPrefs.SetInt(NexoraTheme.PrefPrimaryOperatingMode, prevMode);
                PlayerPrefs.Save();
            }
        }

        private static void CaptureStereoEyesSideBySide(Camera leftCam, Camera rightCam, int totalWidth, int totalHeight, string relativePath)
        {
            leftCam.Render();
            rightCam.Render();

            string fullPath = System.IO.Path.Combine(System.IO.Directory.GetCurrentDirectory(), relativePath);
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(fullPath)!);

            int halfW = totalWidth / 2;
            var sbsRt = new RenderTexture(totalWidth, totalHeight, 0, RenderTextureFormat.ARGB32);
            var prevActive = RenderTexture.active;

            Shader distShader = Resources.Load<Shader>("Nexora/NexoraVrLensDistortion");
            Material lensMat = distShader != null ? new Material(distShader) : null;
            if (lensMat != null)
            {
                lensMat.SetFloat("_K1", NexoraTheme.DefaultVrDistortionK1);
                lensMat.SetFloat("_K2", NexoraTheme.DefaultVrDistortionK2);
                lensMat.SetFloat("_Zoom", NexoraTheme.DefaultVrZoom);
            }

            RenderTexture.active = sbsRt;
            GL.Clear(true, true, Color.black);
            GL.PushMatrix();
            GL.LoadPixelMatrix(0, totalWidth, totalHeight, 0);

            if (lensMat != null)
            {
                Graphics.DrawTexture(new Rect(0, 0, halfW, totalHeight), leftCam.targetTexture, lensMat);
                Graphics.DrawTexture(new Rect(halfW, 0, halfW, totalHeight), rightCam.targetTexture, lensMat);
            }
            else
            {
                Graphics.DrawTexture(new Rect(0, 0, halfW, totalHeight), leftCam.targetTexture);
                Graphics.DrawTexture(new Rect(halfW, 0, halfW, totalHeight), rightCam.targetTexture);
            }
            GL.PopMatrix();

            var tex = new Texture2D(totalWidth, totalHeight, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, totalWidth, totalHeight), 0, 0);
            tex.Apply();

            byte[] png = ImageConversion.EncodeToPNG(tex);
            System.IO.File.WriteAllBytes(fullPath, png);

            RenderTexture.active = prevActive;
            Object.Destroy(tex);
            if (lensMat != null) Object.Destroy(lensMat);
            sbsRt.Release();
            Object.Destroy(sbsRt);

            Assert.Greater(png.Length, 4096, $"Expected valid SBS rendered frame at {fullPath}");
        }

        private static void CaptureCameraToTempPng(Camera cam, int width, int height, string relativePath)
        {
            string fullPath = System.IO.Path.Combine(System.IO.Directory.GetCurrentDirectory(), relativePath);
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(fullPath)!);

            var rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
            var prevTarget = cam.targetTexture;
            var prevActive = RenderTexture.active;

            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;

            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            tex.Apply();

            byte[] png = ImageConversion.EncodeToPNG(tex);
            System.IO.File.WriteAllBytes(fullPath, png);

            cam.targetTexture = prevTarget;
            RenderTexture.active = prevActive;
            Object.Destroy(tex);
            rt.Release();
            Object.Destroy(rt);

            Assert.Greater(png.Length, 4096, $"Expected valid rendered screenshot at {fullPath}");
        }
    }
}
