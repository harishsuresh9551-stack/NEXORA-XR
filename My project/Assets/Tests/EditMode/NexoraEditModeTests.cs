using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEditor.XR.Management.Metadata;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR.ARCore;
using UnityEngine.XR.ARFoundation;
using Nexora.Apps;
using Nexora.Core;
using Nexora.Input;
using Nexora.Spatial;
using Nexora.UI;
using Nexora.XR;
using Object = UnityEngine.Object;

namespace Nexora.Tests
{
    public sealed class NexoraEditModeTests
    {
        [Test]
        public void CalculatorEvaluator_EvaluatesExpressionsAndGuardsZeroDivision()
        {
            Assert.IsTrue(CalculatorEvaluator.TryEvaluate("12+34×2", out double r1));
            Assert.AreEqual(80.0, r1, 1e-6);

            Assert.IsTrue(CalculatorEvaluator.TryEvaluate("9÷4", out double r2));
            Assert.AreEqual(2.25, r2, 1e-6);

            Assert.IsTrue(CalculatorEvaluator.TryEvaluate("-5+12.5", out double r3));
            Assert.AreEqual(7.5, r3, 1e-6);

            Assert.IsTrue(CalculatorEvaluator.TryEvaluate("(2+3)×4", out double r4));
            Assert.AreEqual(20.0, r4, 1e-6);

            Assert.IsTrue(CalculatorEvaluator.TryEvaluate("sqrt(81)+5", out double r5));
            Assert.AreEqual(14.0, r5, 1e-6);

            Assert.IsFalse(CalculatorEvaluator.TryEvaluate("10÷0", out _));
            Assert.IsFalse(CalculatorEvaluator.TryEvaluate("sqrt(-4)", out _));
            Assert.AreEqual("42", CalculatorEvaluator.FormatResult(42.0));
        }

        [Test]
        public void NotesStore_CrudAndJsonRoundTripPreserveContent()
        {
            var store = new NotesStore();
            store.AddNote("  AR Spatial Test ", "Anchor notes cleanly");
            Assert.AreEqual(1, store.Notes.Count);
            Assert.AreEqual("AR Spatial Test", store.Notes[0].title);

            store.UpdateNote(0, "Updated Title", "Pinch to zoom body");
            string json = store.ToJson();

            var restored = new NotesStore();
            restored.LoadFromJson(json);
            Assert.AreEqual(1, restored.Notes.Count);
            Assert.AreEqual("Updated Title", restored.Notes[0].title);
            Assert.AreEqual("Pinch to zoom body", restored.Notes[0].body);

            Assert.IsTrue(restored.RemoveNoteAt(0));
            Assert.AreEqual(0, restored.Notes.Count);
        }

        [Test]
        public void SpatialWindow_ClampsPinchScaleAndAnimatesStates()
        {
            var go = new GameObject("TestWindow", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup));
            var win = go.AddComponent<SpatialWindow>();
            win.InitializeWindow("test", "Test", true, true, new Vector2(400, 300), 0.001f, Vector3.zero, Quaternion.identity, null, null, null, null);

            win.ApplySpatialScaleDelta(5.0f);
            Assert.LessOrEqual(win.UserScale, 1.85f);

            win.ApplySpatialScaleDelta(0.05f);
            Assert.GreaterOrEqual(win.UserScale, 0.55f);

            win.MinimizeWindow();
            Assert.AreEqual(SpatialWindowState.Minimized, win.State);
            Assert.IsFalse(win.IsOpen);

            win.OpenWindow();
            Assert.AreEqual(SpatialWindowState.Open, win.State);
            Assert.IsTrue(win.IsOpen);

            win.CloseWindow();
            Assert.AreEqual(SpatialWindowState.Closed, win.State);

            Object.DestroyImmediate(go);
        }

        [Test]
        public void ProjectAndUrpConfiguration_MatchAndroidArCoreRequirements()
        {
            Assert.IsTrue(
                XRPackageMetadataStore.IsLoaderAssigned(typeof(ARCoreLoader).FullName, BuildTargetGroup.Android),
                "ARCoreLoader must be assigned in Android XR Plug-in Management.");

            var mobileRenderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>("Assets/SourceFiles/Settings/Mobile_Renderer.asset");
            Assert.IsNotNull(mobileRenderer);
            Assert.IsTrue(mobileRenderer.rendererFeatures.Any(f => f is ARBackgroundRendererFeature), "Mobile_Renderer must contain ARBackgroundRendererFeature.");
            Assert.IsFalse(PlayerSettings.allowedAutorotateToPortrait, "Landscape fullscreen mode must disable portrait autorotation.");
            Assert.AreEqual(AndroidSdkVersions.AndroidApiLevel26, PlayerSettings.Android.minSdkVersion);
            Assert.AreEqual("com.harish.nexoraxr", PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android));
        }

        [Test]
        public void WorkspaceScene_HasValidArHierarchyAndNoMissingComponents()
        {
            var scene = EditorSceneManager.OpenScene("Assets/Scenes/NEXORA_XR_Workspace.unity", OpenSceneMode.Single);
            Assert.IsTrue(scene.IsValid());

            Assert.IsNotNull(Object.FindAnyObjectByType<ARSession>(), "ARSession required.");
            Assert.IsNotNull(Object.FindAnyObjectByType<XROrigin>(), "XROrigin required.");
            Assert.IsNotNull(Object.FindAnyObjectByType<ARCameraManager>(), "ARCameraManager required.");
            Assert.IsNotNull(Object.FindAnyObjectByType<ARCameraBackground>(), "ARCameraBackground required.");
            Assert.IsNotNull(Object.FindAnyObjectByType<AROcclusionManager>(), "AROcclusionManager required.");
            Assert.IsNotNull(Object.FindAnyObjectByType<ARPlaneManager>(), "ARPlaneManager required.");
            Assert.IsNotNull(Object.FindAnyObjectByType<ARAnchorManager>(), "ARAnchorManager required.");
            Assert.IsNotNull(Object.FindAnyObjectByType<NexoraWorkspaceController>(), "NexoraWorkspaceController required.");

            var eventSystem = Object.FindAnyObjectByType<EventSystem>();
            Assert.IsNotNull(eventSystem);
            Assert.IsNotNull(eventSystem.GetComponent<InputSystemUIInputModule>(), "EventSystem must use InputSystemUIInputModule.");
            Assert.IsNotNull(Object.FindAnyObjectByType<SpatialHandGestureRouter>(), "SpatialHandGestureRouter required.");
            Assert.IsNotNull(Object.FindAnyObjectByType<ArCameraCpuFrameProvider>(), "ArCameraCpuFrameProvider required.");
            Assert.IsNotNull(Object.FindAnyObjectByType<MediaPipeAndroidHandTracker>(), "MediaPipeAndroidHandTracker required.");
            Assert.IsNotNull(Object.FindAnyObjectByType<ExperimentalImmersiveVrController>(), "ExperimentalImmersiveVrController required.");
        }

        [Test]
        public void GestureFilterPipeline_NormalizedPinchHysteresisAndGlitchFilter()
        {
            var pipeline = new GestureFilterPipeline(pinchCloseRatio: 0.28f, pinchReleaseRatio: 0.41f, minHoldSeconds: 0.04f);

            HandFrameData MakeFrame(double t, float tipGapMeters, float confidence = 0.92f) => new HandFrameData
            {
                HasHand = true,
                Chirality = HandChirality.Right,
                Confidence = confidence,
                TimestampSeconds = t,
                WristWorld = new Vector3(0f, 0f, 0f),
                MiddleKnuckleWorld = new Vector3(0f, 0.10f, 0f),
                IndexKnuckleWorld = new Vector3(-0.04f, 0.09f, 0f),
                PinkyKnuckleWorld = new Vector3(0.06f, 0.08f, 0f),
                IndexTipWorld = new Vector3(-0.04f, 0.16f, 0f),
                ThumbTipWorld = new Vector3(-0.04f + tipGapMeters, 0.16f, 0f)
            };

            // Open hand
            var open = pipeline.Step(MakeFrame(0.00, 0.07f));
            Assert.IsTrue(open.HasHand);
            Assert.IsFalse(open.IsPinching);

            // Brief single-frame glitch below close threshold (<40ms) should NOT confirm pinch
            var glitch = pipeline.Step(MakeFrame(0.02, 0.02f));
            Assert.IsFalse(glitch.PinchDown);
            Assert.IsFalse(glitch.IsPinching);

            // Sustained pinch past 40ms dwell confirms PinchDown
            var held = pipeline.Step(MakeFrame(0.08, 0.02f));
            Assert.IsTrue(held.PinchDown);
            Assert.IsTrue(held.IsPinching);

            // Inside hysteresis deadband (ratio ~0.34, between 0.28 and 0.41) remains pinching
            var deadband = pipeline.Step(MakeFrame(0.11, 0.034f));
            Assert.IsTrue(deadband.IsPinching);
            Assert.IsFalse(deadband.PinchUp);

            // Released above 0.41 emits PinchUp cleanly
            var released = pipeline.Step(MakeFrame(0.14, 0.055f));
            Assert.IsTrue(released.PinchUp);
            Assert.IsFalse(released.IsPinching);
        }

        [Test]
        public void CalendarStore_PersistsEventsPerDayAndClearsCleanly()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "NexoraCalTest_" + Guid.NewGuid().ToString("N"));
            try
            {
                var store = new CalendarStore(tempDir);
                Assert.GreaterOrEqual(store.Events.Count, 1);

                store.AddEvent("2026-12-25", "NEXORA XR Alpha Review");
                Assert.IsTrue(store.HasEventsOnDay("2026-12-25"));

                var reloaded = new CalendarStore(tempDir);
                var list = reloaded.GetForDay("2026-12-25");
                Assert.AreEqual(1, list.Count);
                Assert.AreEqual("NEXORA XR Alpha Review", list[0].title);

                reloaded.ClearDay("2026-12-25");
                Assert.IsFalse(reloaded.HasEventsOnDay("2026-12-25"));
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        [Test]
        public void DualHandGestureEvaluator_RecognizesDualPinchScaleRotationPalmFistAndSwipe()
        {
            var eval = new DualHandGestureEvaluator();
            eval.SetCalibration(0.30f, 1.1f);

            static void FillHand(SingleHandLandmarks h, bool tracked, Vector2 center, bool pinching, bool extended, bool fist)
            {
                h.IsTracked = tracked;
                h.Confidence = 0.95f;
                h.Chirality = HandChirality.Right;
                h.NormalizedLandmarks[0] = new Vector3(center.x, center.y + 0.14f, 0f);
                h.NormalizedLandmarks[5] = new Vector3(center.x - 0.04f, center.y, 0f);
                h.NormalizedLandmarks[9] = new Vector3(center.x, center.y, 0f);
                h.NormalizedLandmarks[17] = new Vector3(center.x + 0.05f, center.y + 0.01f, 0f);

                float fingerScale = extended ? 0.28f : 0.14f;
                int[] mcp = { 5, 9, 13, 17 };
                int[] pip = { 6, 10, 14, 18 };
                int[] tip = { 8, 12, 16, 20 };
                for (int i = 0; i < 4; i++)
                {
                    Vector2 basePt = new Vector2(center.x + (i - 1.5f) * 0.025f, center.y);
                    h.NormalizedLandmarks[mcp[i]] = basePt;
                    if (fist)
                    {
                        h.NormalizedLandmarks[pip[i]] = basePt + Vector2.up * 0.04f;
                        h.NormalizedLandmarks[tip[i]] = basePt + Vector2.up * 0.07f;
                    }
                    else
                    {
                        h.NormalizedLandmarks[pip[i]] = basePt + Vector2.down * (fingerScale * 0.55f);
                        h.NormalizedLandmarks[tip[i]] = basePt + Vector2.down * fingerScale;
                    }
                }
                h.NormalizedLandmarks[4] = h.NormalizedLandmarks[8] + (pinching ? new Vector3(0.01f, 0f, 0f) : new Vector3(-0.08f, 0.05f, 0f));
            }

            var f = new DualHandFrameData { TimestampSeconds = 0.00, ActiveCount = 2 };
            FillHand(f.Hands[0], true, new Vector2(0.35f, 0.50f), true, false, false);
            FillHand(f.Hands[1], true, new Vector2(0.65f, 0.50f), true, false, false);
            eval.Evaluate(f);

            f.TimestampSeconds = 0.06;
            eval.Evaluate(f);

            // Expand gap and tilt second hand -> scales up & rotates
            f.TimestampSeconds = 0.12;
            FillHand(f.Hands[0], true, new Vector2(0.30f, 0.50f), true, false, false);
            FillHand(f.Hands[1], true, new Vector2(0.75f, 0.42f), true, false, false);
            var dualOut = eval.Evaluate(f);
            Assert.IsTrue(dualOut.DualPinching);
            Assert.Greater(dualOut.DualScaleRatioDelta, 1.02f);

            // Open palm hold >= 0.45s
            var eval2 = new DualHandGestureEvaluator();
            f = new DualHandFrameData { TimestampSeconds = 1.0, ActiveCount = 1 };
            FillHand(f.Hands[0], true, new Vector2(0.5f, 0.5f), false, true, false);
            f.Hands[1].IsTracked = false;
            eval2.Evaluate(f);
            f.TimestampSeconds = 1.55;
            var palmOut = eval2.Evaluate(f);
            Assert.IsTrue(palmOut.OpenPalmTriggered);

            // Closed fist hold >= 0.55s
            var eval3 = new DualHandGestureEvaluator();
            f.TimestampSeconds = 2.0;
            FillHand(f.Hands[0], true, new Vector2(0.5f, 0.5f), false, false, true);
            eval3.Evaluate(f);
            f.TimestampSeconds = 2.65;
            var fistOut = eval3.Evaluate(f);
            Assert.IsTrue(fistOut.ClosedFistTriggered);

            // Fast horizontal swipe right
            var eval4 = new DualHandGestureEvaluator();
            f.TimestampSeconds = 3.00;
            FillHand(f.Hands[0], true, new Vector2(0.30f, 0.5f), false, true, false);
            eval4.Evaluate(f);
            f.TimestampSeconds = 3.12;
            FillHand(f.Hands[0], true, new Vector2(0.56f, 0.5f), false, true, false);
            var swipeOut = eval4.Evaluate(f);
            Assert.AreEqual(1, swipeOut.SwipeDirection);

            // Vertical swipe up -> Scroll
            var eval5 = new DualHandGestureEvaluator();
            f.TimestampSeconds = 4.00;
            FillHand(f.Hands[0], true, new Vector2(0.5f, 0.65f), false, true, false);
            eval5.Evaluate(f);
            f.TimestampSeconds = 4.12;
            FillHand(f.Hands[0], true, new Vector2(0.5f, 0.42f), false, true, false);
            var vSwipe = eval5.Evaluate(f);
            Assert.AreEqual(1, vSwipe.VerticalSwipeDirection);

            // Deliberate Double Pinch -> Secondary Action
            var eval6 = new DualHandGestureEvaluator();
            f.TimestampSeconds = 5.00; FillHand(f.Hands[0], true, new Vector2(0.5f, 0.5f), true, false, false); eval6.Evaluate(f);
            f.TimestampSeconds = 5.06; eval6.Evaluate(f);
            f.TimestampSeconds = 5.12; FillHand(f.Hands[0], true, new Vector2(0.5f, 0.5f), false, true, false); eval6.Evaluate(f);
            f.TimestampSeconds = 5.20; FillHand(f.Hands[0], true, new Vector2(0.5f, 0.5f), true, false, false); eval6.Evaluate(f);
            f.TimestampSeconds = 5.26; var dp = eval6.Evaluate(f);
            Assert.IsTrue(dp.DoublePinchTriggered, "Deliberate double pinch should fire secondary action.");
        }

        [Test]
        public void SimpleObjParser_ParsesAndNormalizesLocalMeshGeometry()
        {
            const string cubeSnippet =
                "v -1 -1 -1\nv 1 -1 -1\nv 1 1 -1\nv -1 1 -1\n" +
                "v -1 -1 1\nv 1 -1 1\nv 1 1 1\nv -1 1 1\n" +
                "f 1 2 3 4\nf 5 6 7 8\n";
            Mesh m = SimpleObjParser.ParseObjToMesh(cubeSnippet, "TestCube");
            Assert.IsNotNull(m);
            Assert.AreEqual(8, m.vertexCount);
            Assert.GreaterOrEqual(m.triangles.Length, 12);
            Assert.LessOrEqual(m.bounds.size.magnitude, 2.0f);
            Object.DestroyImmediate(m);
        }

        [Test]
        public void VoiceCommandController_DispatchesNormalizedCommands()
        {
            var go = new GameObject("VoiceTest");
            try
            {
                var voice = go.AddComponent<NexoraVoiceCommandController>();
                string executed = null;
                voice.Initialize(cmd => { executed = cmd; return true; });
                Assert.IsTrue(voice.ExecuteVoicePhrase("Open Whiteboard"));
                Assert.AreEqual("open_whiteboard", executed);
                Assert.IsTrue(voice.ExecuteVoicePhrase("Increase screen size"));
                Assert.AreEqual("increase_screen", executed);
                Assert.IsTrue(voice.ExecuteVoicePhrase("Hide interface"));
                Assert.AreEqual("hide_hud", executed);
                Assert.IsFalse(voice.ExecuteVoicePhrase("unmatched gibberish xyz"));
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void WorkspaceLayoutStore_SavesRestoresAndSmartArrangesOpenWindows()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "NexoraLayoutTest_" + Guid.NewGuid().ToString("N"));
            var objects = new System.Collections.Generic.List<GameObject>();
            var dict = new System.Collections.Generic.Dictionary<string, SpatialWindow>();
            try
            {
                string[] ids = { "media", "notes", "calc" };
                for (int i = 0; i < ids.Length; i++)
                {
                    var go = new GameObject("W_" + ids[i], typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup));
                    objects.Add(go);
                    var w = go.AddComponent<SpatialWindow>();
                    w.InitializeWindow(ids[i], ids[i], true, true, new Vector2(500, 400), 0.001f, new Vector3(i * 0.25f, 0.05f, 0f), Quaternion.identity, null, null, null, null);
                    w.ApplySpatialScaleDelta(1.1f);
                    dict[ids[i]] = w;
                }

                WorkspaceLayoutStore.SaveLayout(dict.Values, tempDir);
                dict["media"].ResetTransformToDefault();
                Assert.AreEqual(1.0f, dict["media"].UserScale, 1e-4f);

                Assert.IsTrue(WorkspaceLayoutStore.TryLoadAndApply(dict, tempDir));
                Assert.AreEqual(1.1f, dict["media"].UserScale, 1e-2f);

                int arranged = WorkspaceLayoutStore.ApplySmartGridArrangement(dict.Values);
                Assert.AreEqual(3, arranged);
            }
            finally
            {
                foreach (var g in objects) if (g != null) Object.DestroyImmediate(g);
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        [Test]
        public void SpatialWindow_SupportsMaximizeAndViewFollowToggle()
        {
            var go = new GameObject("WindowFeatureTest", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup));
            try
            {
                var w = go.AddComponent<SpatialWindow>();
                w.InitializeWindow("test", "Test", true, true, new Vector2(600, 460), 0.001f, Vector3.zero, Quaternion.identity, null, null, null, null);
                Assert.IsFalse(w.IsMaximized);
                Assert.IsFalse(w.IsViewFollowing);

                w.ToggleMaximize();
                Assert.IsTrue(w.IsMaximized);
                Assert.GreaterOrEqual(w.UserScale, 1.35f);

                w.ToggleMaximize();
                Assert.IsFalse(w.IsMaximized);
                Assert.AreEqual(1.0f, w.UserScale, 1e-4f);

                w.ToggleViewFollow();
                Assert.IsTrue(w.IsViewFollowing);

                w.ResetTransformToDefault();
                Assert.IsFalse(w.IsViewFollowing);
                Assert.IsFalse(w.IsMaximized);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void DualHandGestureEvaluator_RecognizesTwoFingerScrollThumbsUpAndAspectMapping()
        {
            var eval = new DualHandGestureEvaluator();
            eval.SetCalibration(0.28f, 1.0f);
            eval.ConfigureCameraMapping(4f / 3f, 20f / 9f, autoCalibrate: false);

            static SingleHandLandmarks MakeNeutralHand(Vector2 center)
            {
                var h = new SingleHandLandmarks { IsTracked = true, Confidence = 0.95f, Chirality = HandChirality.Right };
                h.NormalizedLandmarks[0] = new Vector3(center.x, center.y + 0.14f, 0f);
                int[] mcp = { 5, 9, 13, 17 };
                int[] pip = { 6, 10, 14, 18 };
                int[] tip = { 8, 12, 16, 20 };
                for (int i = 0; i < 4; i++)
                {
                    Vector2 basePt = new Vector2(center.x + (i - 1.5f) * 0.025f, center.y);
                    h.NormalizedLandmarks[mcp[i]] = basePt;
                    h.NormalizedLandmarks[pip[i]] = basePt + Vector2.down * 0.12f;
                    h.NormalizedLandmarks[tip[i]] = basePt + Vector2.down * 0.24f;
                }
                h.NormalizedLandmarks[4] = new Vector3(center.x - 0.11f, center.y + 0.05f, 0f);
                return h;
            }

            // 1. Two-finger scroll (Index+Middle extended, Ring+Pinky curled)
            var hScroll = MakeNeutralHand(new Vector2(0.5f, 0.55f));
            hScroll.NormalizedLandmarks[14] = hScroll.NormalizedLandmarks[13] + Vector3.up * 0.05f;
            hScroll.NormalizedLandmarks[16] = hScroll.NormalizedLandmarks[13] + Vector3.up * 0.08f;
            hScroll.NormalizedLandmarks[18] = hScroll.NormalizedLandmarks[17] + Vector3.up * 0.05f;
            hScroll.NormalizedLandmarks[20] = hScroll.NormalizedLandmarks[17] + Vector3.up * 0.08f;

            var f = new DualHandFrameData { TimestampSeconds = 0.0, ActiveCount = 1 };
            f.Hands[0].CopyFrom(hScroll);
            var s0 = eval.Evaluate(f);
            Assert.IsTrue(s0.ScrollActive);

            // Move two fingers upward (smaller image Y) -> positive ScrollDelta.y
            hScroll.NormalizedLandmarks[8] += Vector3.down * 0.06f;
            hScroll.NormalizedLandmarks[12] += Vector3.down * 0.06f;
            f.TimestampSeconds = 0.08;
            f.Hands[0].CopyFrom(hScroll);
            var s1 = eval.Evaluate(f);
            Assert.IsTrue(s1.ScrollActive);
            Assert.Greater(s1.ScrollDelta.y, 0.01f);

            // 2. Thumbs-up hold >= 0.45s -> Media play/pause trigger
            var evalThumb = new DualHandGestureEvaluator();
            var hThumb = MakeNeutralHand(new Vector2(0.5f, 0.5f));
            int[] mcp2 = { 5, 9, 13, 17 };
            int[] pip2 = { 6, 10, 14, 18 };
            int[] tip2 = { 8, 12, 16, 20 };
            for (int i = 0; i < 4; i++)
            {
                hThumb.NormalizedLandmarks[pip2[i]] = hThumb.NormalizedLandmarks[mcp2[i]] + Vector3.up * 0.04f;
                hThumb.NormalizedLandmarks[tip2[i]] = hThumb.NormalizedLandmarks[mcp2[i]] + Vector3.up * 0.07f;
            }
            // Thumb clearly up above IndexMCP
            hThumb.NormalizedLandmarks[4] = hThumb.NormalizedLandmarks[5] + new Vector3(-0.04f, -0.14f, 0f);

            var fThumb = new DualHandFrameData { TimestampSeconds = 1.0, ActiveCount = 1 };
            fThumb.Hands[0].CopyFrom(hThumb);
            Assert.IsFalse(evalThumb.Evaluate(fThumb).ThumbsUpTriggered);
            fThumb.TimestampSeconds = 1.55;
            var thumbOut = evalThumb.Evaluate(fThumb);
            Assert.IsTrue(thumbOut.ThumbsUpTriggered);
            Assert.AreEqual(RecognizedHandPose.ThumbsUp, thumbOut.ActivePose);

            // 3. Aspect remap stretches vertical range for 20:9 vs 4:3 camera crop
            var evalMap = new DualHandGestureEvaluator();
            evalMap.SetCalibration(0.28f, 1.0f);
            evalMap.ConfigureCameraMapping(4f / 3f, 20f / 9f, autoCalibrate: false);
            var hEdge = MakeNeutralHand(new Vector2(0.5f, 0.5f));
            hEdge.NormalizedLandmarks[8] = new Vector3(0.5f, 0.20f, 0f); // near top visible crop edge
            var fEdge = new DualHandFrameData { TimestampSeconds = 0.0, ActiveCount = 1 };
            fEdge.Hands[0].CopyFrom(hEdge);
            var mappedOut = evalMap.Evaluate(fEdge);
            Assert.Greater(mappedOut.SmoothedViewportPointer.y, 0.90f);
        }

        [Test]
        public void ArEnvironment_TogglesDeskModeSafely()
        {
            var go = new GameObject("DeskModeTest");
            try
            {
                var env = go.AddComponent<NexoraAREnvironment>();
                int prevPref = PlayerPrefs.GetInt(NexoraTheme.PrefOperationMode, 0);
                int prevPrimary = PlayerPrefs.GetInt(NexoraTheme.PrefPrimaryOperatingMode, (int)NexoraOperatingMode.HeadsetMixedReality);
                env.SetDeskMode(true);
                Assert.IsTrue(env.IsDeskMode);
                env.SetDeskMode(false);
                Assert.IsFalse(env.IsDeskMode);
                env.SetOperatingMode(NexoraOperatingMode.HeadsetMixedReality);
                Assert.IsTrue(env.IsHeadsetMode);
                PlayerPrefs.SetInt(NexoraTheme.PrefOperationMode, prevPref);
                PlayerPrefs.SetInt(NexoraTheme.PrefPrimaryOperatingMode, prevPrimary);
                PlayerPrefs.Save();
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void HeadsetGestures_PalmUpAndDualOpenPalmRecenterTriggerCleanly()
        {
            static SingleHandLandmarks MakeOpenPalmUpHand(Vector2 center)
            {
                var h = new SingleHandLandmarks { IsTracked = true, Confidence = 0.96f, Chirality = HandChirality.Right };
                h.NormalizedLandmarks[0] = new Vector3(center.x, center.y + 0.14f, 0f);
                int[] mcp = { 5, 9, 13, 17 };
                int[] pip = { 6, 10, 14, 18 };
                int[] tip = { 8, 12, 16, 20 };
                for (int i = 0; i < 4; i++)
                {
                    Vector2 basePt = new Vector2(center.x + (i - 1.5f) * 0.028f, center.y);
                    h.NormalizedLandmarks[mcp[i]] = basePt;
                    h.NormalizedLandmarks[pip[i]] = basePt + Vector2.down * 0.12f;
                    h.NormalizedLandmarks[tip[i]] = basePt + Vector2.down * 0.24f;
                }
                // Thumb extended outward
                h.NormalizedLandmarks[4] = new Vector3(center.x - 0.12f, center.y + 0.04f, 0f);
                return h;
            }

            // 1. Single-hand horizontal Palm-Up gesture triggers Dock toggle
            var evalPalmUp = new DualHandGestureEvaluator();
            var hUp = new SingleHandLandmarks { IsTracked = true, Confidence = 0.96f, Chirality = HandChirality.Right };
            hUp.NormalizedLandmarks[0] = new Vector3(0.32f, 0.56f, 0f);
            int[] mcpU = { 5, 9, 13, 17 };
            int[] pipU = { 6, 10, 14, 18 };
            int[] tipU = { 8, 12, 16, 20 };
            for (int i = 0; i < 4; i++)
            {
                float yOff = (i - 1.5f) * 0.015f;
                hUp.NormalizedLandmarks[mcpU[i]] = new Vector3(0.46f, 0.55f + yOff, 0f);
                hUp.NormalizedLandmarks[pipU[i]] = new Vector3(0.58f, 0.54f + yOff, 0f);
                hUp.NormalizedLandmarks[tipU[i]] = new Vector3(0.70f, 0.53f + yOff, 0f);
            }
            hUp.NormalizedLandmarks[4] = new Vector3(0.48f, 0.45f, 0f);
            var frameUp = new DualHandFrameData { TimestampSeconds = 0.0, ActiveCount = 1 };
            frameUp.Hands[0].CopyFrom(hUp);
            Assert.IsFalse(evalPalmUp.Evaluate(frameUp).PalmUpTriggered);
            frameUp.TimestampSeconds = 0.65;
            var outUp = evalPalmUp.Evaluate(frameUp);
            Assert.IsTrue(outUp.PalmUpTriggered);
            Assert.AreEqual(RecognizedHandPose.PalmUp, outUp.ActivePose);

            // 2. Dual Open-Palm hold >= 0.60s triggers workspace recenter
            var evalRecenter = new DualHandGestureEvaluator();
            var frameDual = new DualHandFrameData { TimestampSeconds = 1.0, ActiveCount = 2 };
            frameDual.Hands[0].CopyFrom(MakeOpenPalmUpHand(new Vector2(0.32f, 0.55f)));
            frameDual.Hands[1].CopyFrom(MakeOpenPalmUpHand(new Vector2(0.68f, 0.55f)));
            Assert.IsFalse(evalRecenter.Evaluate(frameDual).RecenterTriggered);
            frameDual.TimestampSeconds = 1.70;
            var outRecenter = evalRecenter.Evaluate(frameDual);
            Assert.IsTrue(outRecenter.RecenterTriggered);
            Assert.AreEqual(RecognizedHandPose.DualOpenPalmRecenter, outRecenter.ActivePose);
        }

        [Test]
        public void SpatialVirtualKeyboard_And_WebBridge_TypeShiftSymbolsAndNavigate()
        {
            var go = new GameObject("KeyboardTest");
            ProceduralGlassSprites sprites = null;
            try
            {
                sprites = new ProceduralGlassSprites();
                var audio = go.AddComponent<NexoraAudioSynth>();
                var canvasGo = new GameObject("TestRoot", typeof(RectTransform));
                canvasGo.transform.SetParent(go.transform, false);
                var kb = go.AddComponent<SpatialVirtualKeyboard>();
                kb.BuildUI(canvasGo.GetComponent<RectTransform>(), sprites, audio);

                string submitted = null;
                kb.SetTarget(SpatialVirtualKeyboard.TargetReceiver.CustomField, null, null, val => submitted = val);

                kb.TypeKey("SHIFT");
                Assert.IsTrue(kb.IsShiftActive);
                kb.TypeKey("n");
                Assert.IsFalse(kb.IsShiftActive, "Shift auto-releases after one uppercase char.");
                kb.TypeKey("e");
                kb.TypeKey("x");
                kb.TypeKey("SPACE");
                kb.TypeKey("123");
                Assert.IsTrue(kb.IsSymbolsMode);
                kb.TypeKey("6");
                kb.TypeKey("ABC");
                Assert.IsFalse(kb.IsSymbolsMode);
                kb.TypeKey(".com");
                kb.TypeKey("BACK");
                kb.TypeKey("m");
                kb.TypeKey("ENTER");

                Assert.AreEqual("Nex 6.com", submitted);

                var bridge = go.AddComponent<AndroidWebViewTextureBridge>();
                bridge.Initialize(512, 288, "https://www.google.com");
                Assert.IsNotNull(bridge.OutputTexture);
                Assert.AreEqual(512, bridge.TextureWidth);
                bridge.LoadUrl("https://m.youtube.com/results?search_query=vr");
                Assert.AreEqual("https://m.youtube.com/results?search_query=vr", bridge.CurrentUrl);
            }
            finally
            {
                sprites?.Dispose();
                Object.DestroyImmediate(go);
            }
        }
    }
}
