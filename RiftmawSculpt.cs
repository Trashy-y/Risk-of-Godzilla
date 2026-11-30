using System.Collections.Generic;
using UnityEngine;

namespace Riftmaw;

internal static class RiftmawSculpt
{
    private const int PaintSize = 256;
    private static Texture2D emission;

    internal static Vector2[] PaintCoordinates(Vector3[] points, Vector3[] vertices, Vector3[] normals,
        List<int> body, List<int> dorsal, byte[] pigments)
    {
        var curvature = new float[points.Length];
        var counts = new int[points.Length];
        void Measure(int a, int b)
        {
            Vector3 span = vertices[b] - vertices[a];
            float value = Vector3.Dot(normals[b] - normals[a], span.normalized);
            curvature[a] += value;
            curvature[b] += value;
            counts[a]++;
            counts[b]++;
        }

        foreach (var group in new[] { body, dorsal })
            for (int i = 0; i < group.Count; i += 3)
            {
                Measure(group[i], group[i + 1]);
                Measure(group[i + 1], group[i + 2]);
                Measure(group[i + 2], group[i]);
            }

        var paint = new Vector2[points.Length];
        for (int i = 0; i < points.Length; i++)
        {
            Vector3 p = points[i];
            Vector3 n = normals[i];
            float fine = Grain(p, 0.66f);
            float mottling = Grain(p, 0.23f);
            float broad = Grain(p, 0.067f);
            float ridge = curvature[i] / Mathf.Max(1, counts[i]);
            float recess = Fade(0.025f, 0.24f, -ridge);
            float highEdge = Fade(0.026f, 0.29f, ridge);
            float exposure = 0.44f + 0.27f * highEdge - 0.27f * recess
                + (fine - 0.5f) * 0.18f + (mottling - 0.5f) * 0.31f + (broad - 0.5f) * 0.31f;
            exposure += n.y * 0.045f;
            float belly = Fade(0.15f, 0.75f, n.z) * (1f - Fade(8f, 15f, Mathf.Abs(p.x))) *
                (1f - Fade(9f, 22f, p.y)) * Fade(-38f, -25f, p.z) * (1f - Fade(4f, 11f, p.z));
            float throat = Fade(1f, 8f, p.z) * (1f - Fade(11f, 16f, p.z)) *
                Fade(0.3f, 0.95f, n.z) * (1f - Fade(2f, 6f, Mathf.Abs(p.x)));
            float flank = Fade(5f, 10f, Mathf.Abs(p.x)) * Fade(0.24f, 0.81f, Mathf.Abs(n.x))
                * Fade(-25f, -7f, p.z) * (1f - Fade(1f, 11f, p.z)) * (1f - Fade(10f, 18f, p.y));
            float underside = Mathf.Max(belly, throat * 0.85f) * 0.52f;
            exposure -= flank * recess * 0.12f;
            float tone = pigments[i] switch
            {
                1 => 0.77f,
                2 => 0.86f,
                3 => 0.98f,
                4 => 0.932f,
                _ => Mathf.Clamp(0.13f + underside + flank * 0.10f + (broad - 0.5f) * 0.30f
                    + (mottling - 0.5f) * 0.18f, 0f, 0.69f)
            };
            paint[i] = new Vector2(tone, Mathf.Clamp01(exposure));
        }
        return paint;
    }

    private static float Grain(Vector3 p, float scale)
    {
        p *= scale;
        return (Mathf.PerlinNoise(p.x + 13.2f, p.y + 40.5f) +
            Mathf.PerlinNoise(p.y + 23.7f, p.z + 51.3f) +
            Mathf.PerlinNoise(p.z + 31.1f, p.x + 62.5f)) / 3f;
    }

    private static float Fade(float min, float max, float value) =>
        Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(min, max, value));

    internal static Texture2D PaintTexture(bool dorsal)
    {
        Color dark = dorsal ? new Color32(30, 32, 30, 255) : new Color32(31, 33, 31, 255);
        Color light = dorsal ? new Color32(139, 133, 116, 255) : new Color32(118, 122, 113, 255);
        var pixels = new Color32[PaintSize * PaintSize];
        for (int y = 0; y < PaintSize; y++)
        for (int x = 0; x < PaintSize; x++)
        {
            float tone = x / (PaintSize - 1f);
            float exposure = y / (PaintSize - 1f);
            Color exposed = Color.Lerp(dark, light, exposure);
            if (!dorsal)
            {
                exposed = tone switch
                {
                    > 0.957f => Color.Lerp(new Color32(12, 9, 9, 255), new Color32(43, 27, 25, 255), exposure),
                    > 0.902f => Color.Lerp(new Color32(39, 22, 24, 255), new Color32(102, 64, 63, 255), exposure),
                    > 0.82f => Color.Lerp(new Color32(113, 68, 23, 255), new Color32(197, 138, 49, 255), exposure),
                    > 0.73f => Color.Lerp(new Color32(77, 68, 55, 255), new Color32(165, 149, 120, 255), exposure),
                    _ => Color.Lerp(exposed, Color.Lerp(new Color32(47, 41, 34, 255),
                        new Color32(143, 122, 95, 255), exposure), tone)
                };
            }
            pixels[y * PaintSize + x] = exposed;
        }
        return Texture(dorsal ? "Weathered dorsal bone" : "Charcoal scales and ash-brown throat", pixels, false);
    }

    internal static Texture2D EmissionTexture()
    {
        if (emission)
            return emission;

        var pixels = new Color32[PaintSize * PaintSize];
        for (int y = 0; y < PaintSize; y++)
        {
            float exposed = Fade(0.22f, 0.82f, y / (PaintSize - 1f));
            byte intensity = (byte)Mathf.RoundToInt(Mathf.Lerp(22f, 255f, exposed));
            for (int x = 0; x < PaintSize; x++)
                pixels[y * PaintSize + x] = new Color32(intensity, intensity, intensity, 255);
        }
        emission = Texture("Dorsal plate emission mask", pixels, true);
        return emission;
    }

    private static Texture2D Texture(string name, Color32[] pixels, bool linear)
    {
        var texture = new Texture2D(PaintSize, PaintSize, TextureFormat.RGBA32, false, linear)
        {
            name = name,
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return texture;
    }
}
