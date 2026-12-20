using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEditor.XR.Management;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.InputSystem.XR;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.Video;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
using UnityEngine.XR.Management;
using Nexora.Core;
using Nexora.Input;
using Nexora.Spatial;
using Nexora.UI;
using Nexora.XR;

namespace Nexora.Editor
{
    public static class NexoraSceneAndBuildAutomation
    {
        public const string HeadsetScenePath = "Assets/Scenes/NEXORA_XR_Headset.unity";
        public const string WorkspaceScenePath = "Assets/Scenes/NEXORA_XR_Workspace.unity";
        private const string PlanePrefabPath = "Assets/Prefabs/Nexora/NexoraPlaneVisualizer.prefab";
        private const string RelativeApkPath = "Builds/Android/NEXORA-XR.apk";

        [MenuItem("NEXORA XR/1. Create & Configure Primary Headset Scene")]
        public static void CreateAndSaveHeadsetScene()
        {
            BuildSceneInternal(
                HeadsetScenePath,
                NexoraOperatingMode.HeadsetMixedReality,
                useSceneDefaultOnly: false,
                enableArAtBoot: false);
        }

        [MenuItem("NEXORA XR/2. Create & Configure AR Workspace Scene")]
        public static void CreateAndSaveWorkspaceScene()
        {
            BuildSceneInternal(
                WorkspaceScenePath,
                NexoraOperatingMode.HandheldAr,
                useSceneDefaultOnly: true,
                enableArAtBoot: true);
        }

        private static void BuildSceneInternal(
            string scenePath,
            NexoraOperatingMode defaultMode,
            bool useSceneDefaultOnly,
            bool enableArAtBoot)
        {
            Debug.Log($"[NEXORA Scene] Building {scenePath} (defaultMode={defaultMode}, arAtBoot={enableArAtBoot})...");

            EnsureFolder("Assets", "Scenes");
            EnsureFolder("Assets", "Prefabs");
            EnsureFolder("Assets/Prefabs", "Nexora");

            var planePrefab = CreateOrLoadPlaneVisualizerPrefab();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Subtle neutral lighting for 3D plane/depth helpers
            var lightGo = new GameObject("Directional Light");
            var dirLight = lightGo.AddComponent<Light>();
            dirLight.type = LightType.Directional;
            dirLight.intensity = 1.0f;
            dirLight.color = new Color(0.92f, 0.96f, 1.0f, 1f);
            lightGo.transform.rotation = Quaternion.Euler(45f, -35f, 0f);

            // 1. AR Session
            var sessionGo = new GameObject("AR Session", typeof(ARSession), typeof(ARInputManager));

            // 2. XR Origin + Camera Offset + Main Camera + AR Managers
            var originGo = new GameObject("XR Origin", typeof(XROrigin));
            var offsetGo = new GameObject("Camera Offset");
            offsetGo.transform.SetParent(originGo.transform, false);

            var camGo = new GameObject(
                "Main Camera",
                typeof(Camera),
                typeof(AudioListener),
                typeof(ARCameraManager),
                typeof(ARCameraBackground),
                typeof(AROcclusionManager),
                typeof(TrackedPoseDriver));
            camGo.tag = "MainCamera";
            camGo.transform.SetParent(offsetGo.transform, false);

            var cam = camGo.GetComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 40f;

            // Ensure URP camera data doesn't overwrite camera clear with opaque skybox
            var urpCamData = camGo.AddComponent<UniversalAdditionalCameraData>();
            urpCamData.renderPostProcessing = false;
            urpCamData.antialiasing = AntialiasingMode.None;

            var camMgr = camGo.GetComponent<ARCameraManager>();
            camMgr.requestedFacingDirection = CameraFacingDirection.World;
            camMgr.autoFocusRequested = true;
            camMgr.requestedBackgroundRenderingMode = CameraBackgroundRenderingMode.BeforeOpaques;
            camMgr.requestedLightEstimation = LightEstimation.AmbientIntensity | LightEstimation.AmbientColor | LightEstimation.MainLightDirection;

            var camBg = camGo.GetComponent<ARCameraBackground>();
            var occMgr = camGo.GetComponent<AROcclusionManager>();
            occMgr.requestedEnvironmentDepthMode = EnvironmentDepthMode.Fastest;
            occMgr.requestedOcclusionPreferenceMode = OcclusionPreferenceMode.PreferEnvironmentOcclusion;
            occMgr.requestedHumanStencilMode = HumanSegmentationStencilMode.Disabled;
            occMgr.requestedHumanDepthMode = HumanSegmentationDepthMode.Disabled;

            var poseDriver = camGo.GetComponent<TrackedPoseDriver>();
            var posAction = new InputAction("Position", binding: "<XRHMD>/centerEyePosition", expectedControlType: "Vector3");
            posAction.AddBinding("<HandheldARInputDevice>/devicePosition");
            var rotAction = new InputAction("Rotation", binding: "<XRHMD>/centerEyeRotation", expectedControlType: "Quaternion");
            rotAction.AddBinding("<HandheldARInputDevice>/deviceRotation");
            var trackAction = new InputAction("TrackingState", binding: "<XRHMD>/trackingState", expectedControlType: "Integer");
            trackAction.AddBinding("<HandheldARInputDevice>/trackingState");
            poseDriver.positionInput = new InputActionProperty(posAction);
            poseDriver.rotationInput = new InputActionProperty(rotAction);
            poseDriver.trackingStateInput = new InputActionProperty(trackAction);

            var origin = originGo.GetComponent<XROrigin>();
            origin.CameraFloorOffsetObject = offsetGo;
            origin.Camera = cam;

            var planeMgr = originGo.AddComponent<ARPlaneManager>();
            planeMgr.requestedDetectionMode = PlaneDetectionMode.Horizontal | PlaneDetectionMode.Vertical;
            planeMgr.planePrefab = planePrefab;

            var anchorMgr = originGo.AddComponent<ARAnchorManager>();
            var raycastMgr = originGo.AddComponent<ARRaycastManager>();

            // 3. Input System UI EventSystem
            var eventGo = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            _ = eventGo;

            // 4. NEXORA XR Workspace Hub & Managers
            var rigGo = new GameObject("NexoraXRRig");
            var hubGo = new GameObject("SpatialWorkspaceHub");
            hubGo.transform.position = new Vector3(0f, -0.04f, 1.45f);

            var arEnv = rigGo.AddComponent<NexoraAREnvironment>();
            arEnv.SetReferences(sessionGo.GetComponent<ARSession>(), origin, camMgr, camBg, planeMgr, anchorMgr, raycastMgr, hubGo.transform, occMgr, UnityEngine.Object.FindAnyObjectByType<Light>());
            arEnv.ConfigureSceneDefaultMode(defaultMode, useSceneDefaultOnly);

            if (!enableArAtBoot)
            {
                sessionGo.GetComponent<ARSession>().enabled = false;
                sessionGo.GetComponent<ARInputManager>().enabled = false;
                camMgr.enabled = false;
                camBg.enabled = false;
                occMgr.enabled = false;
                planeMgr.enabled = false;
                anchorMgr.enabled = false;
                raycastMgr.enabled = false;
                poseDriver.enabled = false;
            }

            var gestures = rigGo.AddComponent<SpatialGestureController>();
            gestures.SetTargetCamera(cam);

            var handRouter = rigGo.AddComponent<SpatialHandGestureRouter>();
            var cpuBridge = rigGo.AddComponent<ArCameraCpuFrameProvider>();
            cpuBridge.BindCameraManager(camMgr);
            var handTracker = rigGo.AddComponent<MediaPipeAndroidHandTracker>();
            handTracker.BindFrameProvider(cpuBridge);
            handRouter.RegisterProvider(handTracker);

            var vrController = rigGo.AddComponent<ExperimentalImmersiveVrController>();

            var workspaceCtrl = rigGo.AddComponent<NexoraWorkspaceController>();
            workspaceCtrl.SetSceneBindings(arEnv, gestures, hubGo.transform, handRouter, cpuBridge, handTracker, vrController);

            var clips = FindShowcaseClips();
            workspaceCtrl.SetBundledClips(clips);

            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene, scenePath))
            {
                throw new InvalidOperationException($"Failed to save scene at {scenePath}");
            }

            ConfigureBuildScenes();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[NEXORA Scene] Saved {scenePath} with {clips.Count} bundled VideoClip(s).");
        }

        [MenuItem("NEXORA XR/3. Build Development Android APK")]
        public static void BuildDevelopmentApk()
        {
            NexoraProjectConfigurator.ConfigureAndroidAndXR();
            CreateAndSaveWorkspaceScene();
            CreateAndSaveHeadsetScene();

            var general = XRGeneralSettingsPerBuildTarget.XRGeneralSettingsForBuildTarget(BuildTargetGroup.Android);
            if (general == null || general.Manager == null || general.Manager.activeLoaders.Count == 0)
            {
                throw new InvalidOperationException("Cannot build APK: XR Management Android loader list is empty.");
            }

            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string outputApk = Path.Combine(projectRoot, RelativeApkPath.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(outputApk)!);

            string[] scenes = EditorBuildSettings.scenes
                .Where(s => s.enabled && !string.IsNullOrEmpty(s.path))
                .Select(s => s.path)
                .ToArray();

            if (scenes.Length == 0)
            {
                throw new InvalidOperationException("No enabled scenes found in EditorBuildSettings.");
            }

            var options = new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = outputApk,
                target = BuildTarget.Android,
                targetGroup = BuildTargetGroup.Android,
                options = BuildOptions.Development
            };

            Debug.Log($"[NEXORA Build] Building Android APK to {outputApk} ...");
            BuildReport report = BuildPipeline.BuildPlayer(options);
            BuildSummary summary = report.summary;

            if (summary.result != BuildResult.Succeeded)
            {
                throw new InvalidOperationException(
                    $"Android APK build failed ({summary.result}) with {summary.totalErrors} error(s) in {summary.totalTime.TotalSeconds:F1}s.");
            }

            if (!File.Exists(outputApk))
            {
                throw new FileNotFoundException("Unity reported build succeeded, but APK file was not found.", outputApk);
            }

            long bytes = new FileInfo(outputApk).Length;
            Debug.Log($"[NEXORA Build] SUCCESS! APK created: {outputApk} ({bytes / (1024f * 1024f):F2} MB) in {summary.totalTime.TotalSeconds:F1}s.");

            // Mirror APK into repo-root Builds/Android/NEXORA-XR.apk as well so both paths exist
            string repoRoot = Path.GetFullPath(Path.Combine(projectRoot, ".."));
            string repoApk = Path.Combine(repoRoot, RelativeApkPath.Replace('/', Path.DirectorySeparatorChar));
            if (!string.Equals(outputApk, repoApk, StringComparison.OrdinalIgnoreCase))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(repoApk)!);
                File.Copy(outputApk, repoApk, overwrite: true);
                Debug.Log($"[NEXORA Build] Mirrored APK to {repoApk}");
            }
        }

        private static GameObject CreateOrLoadPlaneVisualizerPrefab()
        {
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(PlanePrefabPath);
            if (existing != null && existing.GetComponent<ARPlaneVisualizerLite>() != null)
            {
                return existing;
            }

            var temp = new GameObject(
                "NexoraPlaneVisualizer",
                typeof(ARPlane),
                typeof(ARPlaneMeshVisualizer),
                typeof(MeshFilter),
                typeof(MeshRenderer),
                typeof(ARPlaneVisualizerLite));

            var prefab = PrefabUtility.SaveAsPrefabAsset(temp, PlanePrefabPath);
            UnityEngine.Object.DestroyImmediate(temp);
            return prefab;
        }

        private static List<VideoClip> FindShowcaseClips()
        {
            var results = new List<VideoClip>();
            string[] preferredPaths =
            {
                "Assets/Tutorials/Media/1.2 Video Demo.webm",
                "Assets/Tutorials/Media/1.7 Add A Player Character.webm"
            };

            foreach (string path in preferredPaths)
            {
                var clip = AssetDatabase.LoadAssetAtPath<VideoClip>(path);
                if (clip != null) results.Add(clip);
            }
            return results;
        }

        private static void ConfigureBuildScenes()
        {
            var list = new List<EditorBuildSettingsScene>();
            string root = Path.Combine(Application.dataPath, "../");
            if (File.Exists(Path.Combine(root, HeadsetScenePath)))
            {
                list.Add(new EditorBuildSettingsScene(HeadsetScenePath, true));
            }
            if (File.Exists(Path.Combine(root, WorkspaceScenePath)))
            {
                list.Add(new EditorBuildSettingsScene(WorkspaceScenePath, true));
            }

            const string templateScene = "Assets/Scenes/GetStarted_Scene.unity";
            if (File.Exists(Path.Combine(root, templateScene)))
            {
                list.Add(new EditorBuildSettingsScene(templateScene, false));
            }
            EditorBuildSettings.scenes = list.ToArray();
        }

        private static void EnsureFolder(string parent, string child)
        {
            string combined = Path.Combine(parent, child).Replace('\\', '/');
            if (!AssetDatabase.IsValidFolder(combined))
            {
                AssetDatabase.CreateFolder(parent, child);
            }
        }
    }
}
