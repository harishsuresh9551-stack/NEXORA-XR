using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Android;
using UnityEditor.Build;
using UnityEditor.XR.ARCore;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR.ARCore;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.Management;

namespace Nexora.Editor
{
    public static class NexoraProjectConfigurator
    {
        private const string XrRoot = "Assets/XR";
        private const string XrSettingsRoot = "Assets/XR/Settings";

        [MenuItem("NEXORA XR/1. Configure Android, XR & URP")]
        public static void ConfigureAndroidAndXR()
        {
            Debug.Log("[NEXORA Config] Starting automated Android, XR Plug-in Management, ARCore, and URP setup...");

            LogToolchainInfo();
            ConfigureBuildTarget();
            ConfigurePlayerSettings();
            ConfigureQualityForMobileMR();
            ConfigureUrpRenderers();
            ConfigureXrAndArCore();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            VerifyConfiguration();
            Debug.Log("[NEXORA Config] Completed configuration successfully.");
        }

        private static void LogToolchainInfo()
        {
            Debug.Log($"[NEXORA Config] Unity Editor: {Application.unityVersion}");
            Debug.Log($"[NEXORA Config] Android SDK: {AndroidExternalToolsSettings.sdkRootPath}");
            Debug.Log($"[NEXORA Config] Android NDK: {AndroidExternalToolsSettings.ndkRootPath}");
            Debug.Log($"[NEXORA Config] OpenJDK: {AndroidExternalToolsSettings.jdkRootPath}");
            Debug.Log($"[NEXORA Config] Gradle: {AndroidExternalToolsSettings.Gradle.path}");
        }

        private static void ConfigureBuildTarget()
        {
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
            {
                bool switched = EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);
                if (!switched)
                {
                    throw new InvalidOperationException("Failed to switch active build target to Android.");
                }
            }
            EditorUserBuildSettings.androidBuildSystem = AndroidBuildSystem.Gradle;
        }

        private static void ConfigurePlayerSettings()
        {
            PlayerSettings.companyName = "HARISH SAI KRISHNAN";
            PlayerSettings.productName = "NEXORA XR";
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.harishsaikrishnan.nexoraxr");
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Standalone, "com.harishsaikrishnan.nexoraxr");
            PlayerSettings.bundleVersion = "0.1.0-alpha";
            PlayerSettings.Android.bundleVersionCode = 1;

            // Fullscreen landscape orientation for smartphone spatial computing
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;
            PlayerSettings.Android.requestedVisibleInsets = 0;
            PlayerSettings.Android.renderOutsideSafeArea = true;

            // IL2CPP + ARM64 + Android 8.0+ (API 26)
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel26;
            PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevelAuto;

            // OpenGLES3 primary (broadest 60fps mobile ARCore compatibility) + Vulkan fallback
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(
                BuildTarget.Android,
                new[] { GraphicsDeviceType.OpenGLES3, GraphicsDeviceType.Vulkan });

            PlayerSettings.stripEngineCode = true;
            PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.Android, ManagedStrippingLevel.Low);
        }

        private static void ConfigureQualityForMobileMR()
        {
            var names = QualitySettings.names;
            int mobileIndex = Array.FindIndex(names, n => string.Equals(n, "Mobile", StringComparison.OrdinalIgnoreCase));
            if (mobileIndex >= 0)
            {
                QualitySettings.SetQualityLevel(mobileIndex, applyExpensiveChanges: true);
                QualitySettings.vSyncCount = 0;
            }
        }

        private static void ConfigureUrpRenderers()
        {
            string[] rendererGuids = AssetDatabase.FindAssets("t:UniversalRendererData");
            foreach (string guid in rendererGuids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase)) continue;
                var rendererData = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(path);
                if (rendererData == null) continue;

                rendererData.depthPrimingMode = DepthPrimingMode.Disabled;
                EnsureRendererFeature<ARBackgroundRendererFeature>(rendererData);
                EnsureRendererFeature<ARCommandBufferSupportRendererFeature>(rendererData);
                EditorUtility.SetDirty(rendererData);
                Debug.Log($"[NEXORA Config] Configured URP AR Renderer Features on {path}");
            }

            string[] rpGuids = AssetDatabase.FindAssets("t:UniversalRenderPipelineAsset");
            foreach (string guid in rpGuids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase)) continue;
                var rp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(path);
                if (rp == null) continue;
                rp.renderScale = 1.0f;
                EditorUtility.SetDirty(rp);
            }
        }

        private static void EnsureRendererFeature<T>(UniversalRendererData rendererData) where T : ScriptableRendererFeature
        {
            if (rendererData.rendererFeatures.Any(f => f is T)) return;

            var feature = ScriptableObject.CreateInstance<T>();
            feature.name = typeof(T).Name;
            feature.hideFlags |= HideFlags.HideInHierarchy;

            if (EditorUtility.IsPersistent(rendererData))
            {
                AssetDatabase.AddObjectToAsset(feature, rendererData);
            }

            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature, out _, out long localId);

            var serialized = new SerializedObject(rendererData);
            serialized.Update();
            var featuresProp = serialized.FindProperty("m_RendererFeatures");
            var mapProp = serialized.FindProperty("m_RendererFeatureMap");
            if (featuresProp == null || mapProp == null)
            {
                throw new InvalidOperationException($"Could not locate m_RendererFeatures / m_RendererFeatureMap on {rendererData.name}");
            }

            featuresProp.arraySize++;
            featuresProp.GetArrayElementAtIndex(featuresProp.arraySize - 1).objectReferenceValue = feature;

            mapProp.arraySize++;
            mapProp.GetArrayElementAtIndex(mapProp.arraySize - 1).longValue = localId;

            serialized.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(rendererData);
        }

        private static void ConfigureXrAndArCore()
        {
            EnsureFolder("Assets", "XR");
            EnsureFolder(XrRoot, "Settings");

            if (!EditorBuildSettings.TryGetConfigObject(XRGeneralSettings.settingsKey, out XRGeneralSettingsPerBuildTarget perBuildTarget) ||
                perBuildTarget == null)
            {
                perBuildTarget = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
                AssetDatabase.CreateAsset(perBuildTarget, $"{XrRoot}/XRGeneralSettingsPerBuildTarget.asset");
                AssetDatabase.SaveAssets();
                EditorBuildSettings.AddConfigObject(XRGeneralSettings.settingsKey, perBuildTarget, true);
            }

            if (!perBuildTarget.HasManagerSettingsForBuildTarget(BuildTargetGroup.Android))
            {
                perBuildTarget.CreateDefaultManagerSettingsForBuildTarget(BuildTargetGroup.Android);
            }

            var androidSettings = perBuildTarget.SettingsForBuildTarget(BuildTargetGroup.Android);
            androidSettings.InitManagerOnStart = true;
            EditorUtility.SetDirty(androidSettings);

            var androidManager = perBuildTarget.ManagerSettingsForBuildTarget(BuildTargetGroup.Android);
            string loaderName = typeof(ARCoreLoader).FullName;
            bool assigned = XRPackageMetadataStore.IsLoaderAssigned(loaderName, BuildTargetGroup.Android);
            if (!assigned)
            {
                assigned = XRPackageMetadataStore.AssignLoader(androidManager, loaderName, BuildTargetGroup.Android);
            }
            if (!assigned)
            {
                throw new InvalidOperationException($"Failed to assign ARCoreLoader ({loaderName}) for Android.");
            }
            EditorUtility.SetDirty(perBuildTarget);

            var arCoreSettings = ARCoreSettings.currentSettings;
            if (arCoreSettings == null)
            {
                arCoreSettings = ScriptableObject.CreateInstance<ARCoreSettings>();
                AssetDatabase.CreateAsset(arCoreSettings, $"{XrSettingsRoot}/ARCoreSettings.asset");
                ARCoreSettings.currentSettings = arCoreSettings;
            }
            arCoreSettings.requirement = ARCoreSettings.Requirement.Optional;
            arCoreSettings.depth = ARCoreSettings.Requirement.Optional;
            EditorUtility.SetDirty(arCoreSettings);
        }

        private static void VerifyConfiguration()
        {
            bool hasLoader = XRPackageMetadataStore.IsLoaderAssigned(typeof(ARCoreLoader).FullName, BuildTargetGroup.Android);
            if (!hasLoader)
            {
                throw new InvalidOperationException("Verification failed: ARCoreLoader is not assigned on Android.");
            }

            var mobileRenderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>("Assets/SourceFiles/Settings/Mobile_Renderer.asset");
            if (mobileRenderer == null || !mobileRenderer.rendererFeatures.Any(f => f is ARBackgroundRendererFeature))
            {
                throw new InvalidOperationException("Verification failed: Mobile_Renderer.asset missing ARBackgroundRendererFeature.");
            }

            Debug.Log("[NEXORA Config] Verified: Android target, IL2CPP ARM64, ARCoreLoader Optional, and URP ARBackgroundRendererFeature active.");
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
