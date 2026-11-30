using System.Collections.Generic;
using RoR2;
using UnityEngine;
using UnityEngine.Networking;

namespace Riftmaw;

public sealed class AtomicBlastEffect : MonoBehaviour
{
    private const int Samples = 48;
    private const float CloudLifetime = 4.65f;
    private const float ExplosionLifetime = 0.88f;
    private const float WaveDelay = 0.24f;
    private const float WaveDuration = 1.18f;
    private const float WaveRadius = 43f;
    private static readonly Color White = new(0.91f, 0.99f, 1f);
    private static readonly Color Cyan = new(0.23f, 0.77f, 1f);
    private static readonly Color Ember = new(1f, 0.53f, 0.25f);
    private static readonly Color Smoke = new(0.26f, 0.19f, 0.17f);
    private static Sprite cloudSprite;
    private LineRenderer[] pressure, plume, dome, fragments;
    private SpriteRenderer[] cloud;
    private LineRenderer shockwave;
    private HashSet<HealthComponent> pushed;
    private TeamMask enemies;
    private Vector3 waveOrigin;
    private Camera sceneCamera;
    private Light flash;
    private float radius, heat, age, started, lastReach;
    private bool fullHeat;
    private Color energy, ember, flashColor;
    private Color cloudGlow, smokeShadow, smokeHighlight;

    internal void Begin(float blastRadius, float reactorHeat, bool full, Vector3 waveCenter, TeamIndex team, GodzillaSkin skin)
    {
        radius = blastRadius;
        heat = reactorHeat;
        fullHeat = full;
        (energy, ember, flashColor, cloudGlow, smokeShadow, smokeHighlight) = skin switch
        {
            GodzillaSkin.Evolved => (new Color(1f, 0.26f, 0.67f), new Color(0.92f, 0.04f, 0.46f),
                new Color(1f, 0.68f, 0.88f), new Color(1f, 0.34f, 0.72f),
                new Color(0.25f, 0.13f, 0.21f), new Color(0.48f, 0.31f, 0.44f)),
            GodzillaSkin.KingOfTheMonsters => (new Color(0.17f, 0.63f, 1f), new Color(0.10f, 0.32f, 1f),
                new Color(0.59f, 0.86f, 1f), new Color(0.17f, 0.63f, 1f),
                new Color(0.16f, 0.20f, 0.26f), new Color(0.37f, 0.45f, 0.54f)),
            _ => (Cyan, Ember, White, new Color(1f, 0.94f, 0.74f), Smoke, new Color(0.47f, 0.34f, 0.28f))
        };
        started = Time.time;
        waveOrigin = waveCenter;
        pressure = new LineRenderer[full ? 3 : 0];
        plume = new LineRenderer[full ? 9 : 0];
        dome = new LineRenderer[full ? 5 : 2];
        fragments = new LineRenderer[full ? 33 : 12];
        cloud = new SpriteRenderer[full ? 43 : 13];
        if (full)
        {
            shockwave = Ring("Knockback shockwave");
            shockwave.transform.position = waveOrigin;
            if (NetworkServer.active)
            {
                enemies = TeamMask.GetEnemyTeams(team);
                pushed = new HashSet<HealthComponent>();
            }
        }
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
            fragments[i] = RiftmawArt.Line(transform, "Hot debris", ember, 0.16f);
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
        age = Time.time - started;
        if (age >= (fullHeat ? CloudLifetime : ExplosionLifetime))
        {
            Destroy(gameObject);
            return;
        }
        flash.color = Color.Lerp(flashColor, ember, Mathf.Clamp01(age * 2.4f));
        flash.intensity = (fullHeat ? 26f : Mathf.Lerp(7f, 11f, heat)) * Mathf.Exp(-age * 6.7f);
        if (shockwave)
        {
            float time = Mathf.InverseLerp(WaveDelay, WaveDelay + WaveDuration, age);
            if (time > 0f && time < 1f)
            {
                float fade = 1f - 0.72f * time;
                DrawRing(shockwave, WaveReach(time), 0.45f, 0.10f, 1.75f * fade,
                    Color.Lerp(flashColor, energy, time), fade, 0f);
            }
            else
                shockwave.enabled = false;
        }
        float domeTime = Mathf.Clamp01(age / 0.38f);
        for (int i = 0; i < dome.Length; i++)
        {
            dome[i].enabled = domeTime < 1f;
            if (!dome[i].enabled)
                continue;
            float angle = (i + 0.5f) / dome.Length * 1.45f;
            float size = radius * Mathf.Lerp(0.10f, fullHeat ? 0.68f : 0.40f, 1f - Mathf.Pow(1f - domeTime, 2.4f));
            float fade = (1f - domeTime) * (1f - domeTime);
            DrawRing(dome[i], size * Mathf.Cos(angle), size * Mathf.Sin(angle), 0.05f, 0.32f * fade,
                Color.Lerp(flashColor, energy, domeTime), fade * 0.84f, i);
        }
        for (int i = 0; i < pressure.Length; i++)
        {
            float travel = Mathf.Clamp01((age - 0.085f * i) / (0.62f + 0.21f * i));
            pressure[i].enabled = travel > 0f && travel < 1f;
            if (!pressure[i].enabled)
                continue;
            float reach = radius * (1f - Mathf.Pow(1f - travel, 2.6f)) * (1.13f - i * 0.10f);
            DrawRing(pressure[i], reach, 0.28f + 0.46f * i, 0.065f,
                (1f - travel) * (0.95f - i * 0.15f), i == 0 ? flashColor : energy, 1f - travel, i);
        }
        float rise = 1f - Mathf.Exp(-age * 1.7f);
        float visible = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.20f, 0.95f, age));
        Color hot = Color.Lerp(energy, ember, Mathf.SmoothStep(0f, 1f, age * 1.45f));
        for (int i = 0; i < plume.Length; i++)
        {
            float slice = i / (plume.Length - 1f);
            float cap = Mathf.Sin(Mathf.PI * Mathf.InverseLerp(0.38f, 1f, slice));
            float spread = radius * (0.055f + 0.20f * cap) * (0.32f + 0.68f * rise);
            float height = radius * (0.03f + slice * (0.09f + rise * 0.57f));
            DrawRing(plume[i], spread, height, spread * 0.19f,
                radius * (0.025f + 0.027f * cap) * visible, Color.Lerp(hot, flashColor, Mathf.Exp(-age * 6f)),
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
            SetColor(fragment, i % 3 == 0 ? energy : ember, 1f - time);
        }
    }

    private static float WaveReach(float progress) =>
        WaveRadius * (1f - Mathf.Pow(1f - progress, 1.48f));

    private void FixedUpdate()
    {
        if (pushed == null || lastReach >= WaveRadius)
            return;
        float time = Mathf.InverseLerp(WaveDelay, WaveDelay + WaveDuration, Time.fixedTime - started);
        if (time <= 0f)
            return;
        float reach = WaveReach(time);
        for (int i = 0; i < (int)TeamIndex.Count; i++)
        {
            var team = (TeamIndex)i;
            if (!enemies.HasTeam(team))
                continue;
            var members = TeamComponent.GetTeamMembers(team);
            for (int index = members.Count - 1; index >= 0; index--)
            {
                var member = members[index];
                if (!member || !member.body)
                    continue;
                HealthComponent health = member.body.healthComponent;
                if (!health || !health.alive || pushed.Contains(health))
                    continue;
                Vector3 offset = member.body.corePosition - waveOrigin;
                if (Mathf.Abs(offset.y) > 9f)
                    continue;
                offset.y = 0f;
                float distance = offset.magnitude;
                if (distance > reach || distance < lastReach - 1.6f)
                    continue;

                pushed.Add(health);
                float force = Mathf.Lerp(3000f, 1640f, distance / WaveRadius);
                Vector3 outward = distance > 0.01f ? offset / distance : member.body.transform.forward;
                health.TakeDamageForce(outward * force + Vector3.up * (force * 0.29f), true, true);
            }
        }
        lastReach = reach;
    }

    private void LateUpdate()
    {
        var camera = sceneCamera ? sceneCamera : Camera.main;
        if (!camera)
            return;
        float grow = 1f - Mathf.Exp(-age * 2.1f);
        float rise = 1f - Mathf.Exp(-age * 1.12f);
        float fade = 1f - Mathf.SmoothStep(0f, 1f, fullHeat
            ? Mathf.InverseLerp(1.85f, CloudLifetime, age)
            : Mathf.InverseLerp(0.19f, ExplosionLifetime, age));
        for (int i = 0; i < cloud.Length; i++)
        {
            float seed = Mathf.Repeat(i * 0.618034f, 1f);
            float slice = Mathf.Repeat(i * 0.3677f, 1f);
            float angle = i * 2.39996f + age * 0.24f;
            Vector3 outward = new(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            bool cap = i >= 15;
            float capRise = Mathf.Lerp(0.20f, 1.23f, rise);
            Vector3 position;
            float size;
            if (!fullHeat)
            {
                position = (outward * (0.10f + 0.28f * seed)
                    + Vector3.up * (0.035f + 0.22f * slice)) * (radius * grow);
                size = radius * (0.14f + 0.44f * grow) * (0.38f + 0.25f * seed);
            }
            else if (cap)
            {
                position = Vector3.up * (radius * (capRise + 0.24f * slice))
                    + outward * (radius * grow * (0.05f + 0.47f * seed));
                size = radius * grow * (0.30f + 0.23f * slice);
            }
            else
            {
                position = Vector3.up * (radius * capRise * (0.08f + 0.79f * slice))
                    + outward * (radius * grow * (0.018f + 0.112f * seed));
                size = radius * grow * (0.17f + 0.12f * seed);
            }
            var sprite = cloud[i];
            sprite.transform.localPosition = position;
            sprite.transform.rotation = camera.transform.rotation * Quaternion.Euler(0f, 0f, 90f * seed + age * 8f);
            sprite.transform.localScale = Vector3.one * size;
            float cool = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.27f + slice * 0.30f, 1.46f, age));
            Color tint = Color.Lerp(Color.Lerp(cloudGlow, ember, Mathf.Clamp01(age * 1.7f)),
                Color.Lerp(smokeShadow, smokeHighlight, seed), cool);
            tint.a = fade * Mathf.Lerp(0.3f, 1f, grow) * (cap ? 0.85f : 0.78f);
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
