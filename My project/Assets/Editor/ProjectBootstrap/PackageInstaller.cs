using System.Linq;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEditor.PackageManager.Requests;
using UnityEngine;

namespace Nexora.Editor
{
    [NoAutoStaticsCleanup]
    public static class PackageInstaller
    {
        private static readonly string[] PackagesToAdd =
        {
            "com.unity.xr.management",
            "com.unity.xr.arfoundation",
            "com.unity.xr.arcore"
        };

        private const double TimeoutSeconds = 600;
        private static AddAndRemoveRequest _request;
        private static double _deadline;

        // Invoke headlessly WITHOUT -quit:
        // Unity.exe -batchmode -projectPath "<path>" -executeMethod Nexora.Editor.PackageInstaller.Install -logFile -
        public static void Install()
        {
            Debug.Log($"[PackageInstaller] Installing packages: {string.Join(", ", PackagesToAdd)}");
            _request = Client.AddAndRemove(packagesToAdd: PackagesToAdd);
            _deadline = EditorApplication.timeSinceStartup + TimeoutSeconds;
            EditorApplication.update += Poll;
        }

        private static void Poll()
        {
            if (_request == null) return;

            if (!_request.IsCompleted)
            {
                if (EditorApplication.timeSinceStartup > _deadline)
                {
                    EditorApplication.update -= Poll;
                    Debug.LogError("[PackageInstaller] Timed out waiting for UPM resolution.");
                    EditorApplication.Exit(2);
                }
                return;
            }

            EditorApplication.update -= Poll;

            if (_request.Status == StatusCode.Success)
            {
                var summary = string.Join(", ", _request.Result.Select(p => $"{p.name}@{p.version}"));
                Debug.Log($"[PackageInstaller] Resolved: {summary}");
                EditorApplication.Exit(0);
            }
            else
            {
                Debug.LogError($"[PackageInstaller] Failed: {_request.Error?.message}");
                EditorApplication.Exit(1);
            }
        }
    }
}
