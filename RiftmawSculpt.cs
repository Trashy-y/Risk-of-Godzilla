using System.Collections.Generic;
using UnityEngine;

namespace Riftmaw;

internal static class RiftmawSculpt
{
    private const int PaintSize = 128;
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
            float fine = Grain(p, 0.31f);
            float broad = Grain(p, 0.077f);
            float ridge = Mathf.Clamp(curvature[i] / Mathf.Max(1, counts[i]) * 2.2f, -0.25f, 0.32f);
            float exposure = 0.49f + ridge + (fine - 0.5f) * 0.35f + (broad - 0.5f) * 0.50f;
            exposure += n.y * 0.065f;
            float belly = Fade(0.15f, 0.75f, n.z) * (1f - Fade(8f, 15f, Mathf.Abs(p.x))) *
                (1f - Fade(9f, 22f, p.y)) * Fade(-38f, -25f, p.z) * (1f - Fade(4f, 11f, p.z));
            float throat = Fade(1f, 8f, p.z) * (1f - Fade(11f, 16f, p.z)) *
                Fade(0.3f, 0.95f, n.z) * (1f - Fade(2f, 6f, Mathf.Abs(p.x)));
            float underside = Mathf.Max(belly, throat * 0.7f) * 0.55f;
            float tone = pigments[i] switch
            {
                1 => 0.77f,
                2 => 0.86f,
                3 => 0.98f,
                4 => 0.932f,
                _ => Mathf.Clamp(0.14f + underside + (broad - 0.5f) * 0.24f, 0f, 0.69f)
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
        Color dark = dorsal ? new Color32(44, 49, 47, 255) : new Color32(44, 48, 47, 255);
        Color light = dorsal ? new Color32(146, 145, 129, 255) : new Color32(122, 129, 125, 255);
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
                    > 0.82f => Color.Lerp(new Color32(102, 71, 27, 255), new Color32(190, 137, 48, 255), exposure),
                    > 0.73f => Color.Lerp(new Color32(82, 73, 57, 255), new Color32(150, 140, 114, 255), exposure),
                    _ => Color.Lerp(exposed, Color.Lerp(new Color32(53, 48, 41, 255),
                        new Color32(137, 121, 95, 255), exposure), tone)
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
