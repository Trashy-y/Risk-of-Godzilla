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
        var pixels = new Color32[PaintSize * PaintSize];
        for (int y = 0; y < PaintSize; y++)
        for (int x = 0; x < PaintSize; x++)
        {
            float tone = x / (PaintSize - 1f);
            float exposure = y / (PaintSize - 1f);
            pixels[y * PaintSize + x] = dorsal
                ? Color.Lerp(new Color32(30, 32, 30, 255), new Color32(139, 133, 116, 255), exposure)
                : HideColor(tone, exposure);
        }
        return Texture(dorsal ? "Weathered dorsal bone" : "Charcoal scales and ash-brown throat", pixels, false);
    }

    private static Color HideColor(float tone, float exposure) => tone switch
    {
        > 0.957f => Color.Lerp(new Color32(12, 9, 9, 255), new Color32(43, 27, 25, 255), exposure),
        > 0.902f => Color.Lerp(new Color32(39, 22, 24, 255), new Color32(102, 64, 63, 255), exposure),
        > 0.82f => Color.Lerp(new Color32(113, 68, 23, 255), new Color32(197, 138, 49, 255), exposure),
        > 0.73f => Color.Lerp(new Color32(77, 68, 55, 255), new Color32(165, 149, 120, 255), exposure),
        _ => Color.Lerp(Color.Lerp(new Color32(31, 33, 31, 255), new Color32(118, 122, 113, 255), exposure),
            Color.Lerp(new Color32(47, 41, 34, 255), new Color32(143, 122, 95, 255), exposure), tone)
    };

    internal static bool IsFace(Vector3 p) => p.y < -2.5f && p.z > 9.5f;

    private static Color FaceColor(Vector3 p, Vector3 normal, Vector2 paint)
    {
        Color hide = HideColor(paint.x, paint.y);
        float feather = (1f - Fade(-6.2f, -2.7f, p.y)) * Fade(10.2f, 12.3f, p.z);
        if (feather <= 0f)
            return hide;

        float grain = Grain(p, 1.6f);
        Color skin = hide * Mathf.Lerp(0.79f, 1.18f, grain);
        float rightSocket = Patch(p, new Vector3(5.52f, -11.62f, 18.26f), new Vector3(0.75f, 1.02f, 0.51f));
        float leftSocket = Patch(p, new Vector3(0.90f, -12.58f, 18.65f), new Vector3(0.77f, 0.96f, 0.51f));
        skin = Color.Lerp(skin, new Color32(26, 23, 20, 255), Mathf.Max(rightSocket, leftSocket) * 0.94f);
        float rightIris = Patch(p, new Vector3(5.52f, -11.80f, 18.31f), new Vector3(0.59f, 0.54f, 0.27f));
        float leftIris = Patch(p, new Vector3(0.87f, -12.72f, 18.65f), new Vector3(0.61f, 0.48f, 0.27f));
        var amber = Color.Lerp(new Color32(113, 67, 18, 255), new Color32(216, 148, 52, 255), grain);
        skin = Color.Lerp(skin, amber, Mathf.Max(rightIris, leftIris));
        float pupil = Mathf.Max(
            Patch(p, new Vector3(5.52f, -11.99f, 18.33f), new Vector3(0.53f, 0.18f, 0.24f)),
            Patch(p, new Vector3(0.93f, -12.92f, 18.67f), new Vector3(0.52f, 0.17f, 0.22f)));
        skin = Color.Lerp(skin, new Color32(17, 15, 13, 255), pupil);

        float nostril = Mathf.Max(
            Patch(p, new Vector3(5.15f, -14.66f, 18.07f), new Vector3(0.49f, 0.68f, 0.30f)),
            Patch(p, new Vector3(2.25f, -14.61f, 18.06f), new Vector3(0.55f, 0.62f, 0.31f)));
        skin = Color.Lerp(skin, new Color32(24, 21, 19, 255), nostril * 0.9f);

        // Follow the inward-facing surfaces inside the sculpted mouth.
        float jawCenter = 2.65f - (p.y + 11f) * 0.20f;
        float offCenter = Mathf.Abs(p.x - jawCenter);
        float mouthDepth = (1f - Fade(-5.5f, -3.25f, p.y)) * Fade(12.15f, 13.4f, p.z)
            * (1f - Fade(16.0f, 17.0f, p.z));
        float aboveJaw = Fade(0.10f, 0.61f, normal.y);
        float belowSnout = Fade(0.16f, 0.68f, -normal.y) * Fade(14.8f, 15.66f, p.z);
        float flesh = mouthDepth * Mathf.Max(aboveJaw, belowSnout) * (1f - Fade(2.35f, 3.6f, offCenter));
        Color gums = Color.Lerp(new Color32(61, 30, 30, 255), new Color32(101, 55, 52, 255), grain);
        skin = Color.Lerp(skin, gums, flesh);
        float tongue = flesh * aboveJaw * (1f - Fade(1.02f, 1.58f, offCenter))
            * Fade(-11.7f, -10.5f, p.y) * (1f - Fade(15.6f, 16.25f, p.z));
        skin = Color.Lerp(skin, new Color32(124, 70, 65, 255), tongue);
        float enamel = mouthDepth * Mathf.Max(belowSnout, aboveJaw * 0.72f) *
            Fade(1.24f, 1.80f, offCenter) * (1f - Fade(2.10f, 2.68f, offCenter));
        enamel *= Fade(0.12f, 0.72f, Mathf.Cos((p.y + offCenter * 0.33f) * 7.8f));
        skin = Color.Lerp(skin, Color.Lerp(new Color32(139, 116, 79, 255), new Color32(202, 185, 146, 255), grain),
            enamel * 0.94f);
        skin.a = 1f;
        return Color.Lerp(hide, skin, feather);
    }

    private static float Patch(Vector3 p, Vector3 center, Vector3 radius)
    {
        Vector3 delta = p - center;
        delta = new Vector3(delta.x / radius.x, delta.y / radius.y, delta.z / radius.z);
        return 1f - Fade(0.15f, 1f, delta.sqrMagnitude);
    }

    internal static Texture2D FaceTexture(List<int> triangles, Vector3[] source, Vector3[] normals, Vector2[] paint,
        out Vector2[] uv)
    {
        // Padded tiles keep each facial triangle's colors isolated at its edges.
        const int tile = 8;
        const float span = 4f;
        int columns = Mathf.CeilToInt(Mathf.Sqrt(triangles.Count / 3f));
        int size = columns * tile;
        var pixels = new Color32[size * size];
        var colors = new Dictionary<int, Color>();
        uv = new Vector2[triangles.Count];
        for (int i = 0; i < triangles.Count; i += 3)
        {
            int tileIndex = i / 3;
            int x = tileIndex % columns * tile, y = tileIndex / columns * tile;
            Color a = ColorAt(triangles[i]), b = ColorAt(triangles[i + 1]), c = ColorAt(triangles[i + 2]);
            uv[i] = new Vector2(x + 1.5f, y + 1.5f) / size;
            uv[i + 1] = new Vector2(x + 1.5f + span, y + 1.5f) / size;
            uv[i + 2] = new Vector2(x + 1.5f, y + 1.5f + span) / size;
            for (int py = 0; py < tile; py++)
            for (int px = 0; px < tile; px++)
            {
                float s = Mathf.Max(0f, (px - 1f) / span), t = Mathf.Max(0f, (py - 1f) / span);
                float total = Mathf.Max(1f, s + t);
                pixels[(y + py) * size + x + px] = a * (1f - (s + t) / total) + b * (s / total) + c * (t / total);
            }
        }
        return Texture("Godzilla 2014 facial paint", pixels, false, size);

        Color ColorAt(int index)
        {
            if (!colors.TryGetValue(index, out Color result))
                colors[index] = result = FaceColor(source[index], normals[index], paint[index]);
            return result;
        }
    }

    internal static Texture2D EmissionTexture()
    {
        if (emission)
            return emission;

        var pixels = new Color32[PaintSize * PaintSize];
        for (int y = 0; y < PaintSize; y++)
        {
            float exposed = Fade(0.24f, 0.76f, y / (PaintSize - 1f));
            for (int x = 0; x < PaintSize; x++)
            {
                float crest = Fade(0.07f, 0.90f, x / (PaintSize - 1f));
                byte intensity = (byte)Mathf.RoundToInt(255f * crest * Mathf.Lerp(0.08f, 1f, exposed));
                pixels[y * PaintSize + x] = new Color32(intensity, intensity, intensity, 255);
            }
        }
        emission = Texture("Dorsal plate emission mask", pixels, true);
        return emission;
    }

    private static Texture2D Texture(string name, Color32[] pixels, bool linear, int size = PaintSize)
    {
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false, linear)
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
