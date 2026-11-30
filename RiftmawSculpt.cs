using UnityEngine;

namespace Riftmaw;

internal static class RiftmawSculpt
{
    internal static (Texture2D color, Texture2D normal) Surface(string name, int tiles, float contrast, bool striped)
    {
        const int size = 512;
        var color = new Color32[size * size];
        var normal = new Color32[color.Length];
        var height = new float[color.Length];
        var offsets = new Vector2[tiles * tiles];
        var tints = new float[offsets.Length];
        var random = new System.Random(striped ? 5019 : 1814);
        for (int i = 0; i < offsets.Length; i++)
        {
            offsets[i] = new Vector2(0.25f + 0.5f * (float)random.NextDouble(), 0.25f + 0.5f * (float)random.NextDouble());
            tints[i] = 0.86f + 0.14f * (float)random.NextDouble();
        }

        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float u = x / (float)size;
            float v = y / (float)size;
            float sx = u * tiles;
            float sy = v * tiles;
            int cx = (int)sx;
            int cy = (int)sy;
            float closest = float.MaxValue;
            float second = float.MaxValue;
            float tint = 1f;
            for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
            {
                int nx = cx + dx;
                int ny = cy + dy;
                int cell = ((ny + tiles) % tiles) * tiles + (nx + tiles) % tiles;
                Vector2 offset = offsets[cell];
                float px = nx + offset.x - sx;
                float py = ny + offset.y - sy;
                float distance = px * px + py * py;
                if (distance < closest)
                {
                    second = closest;
                    closest = distance;
                    tint = tints[cell];
                }
                else if (distance < second)
                    second = distance;
            }

            float groove = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((second - closest) * 4.8f));
            float grit = Mathf.PerlinNoise(u * 123f, v * 123f);
            float band = striped ? Mathf.Pow(0.5f + 0.5f * Mathf.Sin(v * Mathf.PI * 28f + 0.15f * Mathf.Cos(u * Mathf.PI * 2f)), 5f) : 0f;
            int index = y * size + x;
            height[index] = groove * 0.75f + grit * 0.19f - band * 0.27f;
            float albedo = Mathf.Clamp01(1f - contrast * (0.65f - groove * 0.53f + band * 0.24f + 0.29f * (1f - grit))) * tint;
            byte shade = (byte)Mathf.RoundToInt(albedo * 255f);
            color[index] = new Color32(shade, shade, shade, 255);
        }

        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            int row = y * size;
            float dx = height[row + (x + 1) % size] - height[row + (x + size - 1) % size];
            float dy = height[((y + 1) % size) * size + x] - height[((y + size - 1) % size) * size + x];
            Vector3 n = new Vector3(-dx * 2.1f, -dy * 2.1f, 1f).normalized;
            normal[row + x] = new Color(0.5f + 0.5f * n.x, 0.5f + 0.5f * n.y, 0.5f + 0.5f * n.z, 1f);
        }

        return (Texture(name + " albedo", color, false), Texture(name + " normal", normal, true));

        Texture2D Texture(string label, Color32[] pixels, bool linear)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true, linear)
            {
                name = label, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4
            };
            texture.SetPixels32(pixels);
            texture.Apply(true, true);
            return texture;
        }
    }
}

