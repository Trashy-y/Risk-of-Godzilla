using System.Collections.Generic;
using RoR2;
using UnityEngine;
using UnityEngine.Networking;

namespace Riftmaw;

// The Atomic Blast detonation: a blinding flash ball, a glowing fireball, rings of soft pressure waves and,
// at full Heat, a mushroom cloud (stem, rolling cap and ground skirt) with a knockback shockwave.
public sealed class AtomicBlastEffect : MonoBehaviour
{
    private const int Samples = 48;
    private const float CloudLifetime = 5.2f;
    private const float ExplosionLifetime = 1.8f;
    private const float WaveDelay = 0.24f;
    private const float WaveDuration = 1.18f;
    private const float WaveRadius = 43f;
    private const int StemPuffs = 18, CapPuffs = 40, SkirtPuffs = 40;
    private static readonly Color White = new(0.91f, 0.99f, 1f);
    private static readonly Color Cyan = new(0.23f, 0.77f, 1f);
    private static readonly Color Ember = new(0.06f, 0.30f, 0.93f);
    private static readonly Color Smoke = new(0.095f, 0.10f, 0.13f);
    private static Sprite cloudSprite, glowSprite;
    private static Material glowMaterial, ringMaterial;
    private LineRenderer[] pressure, fragments, rays;
    private SpriteRenderer[] cloud, fire, flashBalls, dome;
    private SpriteRenderer fireballCore, fireballLight;
    private LineRenderer shockwave;
    private HashSet<HealthComponent> pushed;
    private TeamMask enemies;
    private Vector3 waveOrigin, eye;
    private Camera sceneCamera;
    private Light flash;
    private float radius, heat, power, age, started, lastReach;
    private bool fullHeat;
    private Color energy, ember, flashColor;
    private Color cloudGlow, smokeShadow, smokeHighlight;

    internal void Begin(float blastRadius, float reactorHeat, bool full, Vector3 waveCenter, TeamIndex team, GodzillaSkin skin)
    {
        radius = blastRadius;
        heat = reactorHeat;
        fullHeat = full;
        // How hard everything hits: a near-empty Reactor gives a dim pop, a nearly full one a blinding burst.
        power = full ? 1f : Mathf.Lerp(0.3f, 0.85f, reactorHeat);
        (energy, ember, flashColor, cloudGlow, smokeShadow, smokeHighlight) = skin switch
        {
            GodzillaSkin.Evolved => (new Color(1f, 0.26f, 0.67f), new Color(0.92f, 0.04f, 0.46f),
                new Color(1f, 0.68f, 0.88f), new Color(1f, 0.34f, 0.72f),
                new Color(0.20f, 0.10f, 0.17f), new Color(0.52f, 0.36f, 0.48f)),
            GodzillaSkin.KingOfTheMonsters => (new Color(0.17f, 0.63f, 1f), new Color(0.10f, 0.32f, 1f),
                new Color(0.59f, 0.86f, 1f), new Color(0.17f, 0.63f, 1f),
                new Color(0.13f, 0.15f, 0.20f), new Color(0.44f, 0.50f, 0.60f)),
            _ => (Cyan, Ember, White, new Color(0.18f, 0.56f, 1f), Smoke, new Color(0.36f, 0.43f, 0.52f))
        };
        started = Time.time;
        waveOrigin = waveCenter;
        if (!cloudSprite)
            cloudSprite = MakeCloudSprite();
        if (!glowSprite)
            glowSprite = MakeGlowSprite();
        if (!glowMaterial)
        {
            glowMaterial = RiftmawArt.Glow("Atomic blast glow", glowSprite.texture);
            // Composite the light bleeding through the ash after the smoke itself.
            if (glowMaterial)
                glowMaterial.renderQueue = 3001;
        }
        if (!ringMaterial)
            ringMaterial = RiftmawArt.Glow("Atomic blast ring", RiftmawArt.BeamTexture());

        pressure = new LineRenderer[full ? 3 : 2];
        fragments = new LineRenderer[full ? 33 : 14];
        cloud = new SpriteRenderer[full ? StemPuffs + CapPuffs + SkirtPuffs : 14];
        fire = new SpriteRenderer[full ? 20 : 9];
        flashBalls = new SpriteRenderer[3];
        dome = new SpriteRenderer[full ? 58 : 24];
        rays = new LineRenderer[full ? 18 : 10];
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
        sceneCamera = LocalUserManager.GetFirstLocalUser()?.cameraRigController?.sceneCam;
        for (int i = 0; i < cloud.Length; i++)
            cloud[i] = Puff("Blast smoke", cloudSprite, null);
        for (int i = 0; i < fire.Length; i++)
            fire[i] = Puff("Fireball glow", glowSprite, glowMaterial);
        for (int i = 0; i < flashBalls.Length; i++)
            flashBalls[i] = Puff("Detonation flash ball", glowSprite, glowMaterial);
        fireballCore = Puff("Dense fireball core", cloudSprite, null);
        fireballLight = Puff("Fireball inner light", glowSprite, glowMaterial);
        for (int i = 0; i < dome.Length; i++)
            dome[i] = Puff("Fireball surface", cloudSprite, null);
        for (int i = 0; i < rays.Length; i++)
        {
            rays[i] = RiftmawArt.Line(transform, "Blast ray", flashColor, 1f);
            if (ringMaterial)
                rays[i].sharedMaterial = ringMaterial;
            rays[i].useWorldSpace = false;
            rays[i].endWidth = 0f;
        }
        for (int i = 0; i < fragments.Length; i++)
        {
            fragments[i] = RiftmawArt.Line(transform, "Hot debris", ember, 0.16f);
            if (ringMaterial)
                fragments[i].sharedMaterial = ringMaterial;
            fragments[i].useWorldSpace = false;
            fragments[i].positionCount = 5;
            fragments[i].widthMultiplier = 1f;
            fragments[i].startWidth = 1f;
            fragments[i].endWidth = 0f;
        }
        flash = RiftmawArt.Node(transform, "Detonation flash", Vector3.up * 1.8f).gameObject.AddComponent<Light>();
        flash.type = LightType.Point;
        flash.shadows = LightShadows.None;
        flash.range = radius * 2.4f;
        Update();
        LateUpdate();
    }

    private SpriteRenderer Puff(string name, Sprite sprite, Material material)
    {
        var puff = RiftmawArt.Node(transform, name, Vector3.zero).gameObject.AddComponent<SpriteRenderer>();
        puff.sprite = sprite;
        if (material)
            puff.sharedMaterial = material;
        puff.enabled = false;
        return puff;
    }

    private LineRenderer Ring(string name)
    {
        var ring = RiftmawArt.Line(transform, name, White, 0.4f);
        if (ringMaterial)
            ring.sharedMaterial = ringMaterial;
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
        flash.color = Color.Lerp(flashColor, energy, Mathf.Clamp01(age * 2.4f));
        flash.intensity = (fullHeat ? 52f : Mathf.Lerp(18f, 28f, heat)) * Mathf.Exp(-age * (fullHeat ? 2.2f : 4.5f));
        flash.transform.localPosition = Vector3.up * (fullHeat ? radius * Lerp01(0.2f, 1.1f, Rise) : 1.8f);
        if (shockwave)
        {
            float time = Mathf.InverseLerp(WaveDelay, WaveDelay + WaveDuration, age);
            if (time > 0f && time < 1f)
            {
                float fade = 1f - time;
                DrawRing(shockwave, WaveReach(time), 0.5f, 0.25f, 5.2f * (1f - 0.55f * time),
                    Color.Lerp(flashColor, energy, time), fade * 0.9f, 0f);
            }
            else
                shockwave.enabled = false;
        }
        for (int i = 0; i < pressure.Length; i++)
        {
            float travel = Mathf.Clamp01((age - 0.07f * i) / (0.55f + 0.22f * i));
            pressure[i].enabled = travel > 0f && travel < 1f;
            if (!pressure[i].enabled)
                continue;
            float reach = radius * (1f - Mathf.Pow(1f - travel, 2.6f)) * (1.10f - i * 0.12f);
            DrawRing(pressure[i], reach, 0.25f + 0.35f * i, 0.12f,
                (2.4f - 0.5f * i) * (1f - 0.6f * travel), i == 0 ? flashColor : energy, (1f - travel) * 0.85f, i);
        }
        for (int i = 0; i < fragments.Length; i++)
        {
            // Sample the same ballistic path backwards so the tail follows the falling spark.
            float seed = Mathf.Repeat(i * 0.618034f, 1f);
            float time = (age - seed * 0.075f) / ((fullHeat ? 1.65f : 0.92f) * (0.68f + 0.32f * seed));
            LineRenderer fragment = fragments[i];
            fragment.enabled = time > 0f && time < 1f && i < fragments.Length * Mathf.Lerp(0.35f, 1f, power);
            if (!fragment.enabled)
                continue;
            Vector3 travel = Around(i * 2.39996f) * radius * (0.72f + 0.68f * seed);
            float apex = radius * (0.22f + 0.64f * Mathf.Repeat(i * 0.347f, 1f));
            for (int j = 0; j < fragment.positionCount; j++)
            {
                float t = Mathf.Max(0f, time - j * (0.033f - 0.017f * time));
                fragment.SetPosition(j, travel * (t * (1.6f - 0.6f * t)) + Vector3.up * (0.45f + apex * 4f * t * (1f - t)));
            }
            fragment.widthMultiplier = radius * (0.018f - 0.012f * time);
            SetColor(fragment, Color.Lerp(flashColor, i % 3 == 0 ? energy : ember, time * 1.5f), 1f - time * time);
        }
    }

    // How far the mushroom cap has risen (0 at detonation, approaching 1).
    private float Rise => 1f - Mathf.Exp(-age * 1.05f);

    private static float Lerp01(float a, float b, float t) => Mathf.Lerp(a, b, t);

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
        if (!camera || age >= (fullHeat ? CloudLifetime : ExplosionLifetime))
            return;
        Quaternion facing = camera.transform.rotation;
        eye = camera.transform.position;

        // A blinding ball of light that swells and burns out within the first instant.
        float flashTime = Mathf.Clamp01(age / (fullHeat ? 0.34f : Mathf.Lerp(0.18f, 0.28f, power)));
        for (int i = 0; i < flashBalls.Length; i++)
        {
            float size = radius * (fullHeat ? 2.4f : 1.6f) * (0.35f + 0.65f * Mathf.Sqrt(flashTime)) * (1f - 0.28f * i);
            Color tint = Color.Lerp(i == 2 ? Color.white : flashColor, energy, flashTime * (0.5f + 0.25f * i));
            Draw(flashBalls[i], Vector3.up * radius * 0.16f, size, facing, i * 40f, tint,
                Mathf.Pow(1f - flashTime, 1.3f) * (1f - 0.15f * i) * Mathf.Lerp(0.45f, 1f, power));
        }
        DrawSphere(facing);

        if (fullHeat)
            DrawMushroom(facing);
        else
            DrawBurst(facing);
    }

    // A partial-Heat blast: a squat ball of fire that billows out and cools to smoke.
    private void DrawBurst(Quaternion facing)
    {
        float grow = 1f - Mathf.Exp(-age * 4.2f);
        float fade = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.35f, ExplosionLifetime, age));
        float hot = 1f - Smooth(0.2f, 1.3f, age);
        for (int i = 0; i < cloud.Length; i++)
        {
            float seed = Mathf.Repeat(i * 0.618034f, 1f);
            float slice = Mathf.Repeat(i * 0.3677f, 1f);
            Vector3 outward = Around(i * 2.39996f + age * 0.3f);
            Vector3 position = (outward * (0.10f + 0.30f * seed + age * 0.12f) + Vector3.up * (0.05f + 0.26f * slice + 0.12f * age))
                * (radius * grow);
            float size = radius * (0.18f + 0.56f * grow) * (0.65f + 0.35f * seed);
            Color smoke = Color.Lerp(smokeShadow, smokeHighlight, slice * 0.6f + seed * 0.4f);
            float cool = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.25f, 0.8f, age));
            Draw(cloud[i], position, size, facing, 90f * seed + age * 12f, Color.Lerp(cloudGlow, smoke, cool),
                fade * Mathf.Lerp(0.4f, 0.9f, grow) * Mathf.Lerp(0.25f, 1f, cool));
        }
        for (int i = 0; i < fire.Length; i++)
        {
            float seed = Mathf.Repeat(i * 0.618034f + 0.2f, 1f);
            Vector3 outward = Around(i * 2.39996f + 1.3f);
            Vector3 position = (outward * (0.06f + 0.22f * seed) + Vector3.up * (0.10f + 0.20f * seed)) * (radius * grow);
            Draw(fire[i], position, radius * (0.35f + 0.40f * grow) * (0.6f + 0.4f * seed), facing, 70f * seed,
                Color.Lerp(flashColor, i % 3 == 0 ? energy : ember, Smooth(0.06f, 0.4f, age)), hot * Mathf.Lerp(0.44f, 0.78f, power));
        }
    }

    // A full-Heat blast: a stem of fire punching up into a rolling, glowing cap over a spreading ground skirt.
    private void DrawMushroom(Quaternion facing)
    {
        float rise = Rise;
        float grow = 1f - Mathf.Exp(-age * 2.3f);
        float fade = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(2.6f, CloudLifetime, age));
        float capHeight = radius * Mathf.Lerp(0.25f, 1.70f, rise);
        float capWidth = radius * Mathf.Lerp(0.20f, 1.15f, grow);
        // The cap stays incandescent from inside long after the flash, cooling from the stem upwards.
        float glowing = 1f - Smooth(1.0f, 4.35f, age);
        int index = 0;
        for (int i = 0; i < StemPuffs; i++, index++)
        {
            float slice = (i + 0.5f) / StemPuffs;
            float seed = Mathf.Repeat(i * 0.618034f, 1f);
            Vector3 sway = Around(i * 2.39996f + age * 0.5f) * radius * (0.035f + 0.03f * seed);
            Vector3 position = Vector3.up * (capHeight * slice * 0.92f) + sway;
            // Broaden the column where it feeds the cap and where it pulls dust off the ground.
            float flare = Mathf.Pow(Mathf.Abs(2f * slice - 1f), 3f);
            float size = radius * (0.46f + 0.12f * seed + 0.43f * flare) * Mathf.Lerp(0.45f, 1f, grow);
            float cool = Smooth(0.28f + slice * 0.55f, 1.55f + slice * 0.5f, age);
            Draw(cloud[index], position, size, facing, 30f * seed + age * 8f, SmokeTint(cool, 0.2f + 0.38f * slice, seed),
                fade * grow * 0.94f);
        }
        for (int i = 0; i < CapPuffs; i++, index++)
        {
            float seed = Mathf.Repeat(i * 0.618034f, 1f);
            // A rising crown closes the center above the outward-rolling rim.
            bool crown = i >= CapPuffs * 2 / 3;
            float roll = Mathf.Repeat(i * 0.3677f, 1f) * 6.2832f - age * 1.65f;
            float top = 0.5f + 0.5f * Mathf.Sin(roll);
            float distance = crown ? 0.38f * Mathf.Sqrt(seed) : 0.72f + 0.14f * Mathf.Cos(roll);
            float level = crown ? 0.37f - 0.16f * seed : 0.28f * top - 0.16f;
            Vector3 position = Vector3.up * (capHeight + level * capWidth)
                + Around(i * 2.39996f + age * 0.06f) * (distance * capWidth);
            float size = capWidth * (0.76f + 0.36f * seed);
            float cool = Smooth(0.32f + seed * 0.48f, 1.94f + 0.64f * seed, age);
            Color tint = SmokeTint(cool, crown ? 0.95f : 0.12f + 0.64f * top, seed);
            Draw(cloud[index], position, size, facing, 50f * seed - 25f + age * (seed - 0.5f) * 18f,
                tint, fade * Smooth(0.12f, 0.68f, age));
        }
        float progress = Mathf.InverseLerp(WaveDelay, WaveDelay + WaveDuration, age);
        for (int i = 0; i < SkirtPuffs; i++, index++)
        {
            float seed = Mathf.Repeat(i * 0.618034f, 1f);
            float reach = WaveReach(progress) * (0.82f + 0.13f * seed);
            Vector3 position = waveOrigin - transform.position + Around(i * (2f * Mathf.PI / SkirtPuffs)) * reach
                + Vector3.up * radius * (0.03f + 0.09f * seed) * progress;
            float size = radius * (0.32f + 0.88f * progress) * (0.78f + 0.34f * seed);
            Draw(cloud[index], position, size, facing, 68f * seed + age * 8f, SmokeTint(Smooth(0f, 0.62f, progress), 0.52f, seed),
                Smooth(0f, 0.12f, progress) * (1f - Smooth(0.95f, 2.6f, age)) * 0.86f);
        }
        for (int i = 0; i < fire.Length; i++)
        {
            float seed = Mathf.Repeat(i * 0.618034f + 0.3f, 1f);
            bool inCap = i >= 6;
            Vector3 position = inCap
                ? Vector3.up * (capHeight - capWidth * (0.15f + 0.13f * seed))
                    + Around(i * 2.39996f + age * 0.3f) * capWidth * (0.28f + 0.5f * seed)
                : Vector3.up * capHeight * ((i + 0.5f) / 6f) * 0.85f;
            float size = inCap ? capWidth * (0.78f + 0.52f * seed) : radius * (0.58f + 0.16f * seed);
            float heatLeft = inCap ? glowing * 0.72f : Mathf.Exp(-age * 0.85f);
            Color tint = Color.Lerp(flashColor, i % 4 == 0 ? energy : ember, Smooth(0.18f, 0.88f, age));
            Draw(fire[i], position, size, facing, 70f * seed + age * 20f, tint, heatLeft * fade);
        }
    }

    private static float Smooth(float start, float end, float value) =>
        Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(start, end, value));

    // A dense, uneven shell with a hot inner edge. The lower lobes cool first.
    private void DrawSphere(Quaternion facing)
    {
        float span = fullHeat ? 2.05f : Mathf.Lerp(0.8f, 1.15f, power);
        float burst = Mathf.Clamp01(age / span);
        float swell = 1f - Mathf.Exp(-burst * 7.4f);
        float reach = radius * (fullHeat ? 1.12f : 0.68f) * swell;
        float coreFade = Smooth(0.01f, 0.08f, burst) * (1f - Smooth(0.48f, 0.90f, burst));
        Vector3 center = Vector3.up * radius * (0.10f + 0.56f * swell);
        Draw(fireballCore, center, reach * 2.05f, facing, burst * 15f,
            Color.Lerp(flashColor, energy, Smooth(0.04f, 0.45f, burst)), coreFade * 0.95f);
        Draw(fireballLight, center, reach * 2.5f, facing, -burst * 12f,
            Color.Lerp(flashColor, energy, Smooth(0.03f, 0.35f, burst)), coreFade * 0.82f);
        for (int i = 0; i < dome.Length; i++)
        {
            float y = 1f - (i + 0.5f) / dome.Length;
            float seed = Mathf.Repeat(i * 0.347f, 1f);
            Vector3 direction = Around(i * 2.39996f) * Mathf.Sqrt(1f - y * y) + Vector3.up * y;
            Vector3 position = direction * reach * (0.71f + 0.29f * seed)
                + Vector3.up * radius * (0.06f + burst * burst * (fullHeat ? 0.8f : 0.18f));
            float cool = Smooth(0.38f, 0.95f, burst + seed * 0.20f - y * 0.20f);
            Color tint = Color.Lerp(flashColor, Color.Lerp(energy, ember, seed), Smooth(0.02f, 0.42f, burst));
            tint = Color.Lerp(tint, Color.Lerp(smokeShadow, smokeHighlight, y), cool);
            float opacity = Smooth(0.005f, 0.09f, burst) * (1f - Smooth(0.57f, 1f, burst));
            Draw(dome[i], position, radius * (0.30f + 0.83f * swell) * (0.76f + 0.31f * seed),
                facing, 64f * seed - 32f + burst * 36f, tint, opacity);
        }
        for (int i = 0; i < rays.Length; i++)
        {
            LineRenderer ray = rays[i];
            float seed = Mathf.Repeat(i * 0.618034f, 1f);
            float time = Mathf.Clamp01(age / (span * (0.19f + 0.14f * seed)));
            ray.enabled = time < 1f && i < rays.Length * Mathf.Lerp(0.3f, 1f, power);
            if (!ray.enabled)
                continue;
            float y = 0.12f + 0.85f * Mathf.Repeat(i * 0.3677f, 1f);
            Vector3 direction = Around(i * 2.39996f) * Mathf.Sqrt(1f - y * y) + Vector3.up * y;
            float outward = 1f - Mathf.Pow(1f - time, 2.2f);
            ray.SetPosition(0, direction * radius * 0.82f * outward);
            ray.SetPosition(1, direction * radius * (fullHeat ? 1.88f : 1.34f) * (0.3f + 0.7f * outward) * (0.8f + 0.4f * seed));
            ray.widthMultiplier = radius * (fullHeat ? 0.09f : 0.07f) * (1f - time) * Mathf.Lerp(0.6f, 1f, power);
            SetColor(ray, Color.Lerp(Color.white, flashColor, time), (1f - time) * 0.95f);
        }
    }

    // Smoke glows with the blast's colour while hot and cools to soot, lit from above.
    private Color SmokeTint(float cool, float light, float seed)
    {
        Color hot = Color.Lerp(Color.Lerp(cloudGlow, ember, 0.30f), Color.white, 0.30f);
        Color soot = Color.Lerp(smokeShadow, smokeHighlight, Mathf.Clamp01(light * 0.85f + seed * 0.25f));
        return Color.Lerp(hot, soot, cool);
    }

    private static Vector3 Around(float angle) => new(Mathf.Cos(angle), 0f, Mathf.Sin(angle));

    private void Draw(SpriteRenderer puff, Vector3 localPosition, float size, Quaternion facing, float spin,
        Color tint, float alpha)
    {
        // Puffs thin out as the camera nears them, so a blast at Godzilla's feet never blacks out the screen.
        float clearance = Vector3.Distance(transform.TransformPoint(localPosition), eye) - size * 0.5f;
        alpha *= Mathf.Lerp(0.18f, 1f, Mathf.InverseLerp(2f, 14f, clearance));
        puff.enabled = alpha > 0.01f && size > 0.01f;
        if (!puff.enabled)
            return;
        puff.transform.localPosition = localPosition;
        puff.transform.rotation = facing * Quaternion.Euler(0f, 0f, spin);
        puff.transform.localScale = Vector3.one * size;
        tint.a = Mathf.Clamp01(alpha);
        puff.color = tint;
    }

    private static Sprite MakeCloudSprite()
    {
        const int size = 128;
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
            float billows = Mathf.PerlinNoise(p.x * 2.4f + 8.4f, p.y * 2.4f + 17.1f);
            float lumps = Mathf.PerlinNoise(p.x * 4.6f + 3.3f, p.y * 4.6f + 11.8f);
            float grain = Mathf.PerlinNoise(p.x * 9.1f + 21.6f, p.y * 9.1f + 4.2f);
            // Break up the outline and shade ridges with a directional difference
            // of the same noise field. Baked once and shared by all detonations.
            float detail = Mathf.PerlinNoise(p.x * 19f + 1.2f, p.y * 19f + 7.4f);
            float edge = p.magnitude + (billows - 0.5f) * 0.43f + (lumps - 0.5f) * 0.24f
                + (grain - 0.5f) * 0.13f + (detail - 0.5f) * 0.06f;
            float alpha = (1f - Smooth(0.56f, 0.84f, edge)) * (1f - Smooth(0.86f, 1f, p.magnitude));
            float slope = lumps - Mathf.PerlinNoise(p.x * 4.6f + 3.18f, p.y * 4.6f + 12.04f);
            float folds = Mathf.Clamp01(0.73f + slope * 0.5f + (grain - 0.5f) * 0.25f
                + (detail - 0.5f) * 0.17f + p.y * 0.34f - (billows - 0.5f) * 0.44f);
            pixels[y * size + x] = new Color(folds, folds, folds, alpha);
        }
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), size);
    }

    private static Sprite MakeGlowSprite()
    {
        const int size = 96;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            name = "Atomic blast glow",
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            Vector2 p = new Vector2(x, y) / (size - 1f) * 2f - Vector2.one;
            float noise = Mathf.PerlinNoise(p.x * 3.1f + 2.2f, p.y * 3.1f + 9.7f);
            float falloff = Mathf.Clamp01(1f - p.magnitude);
            float alpha = Mathf.Pow(falloff, 1.5f) * Mathf.Lerp(0.6f, 1f, noise);
            pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
        }
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), size, 0, SpriteMeshType.FullRect);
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
