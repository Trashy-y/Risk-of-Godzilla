using RoR2;
using UnityEngine;

namespace Riftmaw;

public sealed class AtomicBlastEffect : MonoBehaviour
{
    private const int Samples = 48;
    internal const float Lifetime = 3.45f;
    private static readonly Color White = new(0.91f, 0.99f, 1f);
    private static readonly Color Cyan = new(0.23f, 0.77f, 1f);
    private static readonly Color Ember = new(1f, 0.53f, 0.25f);
    private static readonly Color Smoke = new(0.26f, 0.19f, 0.17f);
    private static Sprite cloudSprite;
    private readonly LineRenderer[] pressure = new LineRenderer[3];
    private readonly LineRenderer[] plume = new LineRenderer[9];
    private readonly LineRenderer[] dome = new LineRenderer[5];
    private readonly LineRenderer[] fragments = new LineRenderer[27];
    private readonly SpriteRenderer[] cloud = new SpriteRenderer[31];
    private Camera sceneCamera;
    private Light flash;
    private float radius, heat, age;

    internal void Begin(float blastRadius, float reactorHeat)
    {
        radius = blastRadius;
        heat = reactorHeat;
        for (int i = 0; i < pressure.Length; i++)
            pressure[i] = Ring($"Pressure wave {i + 1}");
        for (int i = 0; i < plume.Length; i++)
            plume[i] = Ring($"Rising fireball {i + 1}");
        for (int i = 0; i < dome.Length; i++)
            dome[i] = Ring($"Flash dome {i + 1}");
        sceneCamera = LocalUserManager.GetFirstLocalUser()?.cameraRigController?.sceneCam;
        if (!cloudSprite)
            cloudSprite = MakeCloudSprite();
        for (int i = 0; i < cloud.Length; i++)
        {
            cloud[i] = RiftmawArt.Node(transform, "Blast cloud", Vector3.zero).gameObject.AddComponent<SpriteRenderer>();
            cloud[i].sprite = cloudSprite;
        }
        for (int i = 0; i < fragments.Length; i++)
        {
            fragments[i] = RiftmawArt.Line(transform, "Hot debris", Ember, 0.16f);
            fragments[i].useWorldSpace = false;
        }
        flash = RiftmawArt.Node(transform, "Detonation flash", Vector3.up * 1.8f).gameObject.AddComponent<Light>();
        flash.type = LightType.Point;
        flash.shadows = LightShadows.None;
        flash.range = radius * 1.45f;
        Update();
    }

    private LineRenderer Ring(string name)
    {
        var ring = RiftmawArt.Line(transform, name, White, 0.4f);
        ring.useWorldSpace = false;
        ring.loop = true;
        ring.positionCount = Samples;
        return ring;
    }

    private void Update()
    {
        age += Time.deltaTime;
        if (age > Lifetime)
        {
            Destroy(gameObject);
            return;
        }
        flash.color = Color.Lerp(White, Ember, Mathf.Clamp01(age * 2.4f));
        flash.intensity = Mathf.Lerp(10.5f, 18f, heat) * Mathf.Exp(-age * 6.7f);
        float domeTime = Mathf.Clamp01(age / 0.38f);
        for (int i = 0; i < dome.Length; i++)
        {
            dome[i].enabled = domeTime < 1f;
            if (!dome[i].enabled)
                continue;
            float angle = (i + 0.5f) / dome.Length * 1.45f;
            float size = radius * Mathf.Lerp(0.10f, 0.68f, 1f - Mathf.Pow(1f - domeTime, 2.4f));
            float fade = (1f - domeTime) * (1f - domeTime);
            DrawRing(dome[i], size * Mathf.Cos(angle), size * Mathf.Sin(angle), 0.05f, 0.32f * fade,
                Color.Lerp(White, Cyan, domeTime), fade * 0.84f, i);
        }
        for (int i = 0; i < pressure.Length; i++)
        {
            float travel = Mathf.Clamp01((age - 0.085f * i) / (0.62f + 0.21f * i));
            pressure[i].enabled = travel > 0f && travel < 1f;
            if (!pressure[i].enabled)
                continue;
            float reach = radius * (1f - Mathf.Pow(1f - travel, 2.6f)) * (1.13f - i * 0.10f);
            DrawRing(pressure[i], reach, 0.28f + 0.46f * i, 0.065f,
                (1f - travel) * (0.95f - i * 0.15f), i == 0 ? White : Cyan, 1f - travel, i);
        }
        float rise = 1f - Mathf.Exp(-age * 1.7f);
        float visible = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.20f, 0.95f, age));
        Color hot = Color.Lerp(Cyan, Ember, Mathf.SmoothStep(0f, 1f, age * 1.45f));
        for (int i = 0; i < plume.Length; i++)
        {
            float slice = i / (plume.Length - 1f);
            float cap = Mathf.Sin(Mathf.PI * Mathf.InverseLerp(0.38f, 1f, slice));
            float spread = radius * (0.055f + 0.20f * cap) * (0.32f + 0.68f * rise);
            float height = radius * (0.03f + slice * (0.09f + rise * 0.57f));
            DrawRing(plume[i], spread, height, spread * 0.19f,
                radius * (0.025f + 0.027f * cap) * visible, Color.Lerp(hot, White, Mathf.Exp(-age * 6f)),
                visible * 0.82f, i * 0.9f);
            plume[i].enabled = visible > 0f;
        }
        for (int i = 0; i < fragments.Length; i++)
        {
            float time = age * (0.84f + 0.053f * (i % 6));
            LineRenderer fragment = fragments[i];
            fragment.enabled = time < 1f;
            if (!fragment.enabled)
                continue;
            float angle = i * 2.39996f;
            Vector3 outward = new(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            Vector3 point = outward * (radius * time * (0.42f + 0.12f * (i % 4))) +
                Vector3.up * (0.6f + radius * Mathf.Sin(time * Mathf.PI) * 0.24f);
            fragment.SetPosition(0, point);
            fragment.SetPosition(1, point - outward * (1.1f - 0.65f * time) - Vector3.up * 0.31f);
            fragment.widthMultiplier = 0.24f * (1f - time);
            SetColor(fragment, i % 3 == 0 ? Cyan : Ember, 1f - time);
        }
    }

    private void LateUpdate()
    {
        var camera = sceneCamera ? sceneCamera : Camera.main;
        if (!camera)
            return;
        float grow = 1f - Mathf.Exp(-age * 2.1f);
        float rise = 1f - Mathf.Exp(-age * 1.12f);
        float fade = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.4f, Lifetime, age));
        for (int i = 0; i < cloud.Length; i++)
        {
            float seed = Mathf.Repeat(i * 0.618034f, 1f);
            float slice = Mathf.Repeat(i * 0.3677f, 1f);
            float angle = i * 2.39996f + age * 0.24f;
            Vector3 outward = new(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            bool cap = i >= 12;
            float capRise = Mathf.Lerp(0.17f, 0.80f, rise);
            Vector3 position = cap
                ? Vector3.up * (radius * (capRise + 0.16f * slice)) + outward * (radius * grow * (0.04f + 0.28f * seed))
                : Vector3.up * (radius * capRise * (0.10f + 0.76f * slice)) + outward * (radius * grow * (0.018f + 0.075f * seed));
            var sprite = cloud[i];
            sprite.transform.localPosition = position;
            sprite.transform.rotation = camera.transform.rotation * Quaternion.Euler(0f, 0f, 90f * seed + age * 8f);
            sprite.transform.localScale = Vector3.one * (radius * grow * (cap ? 0.20f + 0.16f * slice : 0.12f + 0.08f * seed));
            float cool = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.27f + slice * 0.30f, 1.46f, age));
            Color tint = Color.Lerp(Color.Lerp(new Color(1f, 0.94f, 0.74f), Ember, Mathf.Clamp01(age * 1.7f)),
                Color.Lerp(Smoke, new Color(0.47f, 0.34f, 0.28f), seed), cool);
            tint.a = fade * grow * (cap ? 0.81f : 0.71f);
            sprite.color = tint;
        }
    }

    private static Sprite MakeCloudSprite()
    {
        const int size = 96;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            name = "Atomic fireball cloud",
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            Vector2 p = new Vector2(x, y) / (size - 1f) * 2f - Vector2.one;
            float billows = Mathf.PerlinNoise(p.x * 2.7f + 8.4f, p.y * 2.7f + 17.1f);
            float grain = Mathf.PerlinNoise(p.x * 6.3f + 21.6f, p.y * 6.3f + 4.2f);
            float edge = p.magnitude + (billows - 0.5f) * 0.27f;
            float alpha = (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.42f, 0.96f, edge))) *
                (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.85f, 1f, p.magnitude)));
            float folds = Mathf.Clamp01(0.53f + 0.40f * billows + 0.12f * grain + p.y * 0.16f);
            pixels[y * size + x] = new Color(folds, folds, folds, alpha);
        }
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), size);
    }

    private void DrawRing(LineRenderer ring, float radius, float height, float distortion, float width,
        Color color, float alpha, float offset)
    {
        ring.enabled = true;
        ring.widthMultiplier = width;
        SetColor(ring, color, alpha);
        for (int i = 0; i < Samples; i++)
        {
            float angle = i * (2f * Mathf.PI / Samples);
            float ripple = Mathf.Sin(angle * 7f + age * 5.0f + offset);
            float r = radius + ripple * distortion;
            ring.SetPosition(i, new Vector3(Mathf.Cos(angle) * r, height + ripple * distortion * 0.42f, Mathf.Sin(angle) * r));
        }
    }

    private static void SetColor(LineRenderer line, Color color, float alpha)
    {
        color.a = alpha;
        line.startColor = line.endColor = color;
    }
}
