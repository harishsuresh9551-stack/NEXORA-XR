using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using TMPro;
using Nexora.Core;
using Nexora.UI;

namespace Nexora.Apps
{
    public static class SimpleObjParser
    {
        public static Mesh ParseObjToMesh(string objContent, string meshName = "ImportedObj")
        {
            if (string.IsNullOrWhiteSpace(objContent)) return null;
            var rawVerts = new List<Vector3>(256);
            var triangles = new List<int>(512);

            using (var reader = new StringReader(objContent))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    line = line.Trim();
                    if (line.Length < 3 || line[0] == '#') continue;
                    if (line.StartsWith("v ", StringComparison.Ordinal))
                    {
                        var parts = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                        if (parts.Length >= 4 &&
                            float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float x) &&
                            float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float y) &&
                            float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float z))
                        {
                            rawVerts.Add(new Vector3(x, y, z));
                        }
                    }
                    else if (line.StartsWith("f ", StringComparison.Ordinal))
                    {
                        var parts = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                        if (parts.Length < 4) continue;
                        int[] faceIdx = new int[parts.Length - 1];
                        bool ok = true;
                        for (int i = 1; i < parts.Length; i++)
                        {
                            string tok = parts[i].Split('/')[0];
                            if (!int.TryParse(tok, NumberStyles.Integer, CultureInfo.InvariantCulture, out int idx)) { ok = false; break; }
                            faceIdx[i - 1] = idx > 0 ? idx - 1 : rawVerts.Count + idx;
                        }
                        if (!ok) continue;
                        for (int t = 1; t < faceIdx.Length - 1; t++)
                        {
                            int a = faceIdx[0], b = faceIdx[t], c = faceIdx[t + 1];
                            if (a >= 0 && b >= 0 && c >= 0 && a < rawVerts.Count && b < rawVerts.Count && c < rawVerts.Count)
                            {
                                triangles.Add(a);
                                triangles.Add(b);
                                triangles.Add(c);
                            }
                        }
                    }
                }
            }

            if (rawVerts.Count < 3 || triangles.Count < 3) return null;

            // Normalize center and uniform scale cleanly to ~0.9m bounding size
            Bounds bounds = new Bounds(rawVerts[0], Vector3.zero);
            for (int i = 1; i < rawVerts.Count; i++) bounds.Encapsulate(rawVerts[i]);
            float maxExt = Mathf.Max(0.001f, Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z)));
            float normScale = 0.95f / maxExt;
            Vector3 center = bounds.center;
            for (int i = 0; i < rawVerts.Count; i++) rawVerts[i] = (rawVerts[i] - center) * normScale;

            var mesh = new Mesh { name = meshName };
            if (rawVerts.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(rawVerts);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
    public sealed class ModelOrbitTouchSurface : MonoBehaviour, IDragHandler
    {
        public Action<Vector2> Dragged;
        public void OnDrag(PointerEventData eventData) => Dragged?.Invoke(eventData.delta);
    }

    /// <summary>
    /// Interactive 3D Spatial Model Viewer with dedicated depth-buffered offscreen studio stage,
    /// one-finger touch orbit, auto-rotate, material palette, zoom, and one-tap spawning directly into the AR room.
    /// </summary>
    public sealed class ModelViewerApp : MonoBehaviour
    {
        private readonly List<GameObject> _stageModels = new List<GameObject>();
        private readonly List<GameObject> _spawnedRoomModels = new List<GameObject>();
        private readonly List<Material> _materials = new List<Material>();

        private Camera _stageCamera;
        private RenderTexture _stageRt;
        private Transform _stageRoot;
        private Transform _modelPivot;
        private Transform _arHub;
        private TextMeshProUGUI _modelNameText;
        private TextMeshProUGUI _autoLabel;

        private int _modelIndex;
        private bool _autoRotate = true;
        private bool _wireframeEnabled;
        private float _cameraDist = 2.6f;
        private Color _activeAccent = NexoraTheme.AccentCyan;
        private TextMeshProUGUI _wireLabel;
        private readonly List<GameObject> _wireOverlays = new List<GameObject>();
        private readonly List<Mesh> _wireMeshes = new List<Mesh>();
        private Material _wireMaterial;

        public void BuildUI(RectTransform contentRoot, ProceduralGlassSprites sprites, NexoraAudioSynth audio, Transform arHub)
        {
            _arHub = arHub;
            BuildOffscreenStudio();

            // 3D Stage Viewport
            var stage = WindowChromeFactory.CreateUIObject("ModelViewport", contentRoot);
            WindowChromeFactory.StretchFull(stage, new Vector2(6f, 66f), new Vector2(-6f, -6f));
            var stageBg = stage.AddComponent<UnityEngine.UI.Image>();
            stageBg.sprite = sprites.GlassPanel;
            stageBg.type = UnityEngine.UI.Image.Type.Sliced;
            stageBg.color = new Color(0.03f, 0.05f, 0.11f, 0.92f);
            stageBg.raycastTarget = false;

            var rawGo = WindowChromeFactory.CreateUIObject("ModelRaw", stage.transform);
            WindowChromeFactory.StretchFull(rawGo, new Vector2(6f, 6f), new Vector2(-6f, -6f));
            var raw = rawGo.AddComponent<RawImage>();
            raw.texture = _stageRt;
            raw.raycastTarget = true;

            var orbit = rawGo.AddComponent<ModelOrbitTouchSurface>();
            orbit.Dragged = delta =>
            {
                if (_modelPivot != null)
                {
                    _modelPivot.Rotate(Vector3.up, -delta.x * 0.45f, Space.World);
                    _modelPivot.Rotate(Vector3.right, delta.y * 0.35f, Space.World);
                }
            };

            _modelNameText = WindowChromeFactory.CreateTMP("ModelLabel", stage.transform, "Quantum Core · Drag to Orbit", 15, FontStyles.Bold, NexoraTheme.TextPrimary, TextAlignmentOptions.TopLeft);
            WindowChromeFactory.StretchFull(_modelNameText.gameObject, new Vector2(16f, 12f), new Vector2(-16f, -12f));
            _modelNameText.raycastTarget = false;

            // Controls Bar
            var row = WindowChromeFactory.CreateUIObject("ModelControls", contentRoot);
            var rRect = row.GetComponent<RectTransform>();
            rRect.anchorMin = new Vector2(0f, 0f);
            rRect.anchorMax = new Vector2(1f, 0f);
            rRect.pivot = new Vector2(0.5f, 0f);
            rRect.offsetMin = new Vector2(6f, 6f);
            rRect.offsetMax = new Vector2(-6f, 58f);
            var h = row.AddComponent<HorizontalLayoutGroup>();
            h.spacing = 6f;
            h.childControlWidth = true;
            h.childControlHeight = true;
            h.childForceExpandWidth = true;
            h.childForceExpandHeight = true;

            WindowChromeFactory.CreateGlassButton(row.transform, sprites, audio, "PrevModel", "<<", NexoraTheme.ButtonNormal, 13, () => SelectModel(_modelIndex - 1), singleLineAutoSize: true);
            WindowChromeFactory.CreateGlassButton(row.transform, sprites, audio, "NextModel", ">>", NexoraTheme.ButtonNormal, 13, () => SelectModel(_modelIndex + 1), singleLineAutoSize: true);
            var autoBtn = WindowChromeFactory.CreateGlassButton(row.transform, sprites, audio, "AutoOrbit", "Orbit ON", NexoraTheme.ButtonNormal, 12, ToggleAutoRotate, singleLineAutoSize: true);
            _autoLabel = autoBtn.GetComponentInChildren<TextMeshProUGUI>();
            WindowChromeFactory.CreateGlassButton(row.transform, sprites, audio, "ZoomIn3D", "+", NexoraTheme.ButtonNormal, 14, () => AdjustCamDistance(-0.35f), singleLineAutoSize: true);
            WindowChromeFactory.CreateGlassButton(row.transform, sprites, audio, "ZoomOut3D", "-", NexoraTheme.ButtonNormal, 14, () => AdjustCamDistance(0.35f), singleLineAutoSize: true);
            var wireBtn = WindowChromeFactory.CreateGlassButton(row.transform, sprites, audio, "WireBtn", "Wire OFF", NexoraTheme.ButtonNormal, 12, ToggleWireframe, singleLineAutoSize: true);
            _wireLabel = wireBtn.GetComponentInChildren<TextMeshProUGUI>();
            WindowChromeFactory.CreateGlassButton(row.transform, sprites, audio, "Tint3D", "Tint", NexoraTheme.ButtonNormal, 12, CycleMaterialTint, singleLineAutoSize: true);
            WindowChromeFactory.CreateGlassButton(row.transform, sprites, audio, "LoadObjBtn", "Load OBJ", NexoraTheme.ButtonNormal, 12, PickOrScanObjModels, singleLineAutoSize: true);
            WindowChromeFactory.CreateGlassButton(row.transform, sprites, audio, "SpawnAR", "Place AR", new Color(0.18f, 0.56f, 0.48f, 0.92f), 12, SpawnCurrentModelInRoom, singleLineAutoSize: true);

            SelectModel(0);
        }

        private void Update()
        {
            if (_stageCamera == null || _modelPivot == null) return;
            if (_autoRotate)
            {
                _modelPivot.Rotate(Vector3.up, 26f * Time.unscaledDeltaTime, Space.World);
            }
            _stageCamera.transform.localPosition = new Vector3(0f, 0.35f, -_cameraDist);
            _stageCamera.transform.LookAt(_modelPivot.position);
            _stageCamera.Render();
        }

        private void BuildOffscreenStudio()
        {
            _stageRt = new RenderTexture(768, 512, 24, RenderTextureFormat.ARGB32) { antiAliasing = 2 };
            _stageRt.Create();

            var stageObj = new GameObject("NexoraModelStudioStage");
            stageObj.transform.position = new Vector3(0f, -95f, 0f);
            _stageRoot = stageObj.transform;

            var camGo = new GameObject("ModelStudioCamera", typeof(Camera));
            camGo.transform.SetParent(_stageRoot, false);
            _stageCamera = camGo.GetComponent<Camera>();
            _stageCamera.clearFlags = CameraClearFlags.SolidColor;
            _stageCamera.backgroundColor = new Color(0.03f, 0.05f, 0.11f, 1f);
            _stageCamera.targetTexture = _stageRt;
            _stageCamera.enabled = false;
            _stageCamera.fieldOfView = 38f;
            _stageCamera.nearClipPlane = 0.1f;
            _stageCamera.farClipPlane = 20f;

            var lightGo = new GameObject("StudioLight", typeof(Light));
            lightGo.transform.SetParent(_stageRoot, false);
            lightGo.transform.rotation = Quaternion.Euler(38f, -30f, 0f);
            var l = lightGo.GetComponent<Light>();
            l.type = LightType.Directional;
            l.intensity = 1.6f;

            var pivotGo = new GameObject("ModelPivot");
            pivotGo.transform.SetParent(_stageRoot, false);
            _modelPivot = pivotGo.transform;

            _stageModels.Add(CreateAssemblyModel("Quantum Core", _modelPivot, 0));
            _stageModels.Add(CreateAssemblyModel("Orbital Explorer", _modelPivot, 1));
            _stageModels.Add(CreateAssemblyModel("Reactor Prism", _modelPivot, 2));
            _stageModels.Add(CreateAssemblyModel("Spatial Gimbal", _modelPivot, 3));
            ScanLocalObjFolder(Application.persistentDataPath);
            RebuildWireframeOverlays();
        }

        public void ToggleWireframe()
        {
            _wireframeEnabled = !_wireframeEnabled;
            if (_wireLabel != null) _wireLabel.text = _wireframeEnabled ? "Wire ON" : "Wire OFF";
            foreach (var w in _wireOverlays)
            {
                if (w != null) w.SetActive(_wireframeEnabled);
            }
        }

        private void PickOrScanObjModels()
        {
            if (AndroidSystemBridge.Instance.IsNativePickerSupported)
            {
                AndroidSystemBridge.Instance.OpenSystemFilePicker("*/*", path =>
                {
                    if (!string.IsNullOrEmpty(path) && File.Exists(path) && Path.GetExtension(path).Equals(".obj", StringComparison.OrdinalIgnoreCase))
                    {
                        TryLoadObjFile(path);
                    }
                });
            }
            else
            {
                ScanLocalObjFolder(Application.persistentDataPath);
            }
        }

        private void ScanLocalObjFolder(string folder)
        {
            try
            {
                if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return;
                foreach (string f in Directory.GetFiles(folder, "*.obj"))
                {
                    TryLoadObjFile(f);
                }
            }
            catch { }
        }

        public bool TryLoadObjFile(string filePath)
        {
            try
            {
                string txt = File.ReadAllText(filePath);
                string title = Path.GetFileNameWithoutExtension(filePath);
                Mesh parsed = SimpleObjParser.ParseObjToMesh(txt, title);
                if (parsed == null) return false;

                var root = new GameObject(title);
                root.transform.SetParent(_modelPivot, false);
                var mf = root.AddComponent<MeshFilter>();
                mf.sharedMesh = parsed;
                var mr = root.AddComponent<MeshRenderer>();
                var mat = CreateLitMaterial(_activeAccent);
                _materials.Add(mat);
                mr.sharedMaterial = mat;
                _stageModels.Add(root);
                RebuildWireframeOverlays();
                SelectModel(_stageModels.Count - 1);
                return true;
            }
            catch { return false; }
        }

        private void RebuildWireframeOverlays()
        {
            foreach (var wo in _wireOverlays) if (wo != null) Destroy(wo);
            _wireOverlays.Clear();
            foreach (var wm in _wireMeshes) if (wm != null) Destroy(wm);
            _wireMeshes.Clear();
            if (_wireMaterial == null)
            {
                var sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
                _wireMaterial = new Material(sh);
                if (_wireMaterial.HasProperty("_BaseColor")) _wireMaterial.SetColor("_BaseColor", NexoraTheme.AccentCyan);
                if (_wireMaterial.HasProperty("_Color")) _wireMaterial.SetColor("_Color", NexoraTheme.AccentCyan);
            }

            foreach (var modelRoot in _stageModels)
            {
                if (modelRoot == null) continue;
                var wireParent = new GameObject("WireOverlay");
                wireParent.transform.SetParent(modelRoot.transform, false);
                wireParent.SetActive(_wireframeEnabled);
                _wireOverlays.Add(wireParent);

                foreach (var mf in modelRoot.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (mf.gameObject == wireParent || mf.sharedMesh == null) continue;
                    Mesh src = mf.sharedMesh;
                    int[] tris = src.triangles;
                    int[] lines = new int[tris.Length * 2];
                    for (int t = 0; t < tris.Length; t += 3)
                    {
                        int o = t * 2;
                        lines[o] = tris[t]; lines[o + 1] = tris[t + 1];
                        lines[o + 2] = tris[t + 1]; lines[o + 3] = tris[t + 2];
                        lines[o + 4] = tris[t + 2]; lines[o + 5] = tris[t];
                    }
                    var lineMesh = new Mesh
                    {
                        indexFormat = src.indexFormat,
                        vertices = src.vertices
                    };
                    lineMesh.SetIndices(lines, MeshTopology.Lines, 0);
                    _wireMeshes.Add(lineMesh);

                    var child = new GameObject("WireChild");
                    child.transform.SetParent(wireParent.transform, false);
                    child.transform.localPosition = mf.transform.localPosition;
                    child.transform.localRotation = mf.transform.localRotation;
                    child.transform.localScale = mf.transform.localScale * 1.008f;
                    child.AddComponent<MeshFilter>().sharedMesh = lineMesh;
                    child.AddComponent<MeshRenderer>().sharedMaterial = _wireMaterial;
                }
            }
        }

        private GameObject CreateAssemblyModel(string title, Transform parent, int kind)
        {
            var root = new GameObject(title);
            root.transform.SetParent(parent, false);

            var primaryMat = CreateLitMaterial(_activeAccent);
            var darkMat = CreateLitMaterial(new Color(0.14f, 0.18f, 0.30f, 1f));
            _materials.Add(primaryMat);
            _materials.Add(darkMat);

            if (kind == 0)
            {
                AddPrimitive(root.transform, PrimitiveType.Sphere, Vector3.zero, Vector3.zero, Vector3.one * 0.55f, primaryMat);
                AddPrimitive(root.transform, PrimitiveType.Cube, Vector3.zero, new Vector3(35f, 45f, 20f), new Vector3(0.85f, 0.08f, 0.85f), darkMat);
                AddPrimitive(root.transform, PrimitiveType.Cube, Vector3.zero, new Vector3(-35f, -45f, 15f), new Vector3(0.95f, 0.07f, 0.95f), primaryMat);
            }
            else if (kind == 1)
            {
                AddPrimitive(root.transform, PrimitiveType.Cylinder, Vector3.zero, new Vector3(0f, 0f, 90f), new Vector3(0.32f, 0.45f, 0.32f), darkMat);
                AddPrimitive(root.transform, PrimitiveType.Cube, new Vector3(0f, 0f, 0.72f), Vector3.zero, new Vector3(0.45f, 0.04f, 0.85f), primaryMat);
                AddPrimitive(root.transform, PrimitiveType.Cube, new Vector3(0f, 0f, -0.72f), Vector3.zero, new Vector3(0.45f, 0.04f, 0.85f), primaryMat);
                AddPrimitive(root.transform, PrimitiveType.Sphere, new Vector3(0.42f, 0f, 0f), Vector3.zero, Vector3.one * 0.25f, primaryMat);
            }
            else if (kind == 2)
            {
                AddPrimitive(root.transform, PrimitiveType.Cube, Vector3.zero, new Vector3(45f, 45f, 0f), Vector3.one * 0.56f, primaryMat);
                AddPrimitive(root.transform, PrimitiveType.Capsule, new Vector3(0f, 0.42f, 0f), Vector3.zero, new Vector3(0.18f, 0.3f, 0.18f), darkMat);
                AddPrimitive(root.transform, PrimitiveType.Capsule, new Vector3(0f, -0.42f, 0f), Vector3.zero, new Vector3(0.18f, 0.3f, 0.18f), darkMat);
            }
            else
            {
                AddPrimitive(root.transform, PrimitiveType.Sphere, Vector3.zero, Vector3.zero, Vector3.one * 0.34f, primaryMat);
                for (int i = 0; i < 4; i++)
                {
                    float angle = i * 90f * Mathf.Deg2Rad;
                    AddPrimitive(root.transform, PrimitiveType.Sphere, new Vector3(Mathf.Cos(angle) * 0.62f, Mathf.Sin(angle) * 0.22f, Mathf.Sin(angle) * 0.62f), Vector3.zero, Vector3.one * 0.16f, darkMat);
                }
            }

            return root;
        }

        private static void AddPrimitive(Transform parent, PrimitiveType type, Vector3 pos, Vector3 euler, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            var col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(euler);
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
        }

        private static Material CreateLitMaterial(Color c)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var mat = new Material(shader);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", c);
            return mat;
        }

        public void SelectModel(int index)
        {
            if (_stageModels.Count == 0) return;
            _modelIndex = (index + _stageModels.Count) % _stageModels.Count;
            for (int i = 0; i < _stageModels.Count; i++) _stageModels[i].SetActive(i == _modelIndex);
            if (_modelNameText != null) _modelNameText.text = $"{_stageModels[_modelIndex].name} · Drag to Orbit";
        }

        private void ToggleAutoRotate()
        {
            _autoRotate = !_autoRotate;
            if (_autoLabel != null) _autoLabel.text = _autoRotate ? "Orbit ON" : "Orbit OFF";
        }

        private void AdjustCamDistance(float delta) => _cameraDist = Mathf.Clamp(_cameraDist + delta, 1.4f, 4.5f);

        private void CycleMaterialTint()
        {
            Color[] colors = { NexoraTheme.AccentCyan, NexoraTheme.AccentPurple, NexoraTheme.AccentEmerald, NexoraTheme.AccentAmber };
            int next = (Array.FindIndex(colors, c => c == _activeAccent) + 1) % colors.Length;
            _activeAccent = colors[Mathf.Max(0, next)];
            for (int i = 0; i < _materials.Count; i += 2)
            {
                if (_materials[i].HasProperty("_BaseColor")) _materials[i].SetColor("_BaseColor", _activeAccent);
                if (_materials[i].HasProperty("_Color")) _materials[i].SetColor("_Color", _activeAccent);
            }
        }

        public void SpawnCurrentModelInRoom()
        {
            if (_arHub == null || _stageModels.Count == 0) return;
            if (_spawnedRoomModels.Count >= 4)
            {
                Destroy(_spawnedRoomModels[0]);
                _spawnedRoomModels.RemoveAt(0);
            }

            var clone = Instantiate(_stageModels[_modelIndex], _arHub);
            clone.name = $"ARProp_{_stageModels[_modelIndex].name}";
            float offsetX = (_spawnedRoomModels.Count - 0.5f) * 0.28f;
            clone.transform.localPosition = new Vector3(offsetX, -0.24f, -0.32f);
            clone.transform.localScale = Vector3.one * 0.16f;
            clone.SetActive(true);
            _spawnedRoomModels.Add(clone);
        }

        private void OnDestroy()
        {
            foreach (var m in _materials) if (m != null) Destroy(m);
            foreach (var wm in _wireMeshes) if (wm != null) Destroy(wm);
            foreach (var s in _spawnedRoomModels) if (s != null) Destroy(s);
            if (_wireMaterial != null) Destroy(_wireMaterial);
            if (_stageRoot != null) Destroy(_stageRoot.gameObject);
            if (_stageRt != null)
            {
                _stageRt.Release();
                Destroy(_stageRt);
            }
        }
    }
}
