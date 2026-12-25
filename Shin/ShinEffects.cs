using System.Collections.Generic;
using RoR2;
using UnityEngine;
using UnityEngine.Rendering;

namespace Riftmaw.Shin;

// A quick white beam in a violet glow, like the ones off his back.
internal sealed class ShinBeam : MonoBehaviour
{
    private static readonly Color Violet = new(0.50f, 0.24f, 1f, 0.60f), Hot = new(1f, 0.93f, 0.92f, 1f);
    private static Material glow;
    private LineRenderer outer, core;
    private float width, life = -1f, age;

    internal static ShinBeam Create()
    {
        var beam = new GameObject("Shin Beam").AddComponent<ShinBeam>();
        if (!glow) glow = RiftmawArt.Glow("Shin beam", RiftmawArt.BeamTexture());
        beam.outer = Line("Glow", Violet);
        beam.core = Line("Core", Hot);
        return beam;

        LineRenderer Line(string name, Color color)
        {
            var line = RiftmawArt.Line(beam.transform, name, color, 1f);
            if (glow) line.sharedMaterial = glow;
            return line;
        }
    }

    internal static void Flash(Vector3 from, Vector3 to, float width, float seconds)
    {
        var beam = Create();
        beam.Set(from, to, width);
        beam.life = seconds;
    }

    internal void Set(Vector3 from, Vector3 to, float thickness)
    {
        width = thickness;
        foreach (var line in new[] { outer, core })
        {
            line.enabled = true;
            line.SetPosition(0, from);
            line.SetPosition(1, to);
        }
        Widths(1f);
    }

    private void Widths(float scale)
    {
        float flicker = 1f + 0.12f * Mathf.Sin(Time.time * 71f);
        outer.widthMultiplier = width * 2.2f * scale * flicker;
        core.widthMultiplier = width * 0.75f * scale;
    }

    private void Update()
    {
        if (life < 0f)
        {
            Widths(1f);
            return;
        }
        age += Time.deltaTime;
        if (age >= life) Destroy(gameObject);
        else Widths(1f - age / life);
    }
}

internal enum SprayKind { Steam, Smoke, Fire }

// Clouds of soft puffs for steam, smoke and fire.
internal sealed class ShinSpray : MonoBehaviour
{
    private static Texture2D puff;
    private static readonly Material[] materials = new Material[3];
    private ParticleSystem particles;
    private float rate;

    internal static ShinSpray Create(SprayKind kind, float speed, float size, float spread, float perSecond)
    {
        var spray = new GameObject($"Shin {kind}").AddComponent<ShinSpray>();
        spray.rate = perSecond;
        spray.particles = spray.gameObject.AddComponent<ParticleSystem>();
        var main = spray.particles.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.55f, speed);
        main.startLifetime = kind == SprayKind.Fire ? new ParticleSystem.MinMaxCurve(0.35f, 0.7f) : new ParticleSystem.MinMaxCurve(0.8f, 1.6f);
        main.startSize = new ParticleSystem.MinMaxCurve(size * 0.6f, size * 1.2f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.maxParticles = 700;
        main.gravityModifier = kind == SprayKind.Fire ? 0f : -0.05f;
        var shape = spray.particles.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = spread;
        shape.radius = size * 0.2f;
        var emission = spray.particles.emission;
        emission.rateOverTime = 0f;
        var drag = spray.particles.limitVelocityOverLifetime;
        drag.enabled = true;
        drag.dampen = 0.09f;
        drag.limit = speed * 0.25f;
        var growth = spray.particles.sizeOverLifetime;
        growth.enabled = true;
        growth.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.35f, 1f, 1.7f));
        var fade = spray.particles.colorOverLifetime;
        fade.enabled = true;
        fade.color = Colors(kind);
        var renderer = spray.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = Look(kind);
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        spray.particles.Play();
        return spray;
    }

    internal static void Burst(Vector3 at, SprayKind kind, int count, float speed)
    {
        var spray = Create(kind, speed, 2.2f, 88f, 0f);
        spray.Aim(at, Vector3.up);
        spray.particles.Emit(count);
        spray.Finish();
    }

    // Sparks placed one at a time; they shrink away on their own.
    internal static ShinSpray CreateMotes(Color color, float size)
    {
        var spray = Create(SprayKind.Fire, 1f, size, 10f, 0f);
        spray.name = "Shin motes";
        var main = spray.particles.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.6f);
        main.maxParticles = 80;
        var drag = spray.particles.limitVelocityOverLifetime;
        drag.enabled = false;
        var growth = spray.particles.sizeOverLifetime;
        growth.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0.1f));
        var gradient = new Gradient();
        gradient.SetKeys(new[] { new GradientColorKey(color, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.35f), new GradientAlphaKey(0f, 1f) });
        var fade = spray.particles.colorOverLifetime;
        fade.color = gradient;
        return spray;
    }

    internal void Mote(Vector3 position, Vector3 velocity) =>
        particles.Emit(new ParticleSystem.EmitParams { position = position, velocity = velocity }, 1);

    internal void Aim(Vector3 position, Vector3 direction) =>
        transform.SetPositionAndRotation(position, Quaternion.LookRotation(direction));

    internal void Emit(bool on)
    {
        var emission = particles.emission;
        emission.rateOverTime = on ? rate : 0f;
    }

    internal void Finish()
    {
        Emit(false);
        Destroy(gameObject, 2f);
    }

    private static Gradient Colors(SprayKind kind)
    {
        var (a, b, c) = kind switch
        {
            SprayKind.Fire => (new Color(1f, 0.78f, 0.42f), new Color(1f, 0.30f, 0.07f), new Color(0.38f, 0.05f, 0.30f)),
            SprayKind.Smoke => (new Color(0.16f, 0.13f, 0.15f), new Color(0.11f, 0.10f, 0.11f), new Color(0.07f, 0.07f, 0.07f)),
            _ => (new Color(0.95f, 0.88f, 0.85f), new Color(0.75f, 0.70f, 0.70f), new Color(0.55f, 0.53f, 0.55f))
        };
        float peak = kind == SprayKind.Fire ? 0.9f : kind == SprayKind.Smoke ? 0.75f : 0.4f;
        var gradient = new Gradient();
        gradient.SetKeys(new[] { new GradientColorKey(a, 0f), new GradientColorKey(b, 0.4f), new GradientColorKey(c, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(peak, 0.12f), new GradientAlphaKey(peak * 0.5f, 0.5f), new GradientAlphaKey(0f, 1f) });
        return gradient;
    }

    internal static Texture2D Puff()
    {
        if (!puff)
        {
            const int size = 64;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                var p = new Vector2((x + 0.5f) / size * 2f - 1f, (y + 0.5f) / size * 2f - 1f);
                float noise = Mathf.PerlinNoise(p.x * 2.6f + 7f, p.y * 2.6f + 3f) * 0.6f + Mathf.PerlinNoise(p.x * 6f + 1f, p.y * 6f + 9f) * 0.4f;
                float alpha = Mathf.SmoothStep(0f, 1f, 1f - p.magnitude) * Mathf.Clamp01(0.35f + noise);
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(255f * Mathf.Clamp01(alpha)));
            }
            puff = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = "Shin puff", wrapMode = TextureWrapMode.Clamp };
            puff.SetPixels32(pixels);
            puff.Apply(true, true);
        }
        return puff;
    }

    private static Material Look(SprayKind kind)
    {
        if (materials[(int)kind]) return materials[(int)kind];
        var material = RiftmawArt.Glow($"Shin {kind}", Puff());
        if (material && kind != SprayKind.Fire) material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        return materials[(int)kind] = material;
    }
}

// The scalding blood his gills leave on the ground. It hurts and slows whatever stands in it.
internal sealed class ShinPool : MonoBehaviour
{
    private CharacterBody owner;
    private float radius, ends, nextTick;
    private DamageSource source;

    internal static void Spawn(CharacterBody owner, Vector3 position, float radius, float seconds, DamageSource source)
    {
        var pool = new GameObject("Shin Blood Pool").AddComponent<ShinPool>();
        pool.transform.position = position;
        pool.owner = owner;
        pool.radius = radius;
        pool.ends = Time.fixedTime + seconds;
        pool.source = source;
    }

    private void FixedUpdate()
    {
        if (!owner || Time.fixedTime >= ends)
        {
            Destroy(gameObject);
            return;
        }
        if (Time.fixedTime < nextTick) return;
        nextTick = Time.fixedTime + 0.5f;
        ShinDamage.Blast(owner, transform.position + Vector3.up * 0.6f, radius, 0.45f, 0.2f, 0f, DamageType.SlowOnHit, true, source,
            box => box.collider.ClosestPoint(transform.position).y < transform.position.y + 1.8f);
    }
}
