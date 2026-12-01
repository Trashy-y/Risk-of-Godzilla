using UnityEngine;

namespace Riftmaw;

internal sealed class SkywardBreathEffect
{
    private const int Samples = 56;
    private static readonly Color Cyan = new(0.27f, 0.84f, 1f);
    private static readonly Color Pale = new(0.79f, 0.95f, 1f);
    private static readonly Color KingBlue = new(0.10f, 0.45f, 1f);
    private static readonly Color KingPale = new(0.62f, 0.86f, 1f);
    private static readonly Color Pink = new(1f, 0.25f, 0.63f);
    private static readonly Color PalePink = new(1f, 0.72f, 0.89f);
    private readonly Transform root;
    private readonly LineRenderer boundary, surge, echo;
    private readonly LineRenderer[] arcs = new LineRenderer[8];
    private readonly Light light;
    private readonly Material glow;
    private int lastPulse = -1;
    // The soft glow fades well inside the ribbon edge, so glowing lines are drawn wider.
    private float Spread => glow ? 1.8f : 1f;

    internal SkywardBreathEffect(Transform parent)
    {
        root = RiftmawArt.Node(parent, "Skyward Breath Area", Vector3.zero);
        Vector3 scale = parent.lossyScale;
        root.localScale = new Vector3(1f / scale.x, 1f / scale.y, 1f / scale.z);
        glow = RiftmawArt.Glow("Skyward glow", RiftmawArt.BeamTexture());
        boundary = MakeRing("Damage boundary", Cyan);
        surge = MakeRing("Radial surge", Pale);
        echo = MakeRing("Pressure echo", Cyan);
        for (int i = 0; i < arcs.Length; i++)
        {
            arcs[i] = RiftmawArt.Line(root, "Ground ion arc", Cyan, 0.12f);
            arcs[i].positionCount = 7;
            arcs[i].useWorldSpace = false;
            if (glow)
                arcs[i].sharedMaterial = glow;
        }
        light = RiftmawArt.Node(root, "Skyward floor light", Vector3.up * 1.2f).gameObject.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = Cyan;
        light.range = 9f;
        light.shadows = LightShadows.None;
    }

    internal void Hide()
    {
        lastPulse = -1;
        root.gameObject.SetActive(false);
    }

    internal void Draw(Vector3 origin, float elapsed, float channel, GodzillaSkin skin)
    {
        root.gameObject.SetActive(true);
        const float radius = AtomicBreath.SkywardRadius;
        const float interval = AtomicBreath.SkywardPulseInterval;
        int pulse = Mathf.FloorToInt(elapsed / interval);
        float time = Mathf.Repeat(elapsed / interval, 1f);
        float life = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.93f, 1f, channel));
        bool evolved = skin == GodzillaSkin.Evolved;
        Color edge = evolved ? Pink : skin == GodzillaSkin.KingOfTheMonsters ? KingBlue : Cyan;
        Color pulseColor = evolved ? PalePink : skin == GodzillaSkin.KingOfTheMonsters ? KingPale : Pale;
        if (lastPulse != pulse)
        {
            lastPulse = pulse;
            Quaternion slope = RiftmawArt.DustAt(origin, pulse % 2 == 0 ? RiftmawArt.FootDust : null, 1.6f,
                out Vector3 ground);
            root.SetPositionAndRotation(ground, slope);
        }
        light.color = edge;
        light.intensity = (0.7f + 3.2f * Mathf.Exp(-time * 6f)) * life;
        DrawRing(boundary, radius, 0.14f, 0.13f * life, edge, 0.48f * life);
        float reach = radius * Mathf.Lerp(0.10f, 1f, 1f - Mathf.Pow(1f - time, 2.1f));
        DrawRing(surge, reach, 0.22f, (1f - time) * 0.53f * life, pulseColor, (1f - time) * life);
        DrawRing(echo, reach * 0.8f, 0.37f, (1f - time) * 0.21f * life, edge, (1f - time) * life * 0.75f);
        for (int i = 0; i < arcs.Length; i++)
        {
            var arc = arcs[i];
            float angle = i * 2f * Mathf.PI / arcs.Length + pulse * 0.47f;
            Vector3 radial = new(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            Vector3 sideways = new(-radial.z, 0f, radial.x);
            arc.enabled = life > 0f && time < 0.64f;
            if (!arc.enabled)
                continue;
            arc.widthMultiplier = 0.20f * Spread * (1f - time) * life;
            arc.startColor = arc.endColor = new Color(edge.r, edge.g, edge.b, (1f - time) * life);
            for (int p = 0; p < arc.positionCount; p++)
            {
                float distance = p / (arc.positionCount - 1f);
                Vector3 point = radial * (reach * Mathf.Lerp(0.25f, 1f, distance))
                    + sideways * (Mathf.Sin(i * 2f + p * 2.4f + time * 8f) * 0.42f)
                    + Vector3.up * (0.25f + Mathf.Sin(distance * Mathf.PI) * 0.60f);
                arc.SetPosition(p, point);
            }
        }
    }

    private LineRenderer MakeRing(string name, Color color)
    {
        var ring = RiftmawArt.Line(root, name, color, 0.3f);
        ring.loop = true;
        ring.useWorldSpace = false;
        ring.positionCount = Samples;
        if (glow)
            ring.sharedMaterial = glow;
        return ring;
    }

    private void DrawRing(LineRenderer ring, float radius, float y, float width, Color color, float alpha)
    {
        width *= Spread;
        ring.enabled = width > 0.001f;
        if (!ring.enabled)
            return;
        ring.widthMultiplier = width;
        color.a = alpha;
        ring.startColor = ring.endColor = color;
        for (int i = 0; i < Samples; i++)
        {
            float angle = i * 2f * Mathf.PI / Samples;
            ring.SetPosition(i, new Vector3(Mathf.Cos(angle) * radius, y, Mathf.Sin(angle) * radius));
        }
    }
}
