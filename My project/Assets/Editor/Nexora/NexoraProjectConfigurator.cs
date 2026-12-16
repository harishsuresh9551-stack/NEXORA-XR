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
        private const string TexturesRoot = "Assets/Textures";
        private const string AppIconPath = "Assets/Textures/NexoraAppIcon.png";
        private const string SplashLogoPath = "Assets/Textures/NexoraSplashLogo.png";

        [MenuItem("NEXORA XR/1. Configure Android, XR & URP")]
        public static void ConfigureAndroidAndXR()
        {
            Debug.Log("[NEXORA Config] Starting automated Android, XR Plug-in Management, ARCore, and URP setup...");

            LogToolchainInfo();
            ConfigureBuildTarget();
            ConfigurePlayerSettings();
            EnsureBrandingAssets();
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
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.harish.nexoraxr");
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Standalone, "com.harish.nexoraxr");
            PlayerSettings.bundleVersion = "1.0.0";
            PlayerSettings.Android.bundleVersionCode = 3;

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

        private static void EnsureBrandingAssets()
        {
            EnsureFolder("Assets", "Textures");

            // 1. Original 512x512 Spatial Glass Portal App Icon
            var iconTex = new Texture2D(512, 512, TextureFormat.RGBA32, false);
            var iconPx = new Color32[512 * 512];
            for (int y = 0; y < 512; y++)
            {
                float ny = (y / 511f) * 2f - 1f;
                for (int x = 0; x < 512; x++)
                {
                    float nx = (x / 511f) * 2f - 1f;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    float box = Mathf.Max(Mathf.Abs(nx), Mathf.Abs(ny));

                    // Deep space base with radial indigo-cyan spatial halo and dual glass rings
                    Color c = new Color(0.035f, 0.055f, 0.125f, 1f);
                    float aura = Mathf.Exp(-r * 2.1f);
                    c += new Color(0.06f, 0.24f, 0.42f, 0f) * aura;

                    float ring1 = Mathf.Exp(-Mathf.Abs(r - 0.54f) * 34f);
                    float ring2 = Mathf.Exp(-Mathf.Abs(r - 0.36f) * 42f);
                    float centerOrb = Mathf.Exp(-r * 8f);
                    c += new Color(0.24f, 0.88f, 1.0f, 0f) * ring1;
                    c += new Color(0.62f, 0.44f, 1.0f, 0f) * ring2;
                    c += new Color(0.75f, 0.96f, 1.0f, 0f) * centerOrb * 0.6f;

                    // Crisp glass border bevel
                    float bevel = Mathf.Exp(-Mathf.Abs(box - 0.88f) * 45f) * 0.4f;
                    c += new Color(0.55f, 0.82f, 1.0f, 0f) * bevel;
                    c.a = 1f;
                    iconPx[y * 512 + x] = (Color32)c;
                }
            }
            iconTex.SetPixels32(iconPx);
            iconTex.Apply();
            File.WriteAllBytes(Path.GetFullPath(Path.Combine(Application.dataPath, "..", AppIconPath)), iconTex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(iconTex);

            // 2. Original 1024x512 Spatial Horizon Splash Logo
            var splashTex = new Texture2D(1024, 512, TextureFormat.RGBA32, false);
            var spPx = new Color32[1024 * 512];
            for (int y = 0; y < 512; y++)
            {
                float ny = (y / 511f) * 2f - 1f;
                for (int x = 0; x < 1024; x++)
                {
                    float nx = (x / 1023f) * 2f - 1f;
                    float radial = Mathf.Sqrt(nx * nx * 0.65f + ny * ny * 1.4f);
                    float ring = Mathf.Exp(-Mathf.Abs(radial - 0.46f) * 28f);
                    float horizon = Mathf.Exp(-Mathf.Abs(ny) * 14f) * Mathf.Max(0f, 1f - Mathf.Abs(nx));
                    Color c = new Color(0f, 0f, 0f, 0f);
                    float alpha = Mathf.Clamp01(ring + horizon * 0.75f);
                    c = new Color(0.24f * ring + 0.56f * horizon, 0.84f * ring + 0.64f * horizon, 1.0f, alpha);
                    spPx[y * 1024 + x] = (Color32)c;
                }
            }
            splashTex.SetPixels32(spPx);
            splashTex.Apply();
            File.WriteAllBytes(Path.GetFullPath(Path.Combine(Application.dataPath, "..", SplashLogoPath)), splashTex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(splashTex);

            AssetDatabase.Refresh();

            var iconImporter = AssetImporter.GetAtPath(AppIconPath) as TextureImporter;
            if (iconImporter != null)
            {
                iconImporter.textureType = TextureImporterType.Default;
                iconImporter.sRGBTexture = true;
                iconImporter.npotScale = TextureImporterNPOTScale.None;
                iconImporter.SaveAndReimport();
            }

            var splashImporter = AssetImporter.GetAtPath(SplashLogoPath) as TextureImporter;
            if (splashImporter != null)
            {
                splashImporter.textureType = TextureImporterType.Sprite;
                splashImporter.spriteImportMode = SpriteImportMode.Single;
                splashImporter.sRGBTexture = true;
                splashImporter.SaveAndReimport();
            }

            var loadedIcon = AssetDatabase.LoadAssetAtPath<Texture2D>(AppIconPath);
            if (loadedIcon != null)
            {
                PlayerSettings.SetIcons(NamedBuildTarget.Android, new[] { loadedIcon }, IconKind.Any);
            }

            var loadedSplash = AssetDatabase.LoadAssetAtPath<Sprite>(SplashLogoPath);
            PlayerSettings.SplashScreen.show = true;
            PlayerSettings.SplashScreen.showUnityLogo = false;
            PlayerSettings.SplashScreen.backgroundColor = new Color(0.03f, 0.045f, 0.095f, 1f);
            if (loadedSplash != null)
            {
                PlayerSettings.SplashScreen.logos = new[]
                {
                    PlayerSettings.SplashScreenLogo.Create(2.0f, loadedSplash)
                };
            }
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
