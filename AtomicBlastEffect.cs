using UnityEngine;

namespace Riftmaw;

public sealed class AtomicBlastEffect : MonoBehaviour
{
    private const int Samples = 48;
    private static readonly Color White = new(0.91f, 0.99f, 1f);
    private static readonly Color Cyan = new(0.23f, 0.77f, 1f);
    private static readonly Color Ember = new(1f, 0.53f, 0.25f);
    private readonly LineRenderer[] pressure = new LineRenderer[3];
    private readonly LineRenderer[] plume = new LineRenderer[9];
    private readonly LineRenderer[] fragments = new LineRenderer[14];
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
        if (age > 2.15f)
        {
            Destroy(gameObject);
            return;
        }
        flash.color = Color.Lerp(White, Ember, Mathf.Clamp01(age * 2.4f));
        flash.intensity = Mathf.Lerp(8.5f, 13f, heat) * Mathf.Exp(-age * 6.7f);
        for (int i = 0; i < pressure.Length; i++)
        {
            float travel = Mathf.Clamp01((age - 0.08f * i) / (0.58f + 0.14f * i));
            pressure[i].enabled = travel > 0f && travel < 1f;
            if (!pressure[i].enabled)
                continue;
            float reach = radius * (1f - Mathf.Pow(1f - travel, 2.6f)) * (1.13f - i * 0.10f);
            DrawRing(pressure[i], reach, 0.28f + 0.46f * i, 0.065f,
                (1f - travel) * (0.95f - i * 0.15f), i == 0 ? White : Cyan, 1f - travel, i);
        }
        float rise = 1f - Mathf.Exp(-age * 1.7f);
        float visible = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.45f, 2.15f, age));
        Color hot = Color.Lerp(Cyan, Ember, Mathf.SmoothStep(0f, 1f, age * 1.45f));
        for (int i = 0; i < plume.Length; i++)
        {
            float slice = i / (plume.Length - 1f);
            float cap = Mathf.Sin(Mathf.PI * Mathf.InverseLerp(0.38f, 1f, slice));
            float spread = radius * (0.055f + 0.20f * cap) * (0.32f + 0.68f * rise);
            float height = radius * (0.03f + slice * (0.09f + rise * 0.57f));
            DrawRing(plume[i], spread, height, spread * 0.19f,
                radius * (0.047f + 0.045f * cap) * visible, Color.Lerp(hot, White, Mathf.Exp(-age * 6f)),
                visible * 0.82f, i * 0.9f);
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
