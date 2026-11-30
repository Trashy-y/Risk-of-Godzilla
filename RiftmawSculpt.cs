using System;
using System.Collections.Generic;
using UnityEngine;

namespace Riftmaw;

internal static class RiftmawSculpt
{
    internal readonly struct Ring
    {
        internal readonly Vector3 Center;
        internal readonly Vector2 Radius;

        internal Ring(float x, float y, float z, float width, float depth)
        {
            Center = new Vector3(x, y, z);
            Radius = new Vector2(width, depth);
        }
    }

    internal static Mesh Loft(string name, bool vertical, int sides, int subdivisions, float relief, params Ring[] profile)
    {
        int rows = subdivisions * (profile.Length - 1) + 1;
        int stride = sides + 1;
        var vertices = new Vector3[rows * stride];
        var uv = new Vector2[vertices.Length];
        var triangles = new List<int>((rows - 1) * sides * 6);
        var centers = new Vector3[rows];
        for (int row = 0; row < rows; row++)
        {
            int segment = Mathf.Min(row / subdivisions, profile.Length - 2);
            float t = (row - segment * subdivisions) / (float)subdivisions;
            Ring prior = profile[Mathf.Max(0, segment - 1)];
            Ring from = profile[segment];
            Ring to = profile[segment + 1];
            Ring after = profile[Mathf.Min(segment + 2, profile.Length - 1)];
            Vector3 center = Curve(prior.Center, from.Center, to.Center, after.Center, t);
            Vector3 radius = Curve(prior.Radius, from.Radius, to.Radius, after.Radius, t);
            centers[row] = center;
            for (int j = 0; j <= sides; j++)
            {
                float angle = (j % sides) * (2f * Mathf.PI / sides);
                float x = Mathf.Cos(angle);
                float y = Mathf.Sin(angle);
                Vector3 radial = vertical ? new Vector3(x, 0f, y) : new Vector3(x, y, 0f);
                Vector3 point = center + new Vector3(radial.x * Mathf.Max(0.001f, radius.x),
                    radial.y * Mathf.Max(0.001f, radius.y), radial.z * Mathf.Max(0.001f, radius.y));
                float roughness = Mathf.PerlinNoise(point.x * 17f + point.z * 8.3f, point.y * 17f - point.z * 11.7f);
                float weight = Mathf.Clamp01(7f * Mathf.Min(radius.x, radius.y));
                point += radial * ((roughness - 0.5f) * relief * weight);
                int index = row * stride + j;
                vertices[index] = point;
                uv[index] = new Vector2(j / (float)sides, row / (float)(rows - 1));
            }
        }

        for (int row = 0; row < rows - 1; row++)
        for (int side = 0; side < sides; side++)
        {
            int a = row * stride + side;
            int b = a + 1;
            int c = a + stride;
            int d = c + 1;
            Vector3 outward = (vertices[a] + vertices[b] - 2f * centers[row]) +
                (vertices[c] + vertices[d] - 2f * centers[row + 1]);
            if (Vector3.Dot(Vector3.Cross(vertices[c] - vertices[a], vertices[b] - vertices[a]), outward) > 0f)
            {
                triangles.Add(a); triangles.Add(c); triangles.Add(b);
                triangles.Add(b); triangles.Add(c); triangles.Add(d);
            }
            else
            {
                triangles.Add(a); triangles.Add(b); triangles.Add(c);
                triangles.Add(b); triangles.Add(d); triangles.Add(c);
            }
        }

        var mesh = new Mesh { name = name, vertices = vertices, uv = uv };
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateNormals();
        var normals = mesh.normals;
        for (int row = 0; row < rows; row++)
        {
            int left = row * stride;
            int right = left + sides;
            normals[left] = normals[right] = (normals[left] + normals[right]).normalized;
        }
        mesh.normals = normals;
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Vector3 Curve(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float t)
    {
        Vector3 m = (c - a) * 0.5f;
        Vector3 n = (d - b) * 0.5f;
        return ((2f * (b - c) + m + n) * t + 3f * (c - b) - 2f * m - n) * t * t + m * t + b;
    }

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
