using UnityEngine;
using Nexora.Core;

namespace Nexora.Input
{
    /// <summary>
    /// Renders a stereoscopic 3D world-space fingertip cursor and optional translucent 21-joint
    /// hand skeletons in front of the headset cameras so left/right eyes fuse depth cleanly.
    /// Does not fabricate metric absolute hand depth from monocular landmarks; uses a comfortable
    /// 0.55m visual working plane for hand silhouettes and ray-hit depth for the pointer reticle.
    /// </summary>
    public sealed class HeadsetVirtualHandVisualizer : MonoBehaviour
    {
        private const float HandSkeletonWorkingDepth = 0.55f;

        private static readonly int[][] FingerChains =
        {
            new[] { 0, 1, 2, 3, 4 },       // Thumb
            new[] { 0, 5, 6, 7, 8 },       // Index
            new[] { 0, 9, 10, 11, 12 },    // Middle
            new[] { 0, 13, 14, 15, 16 },   // Ring
            new[] { 0, 17, 18, 19, 20 }    // Pinky
        };

        private sealed class HandVisualRig
        {
            public GameObject Root;
            public LineRenderer[] Chains;
            public GameObject[] TipBeads; // Wrist(0), Thumb(4), Index(8), Middle(12), Ring(16), Pinky(20)
            public Material LineMat;
            public Material BeadMat;
        }

        private GameObject _cursorRoot;
        private Renderer _cursorCoreRenderer;
        private Material _cursorCoreMat;
        private LineRenderer _cursorRingLine;
        private Material _cursorRingMat;

        private readonly HandVisualRig[] _hands = new HandVisualRig[2];

        public bool IsWorldCursorVisible => _cursorRoot != null && _cursorRoot.activeSelf;

        private void OnDestroy()
        {
            if (_cursorCoreMat != null) Destroy(_cursorCoreMat);
            if (_cursorRingMat != null) Destroy(_cursorRingMat);
            foreach (var h in _hands)
            {
                if (h == null) continue;
                if (h.LineMat != null) Destroy(h.LineMat);
                if (h.BeadMat != null) Destroy(h.BeadMat);
            }
        }

        public void HideAll()
        {
            if (_cursorRoot != null && _cursorRoot.activeSelf) _cursorRoot.SetActive(false);
            for (int i = 0; i < _hands.Length; i++)
            {
                if (_hands[i]?.Root != null && _hands[i].Root.activeSelf)
                {
                    _hands[i].Root.SetActive(false);
                }
            }
        }

        public void UpdateWorldCursor(Camera centerCam, Ray pointerRay, AirCursorState state, float hitDistance = -1f)
        {
            if (centerCam == null)
            {
                HideAll();
                return;
            }
            EnsureCursorCreated();

            float dist = hitDistance > 0.25f ? Mathf.Clamp(hitDistance - 0.015f, 0.35f, 4.5f) : 1.45f;
            Vector3 pos = pointerRay.origin + pointerRay.direction.normalized * dist;
            _cursorRoot.SetActive(true);
            _cursorRoot.transform.position = pos;
            _cursorRoot.transform.rotation = Quaternion.LookRotation(pos - centerCam.transform.position, centerCam.transform.up);

            float sizeFactor = Mathf.Clamp(dist / 1.45f, 0.55f, 2.1f);
            float stateScale = state switch
            {
                AirCursorState.Hover => 1.15f,
                AirCursorState.Selected => 0.78f,
                AirCursorState.Dragging => 0.90f,
                AirCursorState.Scrolling => 0.96f,
                AirCursorState.TrackingLost => 0.85f,
                _ => 1.0f
            };
            _cursorRoot.transform.localScale = Vector3.one * (sizeFactor * stateScale);

            Color col = state switch
            {
                AirCursorState.Hover => new Color(0.45f, 0.95f, 1.0f, 0.95f),
                AirCursorState.Selected => NexoraTheme.AccentEmerald,
                AirCursorState.Dragging => NexoraTheme.AccentPurple,
                AirCursorState.Scrolling => NexoraTheme.AccentAmber,
                AirCursorState.TrackingLost => NexoraTheme.AccentCoral,
                _ => NexoraTheme.AccentCyan
            };
            SetMatColor(_cursorCoreMat, state == AirCursorState.Selected ? Color.white : col);
            SetMatColor(_cursorRingMat, col);
        }

        public void UpdateVirtualHands(Camera centerCam, DualHandFrameData dual, bool showHands)
        {
            if (!showHands || centerCam == null || dual == null || dual.ActiveCount == 0)
            {
                for (int i = 0; i < _hands.Length; i++)
                {
                    if (_hands[i]?.Root != null && _hands[i].Root.activeSelf) _hands[i].Root.SetActive(false);
                }
                return;
            }

            for (int h = 0; h < 2; h++)
            {
                var lm = dual.Hands[h];
                if (lm == null || !lm.IsTracked)
                {
                    if (_hands[h]?.Root != null && _hands[h].Root.activeSelf) _hands[h].Root.SetActive(false);
                    continue;
                }

                EnsureHandRig(h);
                var rig = _hands[h];
                rig.Root.SetActive(true);

                // Project MediaPipe landmarks along center camera rays onto 0.55m visual plane + subtle local offset
                Vector3 ProjectLm(Vector3 norm)
                {
                    float vx = Mathf.Clamp01(norm.x);
                    float vy = Mathf.Clamp01(1f - norm.y);
                    Ray r = centerCam.ViewportPointToRay(new Vector3(vx, vy, 0f));
                    float zOff = Mathf.Clamp(norm.z * 0.25f, -0.08f, 0.08f);
                    return r.origin + r.direction.normalized * (HandSkeletonWorkingDepth + zOff);
                }

                for (int c = 0; c < FingerChains.Length; c++)
                {
                    int[] idx = FingerChains[c];
                    var lr = rig.Chains[c];
                    for (int k = 0; k < idx.Length; k++)
                    {
                        lr.SetPosition(k, ProjectLm(lm.NormalizedLandmarks[idx[k]]));
                    }
                }

                int[] tipIds = { 0, 4, 8, 12, 16, 20 };
                for (int b = 0; b < tipIds.Length; b++)
                {
                    rig.TipBeads[b].transform.position = ProjectLm(lm.NormalizedLandmarks[tipIds[b]]);
                }
            }
        }

        private void EnsureCursorCreated()
        {
            if (_cursorRoot != null) return;
            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");

            _cursorRoot = new GameObject("Headset3DCursor");
            _cursorRoot.transform.SetParent(transform, false);

            var bead = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            bead.name = "CoreOrb";
            bead.transform.SetParent(_cursorRoot.transform, false);
            bead.transform.localScale = Vector3.one * 0.012f;
            Destroy(bead.GetComponent<Collider>());
            _cursorCoreRenderer = bead.GetComponent<Renderer>();
            _cursorCoreMat = new Material(unlit);
            _cursorCoreRenderer.sharedMaterial = _cursorCoreMat;

            var ringGo = new GameObject("CursorHaloRing");
            ringGo.transform.SetParent(_cursorRoot.transform, false);
            _cursorRingLine = ringGo.AddComponent<LineRenderer>();
            _cursorRingLine.useWorldSpace = false;
            _cursorRingLine.loop = true;
            _cursorRingLine.widthMultiplier = 0.0032f;
            const int segs = 28;
            _cursorRingLine.positionCount = segs;
            for (int i = 0; i < segs; i++)
            {
                float a = (i / (float)segs) * Mathf.PI * 2f;
                _cursorRingLine.SetPosition(i, new Vector3(Mathf.Cos(a) * 0.022f, Mathf.Sin(a) * 0.022f, 0f));
            }
            _cursorRingMat = new Material(unlit);
            _cursorRingLine.sharedMaterial = _cursorRingMat;
        }

        private void EnsureHandRig(int index)
        {
            if (_hands[index] != null) return;
            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");

            var rig = new HandVisualRig
            {
                Root = new GameObject($"VirtualHandRig_{index}"),
                Chains = new LineRenderer[FingerChains.Length],
                TipBeads = new GameObject[6],
                LineMat = new Material(unlit),
                BeadMat = new Material(unlit)
            };
            rig.Root.transform.SetParent(transform, false);

            Color lineCol = index == 0 ? new Color(0.24f, 0.84f, 1f, 0.65f) : new Color(0.62f, 0.42f, 1f, 0.65f);
            SetMatColor(rig.LineMat, lineCol);
            SetMatColor(rig.BeadMat, new Color(0.85f, 0.96f, 1f, 0.88f));

            for (int c = 0; c < FingerChains.Length; c++)
            {
                var lineGo = new GameObject($"Finger_{c}");
                lineGo.transform.SetParent(rig.Root.transform, false);
                var lr = lineGo.AddComponent<LineRenderer>();
                lr.useWorldSpace = true;
                lr.positionCount = FingerChains[c].Length;
                lr.widthMultiplier = 0.0028f;
                lr.sharedMaterial = rig.LineMat;
                rig.Chains[c] = lr;
            }

            for (int b = 0; b < rig.TipBeads.Length; b++)
            {
                var sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                sphere.name = $"Joint_{b}";
                sphere.transform.SetParent(rig.Root.transform, false);
                sphere.transform.localScale = Vector3.one * (b == 2 ? 0.011f : 0.008f);
                Destroy(sphere.GetComponent<Collider>());
                sphere.GetComponent<Renderer>().sharedMaterial = rig.BeadMat;
                rig.TipBeads[b] = sphere;
            }
            _hands[index] = rig;
        }

        private static void SetMatColor(Material mat, Color col)
        {
            if (mat == null) return;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", col);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", col);
        }
    }
}
