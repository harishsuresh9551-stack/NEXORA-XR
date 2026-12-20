using System;
using System.IO;
using System.Xml;
using UnityEditor.Android;
using UnityEngine;

namespace Nexora.Editor
{
    /// <summary>
    /// Automatically augments the generated AndroidManifest.xml during Gradle export so
    /// ARCore camera, Android SpeechRecognizer (<queries> + RECORD_AUDIO), external HTTPS browser
    /// intent visibility, and Android 13+ scoped media permissions are always present without
    /// replacing Unity 6.7's default GameActivity manifest template.
    /// </summary>
    public sealed class NexoraAndroidManifestPostprocessor : IPostGenerateGradleAndroidProject
    {
        private const string AndroidNs = "http://schemas.android.com/apk/res/android";

        public int callbackOrder => 999;

        public void OnPostGenerateGradleAndroidProject(string basePath)
        {
            string manifestPath = Path.Combine(basePath, "src", "main", "AndroidManifest.xml");
            if (!File.Exists(manifestPath))
            {
                Debug.LogWarning($"[NEXORA Manifest] Expected manifest not found at {manifestPath}");
                return;
            }

            var doc = new XmlDocument();
            doc.Load(manifestPath);

            var manifestNode = doc.SelectSingleNode("/manifest") as XmlElement;
            if (manifestNode == null) return;

            EnsurePermission(doc, manifestNode, "android.permission.CAMERA");
            EnsurePermission(doc, manifestNode, "android.permission.INTERNET");
            EnsurePermission(doc, manifestNode, "android.permission.RECORD_AUDIO");
            EnsurePermission(doc, manifestNode, "android.permission.HIGH_SAMPLING_RATE_SENSORS");
            EnsurePermission(doc, manifestNode, "android.permission.READ_MEDIA_VIDEO");
            EnsurePermission(doc, manifestNode, "android.permission.READ_MEDIA_IMAGES");
            EnsurePermission(doc, manifestNode, "android.permission.READ_EXTERNAL_STORAGE", maxSdkVersion: "32");

            EnsureFeature(doc, manifestNode, "android.hardware.camera.ar", required: false);

            var queriesNode = EnsureChildElement(doc, manifestNode, "queries");
            EnsureQueryIntentAction(doc, queriesNode, "android.speech.RecognitionService", scheme: null);
            EnsureQueryIntentAction(doc, queriesNode, "android.intent.action.VIEW", scheme: "https");

            doc.Save(manifestPath);
            Debug.Log($"[NEXORA Manifest] Verified permissions and Android 11+ <queries> in {manifestPath}");
        }

        private static void EnsurePermission(XmlDocument doc, XmlElement manifest, string permissionName, string maxSdkVersion = null)
        {
            foreach (XmlNode child in manifest.ChildNodes)
            {
                if (child is XmlElement el && el.Name == "uses-permission" &&
                    string.Equals(el.GetAttribute("name", AndroidNs), permissionName, StringComparison.Ordinal))
                {
                    if (!string.IsNullOrEmpty(maxSdkVersion) && !el.HasAttribute("maxSdkVersion", AndroidNs))
                    {
                        el.SetAttribute("maxSdkVersion", AndroidNs, maxSdkVersion);
                    }
                    return;
                }
            }

            var perm = doc.CreateElement("uses-permission");
            perm.SetAttribute("name", AndroidNs, permissionName);
            if (!string.IsNullOrEmpty(maxSdkVersion))
            {
                perm.SetAttribute("maxSdkVersion", AndroidNs, maxSdkVersion);
            }
            manifest.AppendChild(perm);
        }

        private static void EnsureFeature(XmlDocument doc, XmlElement manifest, string featureName, bool required)
        {
            foreach (XmlNode child in manifest.ChildNodes)
            {
                if (child is XmlElement el && el.Name == "uses-feature" &&
                    string.Equals(el.GetAttribute("name", AndroidNs), featureName, StringComparison.Ordinal))
                {
                    return;
                }
            }

            var feat = doc.CreateElement("uses-feature");
            feat.SetAttribute("name", AndroidNs, featureName);
            feat.SetAttribute("required", AndroidNs, required ? "true" : "false");
            manifest.AppendChild(feat);
        }

        private static XmlElement EnsureChildElement(XmlDocument doc, XmlElement parent, string name)
        {
            foreach (XmlNode child in parent.ChildNodes)
            {
                if (child is XmlElement el && el.Name == name) return el;
            }
            var created = doc.CreateElement(name);
            parent.AppendChild(created);
            return created;
        }

        private static void EnsureQueryIntentAction(XmlDocument doc, XmlElement queries, string actionName, string scheme)
        {
            foreach (XmlNode child in queries.ChildNodes)
            {
                if (child is XmlElement intentEl && intentEl.Name == "intent")
                {
                    foreach (XmlNode sub in intentEl.ChildNodes)
                    {
                        if (sub is XmlElement act && act.Name == "action" &&
                            string.Equals(act.GetAttribute("name", AndroidNs), actionName, StringComparison.Ordinal))
                        {
                            return;
                        }
                    }
                }
            }

            var intent = doc.CreateElement("intent");
            var action = doc.CreateElement("action");
            action.SetAttribute("name", AndroidNs, actionName);
            intent.AppendChild(action);

            if (!string.IsNullOrEmpty(scheme))
            {
                var data = doc.CreateElement("data");
                data.SetAttribute("scheme", AndroidNs, scheme);
                intent.AppendChild(data);
            }

            queries.AppendChild(intent);
        }
    }
}
