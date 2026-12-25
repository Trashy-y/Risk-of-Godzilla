using System.Collections.Generic;
using RoR2;
using UnityEngine;
using UnityEngine.Rendering;

namespace Riftmaw.Shin;

// The look of his atomic breath, after the film: black smoke spills over the ground, it catches and becomes a flood of fire, the fire
// turns violet as it is squeezed thinner and thinner, and what is left is a hair-thin, white-hot beam. Where the beam has cut, the
// ground goes up a moment later.
internal sealed class ShinBreath : MonoBehaviour
{
    private static readonly Color Violet = new(0.50f, 0.16f, 1f), Orange = new(1f, 0.46f, 0.12f);
    private static Material haloLook, coreLook, flameLook;

    private const int Points = 14;
    private const float Delay = 0.24f;
    private float size, scroll, birth;
    private Puffs smoke, fireStream, violetStream, fireFlood, violetFlood, embers, haze, flare;
    private LineRenderer halo, sheath, core;
    private Light mouthLight, backLight, groundLight;
    private readonly Vector3[] path = new Vector3[Points];
    private readonly Queue<(Vector3 At, Vector3 Up, float When)> cuts = new();
    private Vector3 lastCut;
    private float nextCut;

    // One particle system whose puffs are placed by hand, at a steady rate whatever the frame rate.
    private sealed class Puffs
    {
        internal readonly ParticleSystem System;
        private float owed;

        internal Puffs(Transform parent, string name, SprayKind look, int most, float drag, float rise, Gradient fade, AnimationCurve swell, float stretch = 0f)
        {
            System = new GameObject(name).AddComponent<ParticleSystem>();
            System.transform.SetParent(parent, false);
            var main = System.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = most;
            main.gravityModifier = -rise;
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            var emission = System.emission;
            emission.enabled = false;
            if (drag > 0f)
            {
                var slow = System.limitVelocityOverLifetime;
                slow.enabled = true;
                slow.limit = 0.5f;
                slow.dampen = drag;
            }
            var colour = System.colorOverLifetime;
            colour.enabled = true;
            colour.color = fade;
            var grow = System.sizeOverLifetime;
            grow.enabled = true;
            grow.size = new ParticleSystem.MinMaxCurve(1f, swell);
            var renderer = System.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = look == SprayKind.Fire && flameLook ? flameLook : ShinSpray.Look(look);
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            // Fire always burns in front of the smoke; left to sort themselves they would trade places from frame to frame.
            renderer.sortingFudge = look == SprayKind.Smoke ? 80f : -40f;
            if (stretch > 0f)
            {
                renderer.renderMode = ParticleSystemRenderMode.Stretch;
                renderer.lengthScale = stretch;
                renderer.velocityScale = 0.03f;
            }
            System.Play();
        }

        internal int Due(float perSecond, float dt)
        {
            owed = Mathf.Min(owed + perSecond * dt, 24f);
            int count = (int)owed;
            owed -= count;
            return count;
        }

        internal void Emit(Vector3 at, Vector3 velocity, float size, float life, Color colour) =>
            System.Emit(new ParticleSystem.EmitParams { position = at, velocity = velocity, startSize = size, startLifetime = life, startColor = colour }, 1);
    }

    internal static ShinBreath Create(float size)
    {
        var breath = new GameObject("Shin Atomic Breath").AddComponent<ShinBreath>();
        breath.size = size;
        breath.Build();
        return breath;
    }

    private void Build()
    {
        birth = Time.time;
        if (!flameLook && ShinSpray.Look(SprayKind.Fire))
        {
            flameLook = new Material(ShinSpray.Look(SprayKind.Fire)) { name = "Shin breath flame" };
            flameLook.SetFloat("_Boost", 1.6f);
        }
        var swell = AnimationCurve.EaseInOut(0f, 0.45f, 1f, 1.6f);
        var steady = AnimationCurve.Linear(0f, 0.7f, 1f, 1.5f);
        var burning = Fade(1f, (0f, Color.white), (0.4f, new Color(1f, 0.86f, 0.7f)), (0.75f, new Color(0.9f, 0.66f, 0.45f)), (1f, new Color(0.5f, 0.27f, 0.16f)));
        var glowing = Fade(1f, (0f, Color.white), (0.5f, new Color(0.9f, 0.7f, 1f)), (1f, new Color(0.45f, 0.3f, 0.8f)));
        var sooty = Fade(0.9f, (0f, Color.white), (1f, new Color(0.7f, 0.7f, 0.7f)));
        smoke = new Puffs(transform, "Smoke", SprayKind.Smoke, 520, 0.05f, 0.015f, sooty, swell);
        fireFlood = new Puffs(transform, "Fire flood", SprayKind.Fire, 460, 0.055f, 0.10f, burning, swell);
        violetFlood = new Puffs(transform, "Violet flood", SprayKind.Fire, 200, 0.055f, 0.08f, glowing, swell);
        fireStream = new Puffs(transform, "Fire stream", SprayKind.Fire, 320, 0f, 0f, burning, steady, 1.5f);
        violetStream = new Puffs(transform, "Violet stream", SprayKind.Fire, 320, 0f, 0f, glowing, steady, 2f);
        embers = new Puffs(transform, "Embers", SprayKind.Fire, 260, 0.02f, 0.12f, burning, AnimationCurve.Linear(0f, 1f, 1f, 0.2f));
        haze = new Puffs(transform, "Haze", SprayKind.Fire, 60, 0.03f, 0f, glowing, swell);
        flare = new Puffs(transform, "Flare", SprayKind.Fire, 30, 0f, 0f, glowing, AnimationCurve.Linear(0f, 1f, 1f, 0.8f));

        if (!haloLook)
        {
            haloLook = RiftmawArt.Glow("Shin breath halo", RiftmawArt.BeamTexture());
            coreLook = RiftmawArt.Glow("Shin breath core", RiftmawArt.BeamTexture());
            if (coreLook) coreLook.SetFloat("_Boost", 4f);
        }
        halo = Ribbon("Halo", new Color(0.46f, 0.14f, 1f, 0.42f), haloLook);
        sheath = Ribbon("Sheath", new Color(0.80f, 0.42f, 1f, 0.95f), haloLook);
        core = Ribbon("Core", new Color(1f, 0.95f, 1f, 1f), coreLook);
        mouthLight = Lamp("Mouth light", Orange, 16f);
        backLight = Lamp("Back light", Violet, 13f);
        groundLight = Lamp("Ground light", Orange, 24f);
    }

    private LineRenderer Ribbon(string name, Color colour, Material look)
    {
        var line = RiftmawArt.Line(transform, name, colour, 1f);
        line.positionCount = Points;
        line.textureMode = LineTextureMode.Tile;
        // Pinched where it leaves his mouth.
        line.widthCurve = new AnimationCurve(new Keyframe(0f, 0.38f), new Keyframe(0.16f, 0.9f), new Keyframe(1f, 1.15f));
        if (look) line.sharedMaterial = look;
        return line;
    }

    private Light Lamp(string name, Color colour, float range)
    {
        var lamp = new GameObject(name).AddComponent<Light>();
        lamp.transform.SetParent(transform, false);
        lamp.type = LightType.Point;
        lamp.color = colour;
        lamp.range = range * size;
        lamp.intensity = 0f;
        lamp.shadows = LightShadows.None;
        return lamp;
    }

    private static Gradient Fade(float peak, params (float At, Color Colour)[] keys)
    {
        var gradient = new Gradient();
        gradient.SetKeys(System.Array.ConvertAll(keys, k => new GradientColorKey(k.Colour, k.At)),
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(peak, 0.1f), new GradientAlphaKey(peak * 0.6f, 0.55f), new GradientAlphaKey(0f, 1f) });
        return gradient;
    }

    // smoking and burning: how hard each pours, 0 to 1. heat: 0 while the fire is orange, 1 once it has turned violet and pinched to a thread.
    internal void Pour(Vector3 mouth, Vector3 direction, float smoking, float burning, float heat)
    {
        float dt = Time.deltaTime;
        bool landed = Physics.Raycast(mouth, direction, out var ground, 22f * size, LayerIndex.world.mask, QueryTriggerInteraction.Ignore);
        Vector3 end = landed ? ground.point : mouth + direction * (22f * size), up = landed ? ground.normal : Vector3.up;
        float drop = Vector3.Distance(mouth, end);
        Vector3 ahead = Vector3.ProjectOnPlane(direction, up).normalized, aside = Vector3.Cross(up, ahead);

        if (smoking > 0f)
        {
            float pace = 13f * size;
            for (int i = smoke.Due(150f * smoking, dt); i > 0; i--)
                smoke.Emit(mouth + Random.insideUnitSphere * (0.25f * size), (direction + Random.insideUnitSphere * 0.13f) * pace, Random.Range(1.3f, 2.4f) * size, drop / pace * 1.9f, Soot());
            if (landed && Time.time - birth > drop / pace)
                for (int i = smoke.Due(190f * smoking, dt); i > 0; i--)
                    smoke.Emit(end + up * (0.5f * size) + aside * (Random.Range(-1f, 1f) * size), (ahead * Random.Range(1f, 20f) + aside * Random.Range(-11f, 11f) + up * Random.Range(0f, 1.6f)) * size,
                        Random.Range(3f, 5.6f) * size, Random.Range(1.8f, 3.4f), Soot());
        }
        if (burning > 0f)
        {
            float pace = Mathf.Lerp(30f, 55f, heat) * size, wide = Mathf.Lerp(1f, 0.22f, heat * heat);
            Jet(fireStream, 260f * burning * (1f - heat), new Color(1f, 0.70f, 0.30f), 0.075f);
            Jet(violetStream, 210f * burning * Mathf.Clamp01(heat * 2.2f), Color.Lerp(new Color(1f, 0.45f, 0.62f), new Color(0.82f, 0.48f, 1f), heat), 0.05f);
            if (landed)
            {
                Flood(fireFlood, 230f * burning * (1f - heat), new Color(1f, 0.60f, 0.24f, 0.95f), 1f);
                Flood(violetFlood, 60f * burning * Mathf.Clamp01(heat * 2f) * (1.3f - heat), new Color(0.85f, 0.26f, 0.75f, 0.6f), 0.7f);
                Sparks(end, up, burning * 60f);
            }

            void Jet(Puffs jet, float rate, Color colour, float spread)
            {
                for (int i = jet.Due(rate, dt); i > 0; i--)
                    jet.Emit(mouth + direction * (Random.value * pace * dt + 0.9f * wide * size) + Random.insideUnitSphere * (0.28f * wide * size), (direction + Random.insideUnitSphere * (spread * wide)) * pace,
                        Random.Range(1f, 1.8f) * wide * size, drop / pace * 1.8f, colour);
            }

            void Flood(Puffs flood, float rate, Color colour, float scale)
            {
                for (int i = flood.Due(rate, dt); i > 0; i--)
                    flood.Emit(end + up * (0.6f * size) + aside * (Random.Range(-1f, 1f) * wide * size), (ahead * Random.Range(1f, 27f) + aside * Random.Range(-14f, 14f) * wide + up * Random.Range(0.3f, 4.5f)) * size,
                        Random.Range(2.6f, 5.4f) * size * scale, Random.Range(1f, 2.1f), colour);
            }
        }
        Glare(mouth, Color.Lerp(new Color(1f, 0.6f, 0.3f, 0.6f), new Color(0.8f, 0.5f, 1f, 0.8f), heat), burning * Mathf.Lerp(1.5f, 0.9f, heat), dt);
        Shine(mouthLight, mouth + direction * size, Color.Lerp(Orange, Violet, heat), burning * 6f);
        Shine(groundLight, end + up * size, Color.Lerp(Orange, Violet, heat), landed ? burning * 9f : 0f);
    }

    // The beam itself. power fades it in and out.
    internal void Beam(Vector3 mouth, Vector3 direction, float length, bool landed, float power)
    {
        float dt = Time.deltaTime, now = Time.time;
        Vector3 end = mouth + direction * length, side = Vector3.Cross(direction, Vector3.up).normalized, over = Vector3.Cross(side, direction);
        for (int i = 0; i < Points; i++)
        {
            float t = i / (Points - 1f), shiver = 0.05f * size * Mathf.Min(1f, t * 5f);
            path[i] = Vector3.Lerp(mouth, end, t * t * 0.5f + t * 0.5f)
                + side * ((Mathf.PerlinNoise(now * 31f, i * 1.7f) - 0.5f) * shiver * 2f) + over * ((Mathf.PerlinNoise(i * 1.7f, now * 31f) - 0.5f) * shiver * 2f);
        }
        float flicker = 1f + 0.10f * Mathf.Sin(now * 83f) + 0.06f * Mathf.Sin(now * 47f);
        Draw(halo, 2.4f * flicker);
        Draw(sheath, 0.80f * flicker);
        Draw(core, 0.40f);
        scroll -= dt * 9f;
        if (haloLook) haloLook.mainTextureOffset = new Vector2(scroll, 0f);
        if (coreLook) coreLook.mainTextureOffset = new Vector2(scroll * 1.6f, 0f);

        Glare(mouth, new Color(0.86f, 0.62f, 1f, 1f), 1.15f * power, dt);
        for (int i = haze.Due(9f * power, dt); i > 0; i--)
            haze.Emit(mouth - direction * (Random.Range(-1f, 4f) * size) + Random.insideUnitSphere * (1.6f * size), Random.insideUnitSphere * (0.8f * size) + Vector3.up * 0.4f,
                Random.Range(3f, 5.5f) * size, Random.Range(1f, 1.8f), new Color(0.50f, 0.17f, 0.85f, 0.045f));
        Shine(mouthLight, mouth + direction * (0.6f * size), Violet, 7f * power * flicker);
        Shine(groundLight, end - direction * size, Color.Lerp(Orange, Violet, 0.35f), landed ? 7f * power : 0f);

        if (landed && now >= nextCut && ((end - lastCut).sqrMagnitude > size * size || now >= nextCut + 0.10f))
        {
            nextCut = now + 0.045f;
            lastCut = end;
            cuts.Enqueue((end, -direction, now + Delay));
            Sparks(end, -direction, 130f);
            violetFlood.Emit(end - direction * 0.4f, Random.insideUnitSphere * 3f, 1.6f * size, 0.28f, new Color(0.9f, 0.6f, 1f, 0.9f));
        }

        void Draw(LineRenderer line, float width)
        {
            line.enabled = power > 0.01f;
            line.SetPositions(path);
            line.widthMultiplier = width * size * power;
        }
    }

    internal void HideBeam() => halo.enabled = sheath.enabled = core.enabled = false;

    // The glow off his back plates.
    internal void Back(Vector3 at, float power) => Shine(backLight, at, Violet, power * (4.5f + 0.8f * Mathf.Sin(Time.time * 37f)));

    // What still hangs from his mouth when the beam has died.
    internal void Wisps(Vector3 mouth, Vector3 direction, float amount)
    {
        for (int i = smoke.Due(26f * amount, Time.deltaTime); i > 0; i--)
            smoke.Emit(mouth, direction * (Random.Range(1f, 3f) * size) + Vector3.up * Random.Range(0.4f, 1.4f), Random.Range(0.6f, 1.2f) * size, Random.Range(0.8f, 1.5f), new Color(0.22f, 0.18f, 0.26f, 0.7f));
        Shine(mouthLight, mouth, Violet, 2.5f * amount);
        Shine(groundLight, groundLight.transform.position, Orange, 4f * amount);
    }

    internal void Finish()
    {
        HideBeam();
        mouthLight.enabled = backLight.enabled = groundLight.enabled = false;
        enabled = true;
        Destroy(gameObject, 3.2f);
    }

    private void Update()
    {
        while (cuts.Count > 0 && cuts.Peek().When <= Time.time)
        {
            var (at, up, _) = cuts.Dequeue();
            for (int i = 0; i < 4; i++)
                fireFlood.Emit(at + Random.insideUnitSphere * (0.5f * size), (up * Random.Range(1f, 5f) + Vector3.up * Random.Range(2f, 8f) + Random.insideUnitSphere * 3f) * size,
                    Random.Range(1.4f, 2.8f) * size, Random.Range(0.45f, 0.9f), new Color(1f, 0.52f, 0.18f, 0.9f));
            smoke.Emit(at, Vector3.up * (Random.Range(2f, 5f) * size), Random.Range(1.6f, 2.6f) * size, Random.Range(1f, 1.7f), Soot());
        }
    }

    private void Sparks(Vector3 at, Vector3 up, float rate)
    {
        for (int i = embers.Due(rate, Time.deltaTime); i > 0; i--)
            embers.Emit(at, (up * Random.Range(2f, 9f) + Vector3.up * Random.Range(1f, 7f) + Random.insideUnitSphere * 6f) * size, Random.Range(0.12f, 0.3f) * size, Random.Range(0.5f, 1.3f), new Color(1f, 0.66f, 0.3f, 1f));
    }

    private void Glare(Vector3 mouth, Color colour, float width, float dt)
    {
        if (width <= 0.02f) return;
        for (int i = flare.Due(36f, dt); i > 0; i--) flare.Emit(mouth, Vector3.zero, width * Random.Range(1.4f, 2f) * size, 0.09f, colour);
    }

    private static void Shine(Light lamp, Vector3 at, Color colour, float power)
    {
        lamp.enabled = power > 0.02f;
        lamp.transform.position = at;
        lamp.color = colour;
        lamp.intensity = power;
    }

    private static Color Soot()
    {
        float shade = Random.Range(0.035f, 0.10f);
        return new Color(shade * 1.1f, shade, shade * 1.1f, Random.Range(0.7f, 0.95f));
    }
}
