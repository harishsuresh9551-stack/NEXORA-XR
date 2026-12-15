using System.Linq;
using NUnit.Framework;
using Unity.XR.CoreUtils;
using UnityEditor;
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
using Nexora.Spatial;
using Nexora.UI;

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
            Assert.IsNotNull(Object.FindAnyObjectByType<ARPlaneManager>(), "ARPlaneManager required.");
            Assert.IsNotNull(Object.FindAnyObjectByType<ARAnchorManager>(), "ARAnchorManager required.");
            Assert.IsNotNull(Object.FindAnyObjectByType<NexoraWorkspaceController>(), "NexoraWorkspaceController required.");

            var eventSystem = Object.FindAnyObjectByType<EventSystem>();
            Assert.IsNotNull(eventSystem);
            Assert.IsNotNull(eventSystem.GetComponent<InputSystemUIInputModule>(), "EventSystem must use InputSystemUIInputModule.");
        }
    }
}
