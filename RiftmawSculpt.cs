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
            float exposure = 0.43f + 0.30f * highEdge - 0.30f * recess
                + (fine - 0.5f) * 0.25f + (mottling - 0.5f) * 0.27f + (broad - 0.5f) * 0.34f;
            exposure += n.y * 0.045f;
            float belly = Fade(0.15f, 0.75f, n.z) * (1f - Fade(8f, 15f, Mathf.Abs(p.x))) *
                (1f - Fade(9f, 22f, p.y)) * Fade(-38f, -25f, p.z) * (1f - Fade(4f, 11f, p.z));
            float throat = Fade(1f, 8f, p.z) * (1f - Fade(11f, 16f, p.z)) *
                Fade(0.3f, 0.95f, n.z) * (1f - Fade(2f, 6f, Mathf.Abs(p.x)));
            float flank = Fade(5f, 10f, Mathf.Abs(p.x)) * Fade(0.24f, 0.81f, Mathf.Abs(n.x))
                * Fade(-25f, -7f, p.z) * (1f - Fade(1f, 11f, p.z)) * (1f - Fade(10f, 18f, p.y));
            float underside = Mathf.Max(belly * 0.68f, throat) * 0.54f;
            float neckSide = Fade(2.6f, 5.2f, Mathf.Abs(p.x)) * (1f - Fade(8.3f, 11.4f, Mathf.Abs(p.x)))
                * Fade(-2f, 5f, p.z) * (1f - Fade(12.1f, 16f, p.z))
                * Fade(0.2f, 0.78f, Mathf.Abs(n.x)) * Fade(-9f, -3f, p.y) * (1f - Fade(3f, 9f, p.y));
            float folds = Mathf.Cos(1.95f * (p.y - p.z * 0.45f + 0.023f * p.x * p.x) + 2.1f * broad);
            exposure += neckSide * (0.075f * folds - 0.13f * recess) + throat * 0.07f;
            exposure -= flank * recess * 0.14f;
            float tone = pigments[i] switch
            {
                1 => 0.77f,
                2 => 0.86f,
                3 => 0.98f,
                4 => 0.932f,
                _ => Mathf.Clamp(0.095f + underside + flank * 0.095f + neckSide * 0.075f + (broad - 0.5f) * 0.30f
                    + (mottling - 0.5f) * 0.18f, 0f, 0.69f)
            };
            paint[i] = new Vector2(tone, Mathf.Clamp01(exposure));
        }
        return paint;
    }

    internal static void AddScaleRelief(Vector3[] points, Vector3[] normals)
    {
        // Sample in bind space so neighboring mesh parts share the same detail.
        const float step = 0.20f;
        Vector3 dx = Vector3.right * step, dy = Vector3.up * step, dz = Vector3.forward * step;
        for (int i = 0; i < points.Length; i++)
        {
            Vector3 p = points[i];
            float x = Relief(p + dx) - Relief(p - dx);
            float y = Relief(p + dy) - Relief(p - dy);
            float z = Relief(p + dz) - Relief(p - dz);
            Vector3 gradient = new Vector3(x, z, -y) / (2f * step);
            Vector3 n = normals[i];
            float strength = IsFace(p) ? 0.13f : 0.25f;
            normals[i] = (n - strength * Vector3.ProjectOnPlane(gradient, n)).normalized;
        }

        static float Relief(Vector3 p)
        {
            float cell = Grain(new Vector3(p.x, p.y * 0.85f, p.z * 1.35f), 0.76f);
            return Fade(0.33f, 0.62f, cell) * 0.56f + Grain(p, 1.25f) * 0.22f;
        }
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
                ? Color.Lerp(
                    Color.Lerp(new Color32(26, 28, 27, 255), new Color32(108, 108, 98, 255), exposure),
                    Color.Lerp(new Color32(48, 46, 40, 255), new Color32(151, 144, 125, 255), exposure),
                    Fade(0.07f, 0.96f, tone))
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
        _ => Color.Lerp(Color.Lerp(new Color32(25, 29, 29, 255), new Color32(119, 122, 114, 255), exposure),
            Color.Lerp(new Color32(49, 43, 36, 255), new Color32(146, 132, 108, 255), exposure), tone)
    };

    internal static bool IsFace(Vector3 p) => p.y < -2.5f && p.z > 9.5f;

    private static Color FaceColor(Vector3 p, Vector3 normal, Vector2 paint)
    {
        Color hide = HideColor(paint.x, paint.y);
        float feather = (1f - Fade(-6.2f, -2.7f, p.y)) * Fade(10.2f, 12.3f, p.z);
        if (feather <= 0f)
            return hide;

        float grain = Grain(p, 1.6f);
        float faceScales = Grain(new Vector3(p.x * 1.1f, p.y * 0.72f, p.z * 1.3f), 0.86f);
        // Fine, irregular scale edges add definition to the snout and brow.
        // Position-based noise keeps the pattern continuous across face triangles.
        float fineScales = Grain(new Vector3(p.x * 1.2f, p.y * 0.9f, p.z * 1.15f), 3.4f);
        float scaleEdges = 1f - Fade(0.34f, 0.49f, fineScales);
        float raisedScales = Fade(0.49f, 0.68f, fineScales);
        Color skin = hide * (0.86f + 0.25f * grain + 0.24f * (faceScales - 0.5f)
            - 0.13f * scaleEdges + 0.10f * raisedScales);
        float rightSocket = Patch(p, new Vector3(5.52f, -11.62f, 18.26f), new Vector3(0.75f, 1.02f, 0.51f));
        float leftSocket = Patch(p, new Vector3(0.90f, -12.58f, 18.65f), new Vector3(0.77f, 0.96f, 0.51f));
        float socket = Mathf.Max(rightSocket, leftSocket);
        skin = Color.Lerp(skin, new Color32(24, 22, 19, 255), socket * 0.94f);
        float rightIris = Patch(p, new Vector3(5.52f, -11.80f, 18.31f), new Vector3(0.59f, 0.54f, 0.27f));
        float leftIris = Patch(p, new Vector3(0.87f, -12.72f, 18.65f), new Vector3(0.61f, 0.48f, 0.27f));
        var amber = Color.Lerp(new Color32(102, 63, 24, 255), new Color32(223, 161, 77, 255),
            Mathf.Clamp01(grain + (faceScales - 0.5f) * 0.58f));
        skin = Color.Lerp(skin, amber, Mathf.Max(rightIris, leftIris));
        float pupil = Mathf.Max(
            Patch(p, new Vector3(5.52f, -11.99f, 18.33f), new Vector3(0.53f, 0.18f, 0.24f)),
            Patch(p, new Vector3(0.93f, -12.92f, 18.67f), new Vector3(0.52f, 0.17f, 0.22f)));
        skin = Color.Lerp(skin, new Color32(17, 15, 13, 255), pupil);

        float nostril = Mathf.Max(
            Patch(p, new Vector3(5.15f, -14.66f, 18.07f), new Vector3(0.49f, 0.68f, 0.30f)),
            Patch(p, new Vector3(2.25f, -14.61f, 18.06f), new Vector3(0.55f, 0.62f, 0.31f)));
        skin = Color.Lerp(skin, new Color32(16, 14, 13, 255), nostril * 0.93f);

        // Follow the inward-facing surfaces inside the sculpted mouth.
        float jawCenter = 2.65f - (p.y + 11f) * 0.20f;
        float offCenter = Mathf.Abs(p.x - jawCenter);
        float mouthDepth = (1f - Fade(-5.5f, -3.25f, p.y)) * Fade(12.15f, 13.4f, p.z)
            * (1f - Fade(16.0f, 17.0f, p.z));
        float aboveJaw = Fade(0.10f, 0.61f, normal.y);
        float belowSnout = Fade(0.16f, 0.68f, -normal.y) * Fade(14.8f, 15.66f, p.z);
        float flesh = mouthDepth * Mathf.Max(aboveJaw, belowSnout) * (1f - Fade(2.20f, 3.25f, offCenter))
            * Fade(-15.4f, -13.2f, p.y);
        Color gums = Color.Lerp(new Color32(50, 28, 27, 255), new Color32(106, 61, 54, 255), grain);
        skin = Color.Lerp(skin, gums, flesh);
        float tongue = flesh * aboveJaw * (1f - Fade(1.02f, 1.58f, offCenter))
            * Fade(-11.7f, -10.5f, p.y) * (1f - Fade(15.6f, 16.25f, p.z));
        skin = Color.Lerp(skin, new Color32(124, 70, 65, 255), tongue);
        float enamel = mouthDepth * Mathf.Max(belowSnout, aboveJaw * 0.72f) *
            Fade(1.24f, 1.80f, offCenter) * (1f - Fade(2.10f, 2.68f, offCenter));
        enamel *= Fade(0.12f, 0.72f, Mathf.Cos((p.y + offCenter * 0.33f) * 7.8f));
        skin = Color.Lerp(skin, Color.Lerp(new Color32(112, 93, 64, 255), new Color32(205, 190, 153, 255), grain),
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
        uv = new Vector2[triangles.Count];
        for (int i = 0; i < triangles.Count; i += 3)
        {
            int tileIndex = i / 3;
            int x = tileIndex % columns * tile, y = tileIndex / columns * tile;
            int a = triangles[i], b = triangles[i + 1], c = triangles[i + 2];
            uv[i] = new Vector2(x + 1.5f, y + 1.5f) / size;
            uv[i + 1] = new Vector2(x + 1.5f + span, y + 1.5f) / size;
            uv[i + 2] = new Vector2(x + 1.5f, y + 1.5f + span) / size;
            for (int py = 0; py < tile; py++)
            for (int px = 0; px < tile; px++)
            {
                float s = Mathf.Max(0f, (px - 1f) / span), t = Mathf.Max(0f, (py - 1f) / span);
                float total = Mathf.Max(1f, s + t);
                float wb = s / total, wc = t / total, wa = 1f - wb - wc;
                Vector3 point = source[a] * wa + source[b] * wb + source[c] * wc;
                Vector3 normal = (normals[a] * wa + normals[b] * wb + normals[c] * wc).normalized;
                Vector2 pigment = paint[a] * wa + paint[b] * wb + paint[c] * wc;
                pixels[(y + py) * size + x + px] = FaceColor(point, normal, pigment);
            }
        }
        return Texture("Godzilla 2014 facial paint", pixels, false, size);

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
                byte intensity = (byte)Mathf.RoundToInt(255f * crest * Mathf.Lerp(0.48f, 1f, exposed));
                pixels[y * PaintSize + x] = new Color32(intensity, intensity, intensity, 255);
            }
        }
        emission = Texture("Dorsal plate emission mask", pixels, true);
        return emission;
    }

    // The Evolved spines glow along their whole length, recessed or not, so the light runs unbroken neck to tail.
    internal static Texture2D EvolvedEmissionTexture()
    {
        var pixels = new Color32[PaintSize * PaintSize];
        for (int y = 0; y < PaintSize; y++)
        {
            float exposed = Mathf.Lerp(0.55f, 1f, Fade(0.15f, 0.7f, y / (PaintSize - 1f)));
            for (int x = 0; x < PaintSize; x++)
            {
                float crest = Fade(0.10f, 0.82f, x / (PaintSize - 1f));
                byte intensity = (byte)Mathf.RoundToInt(255f * crest * exposed);
                pixels[y * PaintSize + x] = new Color32(intensity, intensity, intensity, 255);
            }
        }
        return Texture("Evolved spine emission mask", pixels, true);
    }

    internal static Texture2D EvolvedDorsalTexture()
    {
        var pixels = new Color32[PaintSize * PaintSize];
        for (int y = 0; y < PaintSize; y++)
        for (int x = 0; x < PaintSize; x++)
        {
            // Preserve the dark root and the pink gradient up to the tallest tips.
            float crest = Fade(0.07f, 0.86f, x / (PaintSize - 1f));
            float light = Mathf.Lerp(0.38f, 1f, y / (PaintSize - 1f));
            Color rock = Color.Lerp(new Color32(31, 25, 30, 255), new Color32(117, 87, 101, 255), light);
            Color crystal = Color.Lerp(new Color32(89, 21, 61, 255), new Color32(255, 131, 190, 255), light);
            pixels[y * PaintSize + x] = Color.Lerp(rock, crystal, crest);
        }
        return Texture("Evolved rose crystal plates", pixels, false);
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
