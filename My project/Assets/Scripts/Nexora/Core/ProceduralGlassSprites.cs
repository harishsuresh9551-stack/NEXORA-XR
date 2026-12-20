using System;
using UnityEngine;

namespace Nexora.Core
{
    /// <summary>
    /// Generates anti-aliased rounded glass 9-slice sprites and soft shadow halos at runtime once,
    /// avoiding bitmap bloat while delivering VisionOS / Meta Quest specular depth.
    /// </summary>
    public sealed class ProceduralGlassSprites : IDisposable
    {
        private readonly Texture2D _panelTex;
        private readonly Texture2D _pillTex;
        private readonly Texture2D _shadowTex;
        private readonly Texture2D _circleTex;
        private readonly Texture2D _outlineTex;

        public Sprite GlassPanel { get; }
        public Sprite GlassPill { get; }
        public Sprite SoftShadow { get; }
        public Sprite Circle { get; }
        public Sprite SpecularOutline { get; }

        public ProceduralGlassSprites()
        {
            _panelTex = CreateRoundedPanelTexture(64, 16, 1.5f, fillCenter: true, rimHighlight: true);
            _pillTex = CreateRoundedPanelTexture(64, 30, 1.5f, fillCenter: true, rimHighlight: true);
            _shadowTex = CreateShadowTexture(64, 18);
            _circleTex = CreateCircleTexture(48);
            _outlineTex = CreateRoundedPanelTexture(64, 16, 2.0f, fillCenter: false, rimHighlight: true);

            GlassPanel = CreateSlicedSprite(_panelTex, 20);
            GlassPill = CreateSlicedSprite(_pillTex, 30);
            SoftShadow = CreateSlicedSprite(_shadowTex, 22);
            Circle = Sprite.Create(_circleTex, new Rect(0, 0, _circleTex.width, _circleTex.height), new Vector2(0.5f, 0.5f), 100f);
            SpecularOutline = CreateSlicedSprite(_outlineTex, 20);
        }

        private static Sprite CreateSlicedSprite(Texture2D texture, float border)
        {
            return Sprite.Create(
                texture,
                new Rect(0, 0, texture.width, texture.height),
                new Vector2(0.5f, 0.5f),
                100f,
                0,
                SpriteMeshType.FullRect,
                new Vector4(border, border, border, border));
        }

        private static Texture2D CreateRoundedPanelTexture(int size, float radius, float borderThickness, bool fillCenter, bool rimHighlight)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                name = fillCenter ? "NexoraRoundedPanel" : "NexoraRoundedOutline"
            };

            float half = size * 0.5f;
            float innerHalf = half - 1.5f;
            Color32[] pixels = new Color32[size * size];

            for (int y = 0; y < size; y++)
            {
                float py = y + 0.5f - half;
                for (int x = 0; x < size; x++)
                {
                    float px = x + 0.5f - half;
                    float dist = RoundedBoxSdf(px, py, innerHalf - radius, radius);
                    float edgeAlpha = Mathf.Clamp01(0.5f - dist);

                    if (edgeAlpha <= 0.001f)
                    {
                        pixels[y * size + x] = new Color32(255, 255, 255, 0);
                        continue;
                    }

                    if (!fillCenter)
                    {
                        float innerAlpha = Mathf.Clamp01(0.5f - (dist + borderThickness));
                        float ringAlpha = Mathf.Clamp01(edgeAlpha - innerAlpha);
                        float topBias = rimHighlight ? Mathf.Lerp(0.45f, 1.0f, (y / (float)size)) : 0.8f;
                        pixels[y * size + x] = new Color(1f, 1f, 1f, ringAlpha * topBias);
                    }
                    else
                    {
                        float rim = rimHighlight ? Mathf.Clamp01(1f - Mathf.Abs(dist + 0.6f) / borderThickness) : 0f;
                        float grad = Mathf.Lerp(0.88f, 1.0f, y / (float)size);
                        float rgb = Mathf.Clamp01(grad + rim * 0.14f);
                        pixels[y * size + x] = new Color(rgb, rgb, rgb, edgeAlpha);
                    }
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return tex;
        }

        private static Texture2D CreateShadowTexture(int size, float radius)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                name = "NexoraSoftShadow"
            };

            float half = size * 0.5f;
            float boxHalf = half - 14f;
            Color32[] pixels = new Color32[size * size];

            for (int y = 0; y < size; y++)
            {
                float py = y + 0.5f - half;
                for (int x = 0; x < size; x++)
                {
                    float px = x + 0.5f - half;
                    float dist = RoundedBoxSdf(px, py, boxHalf - radius * 0.5f, radius * 0.5f);
                    float falloff = dist <= 0f ? 1f : Mathf.Exp(-dist * 0.28f) * Mathf.Clamp01(1f - dist / 14f);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, falloff);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return tex;
        }

        private static Texture2D CreateCircleTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                name = "NexoraCircle"
            };

            float half = size * 0.5f;
            float r = half - 1.5f;
            Color32[] pixels = new Color32[size * size];

            for (int y = 0; y < size; y++)
            {
                float py = y + 0.5f - half;
                for (int x = 0; x < size; x++)
                {
                    float px = x + 0.5f - half;
                    float alpha = Mathf.Clamp01(r - Mathf.Sqrt(px * px + py * py) + 0.5f);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return tex;
        }

        private static float RoundedBoxSdf(float px, float py, float halfExtent, float radius)
        {
            float qx = Mathf.Abs(px) - halfExtent;
            float qy = Mathf.Abs(py) - halfExtent;
            float outDist = Mathf.Sqrt(Mathf.Max(qx, 0f) * Mathf.Max(qx, 0f) + Mathf.Max(qy, 0f) * Mathf.Max(qy, 0f));
            float inDist = Mathf.Min(Mathf.Max(qx, qy), 0f);
            return outDist + inDist - radius;
        }

        public void Dispose()
        {
            DestroyTex(_panelTex);
            DestroyTex(_pillTex);
            DestroyTex(_shadowTex);
            DestroyTex(_circleTex);
            DestroyTex(_outlineTex);
        }

        private static void DestroyTex(Texture2D tex)
        {
            if (tex != null)
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(tex);
                else UnityEngine.Object.DestroyImmediate(tex);
            }
        }
    }
}
