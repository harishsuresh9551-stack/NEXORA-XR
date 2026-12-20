using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Nexora.Core;

namespace Nexora.Spatial
{
    /// <summary>
    /// Handles window snapping, intelligent curved-grid arrangement, and JSON workspace layout persistence.
    /// </summary>
    public static class WorkspaceLayoutStore
    {
        [Serializable]
        public sealed class WindowLayoutEntry
        {
            public string windowId;
            public int state;
            public Vector3 localPos;
            public Vector3 localEuler;
            public float userScale;
        }

        [Serializable]
        private sealed class WorkspaceLayoutDocument
        {
            public int layoutVersion = 2;
            public List<WindowLayoutEntry> entries = new List<WindowLayoutEntry>();
        }

        private static string GetLayoutPath(string folder = null)
        {
            string root = string.IsNullOrEmpty(folder) ? Application.persistentDataPath : folder;
            return Path.Combine(root, "nexora_workspace_layout.json");
        }

        public static void SaveLayout(IEnumerable<SpatialWindow> windows, string folder = null)
        {
            if (windows == null) return;
            var doc = new WorkspaceLayoutDocument();
            foreach (var w in windows)
            {
                if (w == null || string.IsNullOrEmpty(w.WindowId)) continue;
                doc.entries.Add(new WindowLayoutEntry
                {
                    windowId = w.WindowId,
                    state = (int)w.State,
                    localPos = w.TargetLocalPos,
                    localEuler = w.TargetLocalRot.eulerAngles,
                    userScale = w.UserScale
                });
            }

            try
            {
                string path = GetLayoutPath(folder);
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(path, JsonUtility.ToJson(doc, true));
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[NEXORA Layout] Failed saving layout: {ex.Message}");
            }
        }

        public static bool TryLoadAndApply(IDictionary<string, SpatialWindow> windows, string folder = null)
        {
            if (windows == null) return false;
            try
            {
                string path = GetLayoutPath(folder);
                if (!File.Exists(path)) return false;

                string json = File.ReadAllText(path);
                var doc = JsonUtility.FromJson<WorkspaceLayoutDocument>(json);
                if (doc?.entries == null || doc.entries.Count == 0 || doc.layoutVersion < 2) return false;

                foreach (var e in doc.entries)
                {
                    if (e != null && windows.TryGetValue(e.windowId, out var win))
                    {
                        var st = (SpatialWindowState)Mathf.Clamp(e.state, 0, 2);
                        Vector3 clampedPos = new Vector3(
                            Mathf.Clamp(e.localPos.x, -1.10f, 1.10f),
                            Mathf.Clamp(e.localPos.y, -0.45f, 0.50f),
                            Mathf.Clamp(e.localPos.z, -0.65f, 0.65f));
                        float clampedScale = Mathf.Clamp(e.userScale <= 0f ? 1f : e.userScale, 0.65f, 1.65f);
                        win.SetPoseDirect(clampedPos, Quaternion.Euler(e.localEuler), clampedScale, st);
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[NEXORA Layout] Failed loading layout: {ex.Message}");
                return false;
            }
        }

        public static void DeleteSavedLayout(string folder = null)
        {
            try
            {
                string path = GetLayoutPath(folder);
                if (File.Exists(path)) File.Delete(path);
            }
            catch { }
        }

        /// <summary>
        /// Aligns dragged window smoothly onto canonical horizontal rows and alongside nearby siblings.
        /// </summary>
        public static bool TrySnapWindowPose(SpatialWindow active, IEnumerable<SpatialWindow> siblings)
        {
            if (active == null || !NexoraTheme.DefaultWindowSnap) return false;

            Vector3 pos = active.TargetLocalPos;
            bool snapped = false;

            // 1. Snap vertical Y toward canonical ergonomic eye level (0.05m) or upper/lower shelf
            float[] shelfY = { -0.04f, 0.05f, 0.16f };
            for (int i = 0; i < shelfY.Length; i++)
            {
                if (Mathf.Abs(pos.y - shelfY[i]) < 0.045f)
                {
                    pos.y = shelfY[i];
                    snapped = true;
                    break;
                }
            }

            // 2. Snap beside nearby open sibling windows if dragged close horizontally
            if (siblings != null)
            {
                foreach (var other in siblings)
                {
                    if (other == null || other == active || !other.IsOpen) continue;
                    Vector3 oPos = other.TargetLocalPos;
                    if (Mathf.Abs(pos.y - oPos.y) < 0.09f)
                    {
                        pos.y = oPos.y;
                        float dx = pos.x - oPos.x;
                        if (Mathf.Abs(dx) > 0.30f && Mathf.Abs(dx) < 0.78f)
                        {
                            float sign = Mathf.Sign(dx);
                            float desiredGap = 0.62f;
                            if (Mathf.Abs(Mathf.Abs(dx) - desiredGap) < 0.10f)
                            {
                                pos.x = oPos.x + sign * desiredGap;
                                pos.z = oPos.z - 0.03f;
                                snapped = true;
                                break;
                            }
                        }
                    }
                }
            }

            if (snapped)
            {
                Vector3 toUser = new Vector3(pos.x, pos.y * 0.15f, pos.z + 1.45f);
                Quaternion rot = toUser.sqrMagnitude > 0.001f ? Quaternion.LookRotation(toUser.normalized, Vector3.up) : active.TargetLocalRot;
                active.SetPoseDirect(pos, rot, active.UserScale, active.State, "Snapped");
            }
            return snapped;
        }

        /// <summary>
        /// Automatically arranges all open windows in an ergonomic overlap-free curved Vision grid.
        /// </summary>
        public static int ApplySmartGridArrangement(IEnumerable<SpatialWindow> allWindows)
        {
            if (allWindows == null) return 0;
            var openList = new List<SpatialWindow>();
            foreach (var w in allWindows)
            {
                if (w != null && w.IsOpen) openList.Add(w);
            }
            if (openList.Count == 0) return 0;

            // Keep center Media first if open so anchor slot sits dead center
            openList.Sort((a, b) =>
            {
                if (a.WindowId == "media") return -1;
                if (b.WindowId == "media") return 1;
                return string.CompareOrdinal(a.WindowId, b.WindowId);
            });

            int count = openList.Count;
            int cols = count <= 3 ? count : 3;
            int rows = Mathf.CeilToInt(count / (float)cols);

            for (int i = 0; i < count; i++)
            {
                int row = i / cols;
                int col = i % cols;
                int colsInRow = (row == rows - 1 && count % cols != 0) ? (count % cols) : cols;
                float normX = colsInRow > 1 ? (col / (float)(colsInRow - 1)) * 2f - 1f : 0f;

                float spanX = colsInRow == 1 ? 0f : (colsInRow == 2 ? 0.38f : 0.62f);
                float x = normX * spanX;
                float y = rows == 1 ? 0.05f : (row == 0 ? 0.16f : -0.11f);
                float z = -Mathf.Abs(normX) * 0.16f - (row * 0.04f);

                Vector3 localPos = new Vector3(x, y, z);
                Vector3 lookDir = new Vector3(x, y * 0.12f, z + 1.45f);
                Quaternion rot = Quaternion.LookRotation(lookDir.normalized, Vector3.up);
                float targetScale = count > 3 ? 0.84f : 0.96f;
                openList[i].SetPoseDirect(localPos, rot, targetScale, SpatialWindowState.Open, "Aligned");
            }
            return count;
        }
    }
}
