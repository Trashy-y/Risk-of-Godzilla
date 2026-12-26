using System.Collections.Generic;
using RoR2;
using UnityEngine;
using UnityEngine.Rendering;

namespace Riftmaw.Shin;

// What his weight does to the ground: it splits, throws up rock and rolls dust away from him, all in the ground's own colour.
// One set of particles serves every blow on the stage; only the cracks are made fresh each time.
internal sealed class ShinImpact : MonoBehaviour
{
    private static ShinImpact stage;
    private static readonly int Tint = Shader.PropertyToID("_Color");
    private static Material stone;
    private ShinBreath.Puffs dust, flash, chips;
    private ParticleSystem rocks;
    private ParticleSystemRenderer rockLook;
    private MaterialPropertyBlock paint;

    private static ShinImpact Stage
    {
        get
        {
            if (stage) return stage;
            stage = new GameObject("Shin Impacts").AddComponent<ShinImpact>();
            stage.Build();
            return stage;
        }
    }

    private void Build()
    {
        paint = new MaterialPropertyBlock();
        dust = new ShinBreath.Puffs(transform, "Dust", ShinBreath.Cloud, 700, 0.06f, 0.006f, ShinBreath.Fade(0.8f, (0f, Color.white), (1f, Color.white)), AnimationCurve.EaseInOut(0f, 0.4f, 1f, 1.8f), 50f);
        flash = new ShinBreath.Puffs(transform, "Flash", ShinBreath.Glare, 40, 0f, 0f, ShinBreath.Fade(1f, (0f, Color.white), (1f, Color.white)), AnimationCurve.Linear(0f, 1f, 1f, 0.5f), -60f, sheet: false);
        chips = new ShinBreath.Puffs(transform, "Chips", ShinBreath.Soft, 200, 0f, -1.2f, ShinBreath.Fade(1f, (0f, Color.white), (1f, new Color(0.8f, 0.4f, 0.3f))), AnimationCurve.Linear(0f, 1f, 1f, 0.2f), -50f, 2.4f, sheet: false);
        if (!stone)
        {
            stone = RiftmawArt.Material("Shin rubble", Color.white);
            stone.SetFloat("_Smoothness", 0.05f);
        }
        rocks = new GameObject("Rocks").AddComponent<ParticleSystem>();
        rocks.transform.SetParent(transform, false);
        var main = rocks.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 260;
        main.gravityModifier = 1.7f;
        main.startRotation3D = true;
        var emission = rocks.emission;
        emission.enabled = false;
        var spin = rocks.rotationOverLifetime;
        spin.enabled = spin.separateAxes = true;
        spin.x = spin.y = spin.z = new ParticleSystem.MinMaxCurve(-5f, 5f);
        var shrink = rocks.sizeOverLifetime;
        shrink.enabled = true;
        shrink.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.75f, 1f), new Keyframe(1f, 0f)));
        var bounce = rocks.collision;
        bounce.enabled = true;
        bounce.type = ParticleSystemCollisionType.World;
        bounce.mode = ParticleSystemCollisionMode.Collision3D;
        bounce.collidesWith = LayerIndex.world.mask;
        bounce.quality = ParticleSystemCollisionQuality.Medium;
        bounce.bounce = 0.28f;
        bounce.dampen = 0.45f;
        bounce.radiusScale = 0.5f;
        rockLook = rocks.GetComponent<ParticleSystemRenderer>();
        rockLook.renderMode = ParticleSystemRenderMode.Mesh;
        rockLook.SetMeshes(new[] { Rock(1), Rock(2), Rock(3), Rock(4) });
        rockLook.enableGPUInstancing = false;
        rockLook.sharedMaterial = stone;
        rockLook.shadowCastingMode = ShadowCastingMode.On;
        rocks.Play();
    }

    private static readonly Dictionary<int, Mesh> shapes = new();

    // A lump with flat faces: a box whose corners have been knocked about.
    private static Mesh Rock(int seed)
    {
        if (shapes.TryGetValue(seed, out var made) && made) return made;
        var random = new System.Random(seed);
        var corner = new Vector3[8];
        for (int i = 0; i < 8; i++)
            corner[i] = new Vector3((i & 1) - 0.5f, (i >> 1 & 1) - 0.5f, (i >> 2 & 1) - 0.5f) * (0.62f + 0.6f * (float)random.NextDouble());
        int[] quads = { 0, 2, 3, 1, 4, 5, 7, 6, 0, 1, 5, 4, 2, 6, 7, 3, 0, 4, 6, 2, 1, 3, 7, 5 };
        var points = new Vector3[24];
        var faces = new int[36];
        for (int q = 0; q < 6; q++)
        {
            for (int k = 0; k < 4; k++) points[q * 4 + k] = corner[quads[q * 4 + k]];
            int[] two = { 0, 1, 2, 0, 2, 3 };
            for (int k = 0; k < 6; k++) faces[q * 6 + k] = q * 4 + two[k];
        }
        var mesh = new Mesh { name = "Shin rock", vertices = points, triangles = faces };
        mesh.RecalculateNormals();
        return shapes[seed] = mesh;
    }

    private static bool Under(Vector3 at, float size, out RaycastHit ground) =>
        Physics.Raycast(at + Vector3.up * (1.6f * size), Vector3.down, out ground, 11f * size, LayerIndex.world.mask, QueryTriggerInteraction.Ignore);

    private static Color Earth(in RaycastHit ground)
    {
        var surface = SurfaceDefProvider.GetObjectSurfaceDef(ground.collider, ground.point);
        // The colours surfaces are filed under are far louder than the surfaces themselves, so only a little of the hue is kept.
        var plain = new Color(0.66f, 0.575f, 0.475f);
        if (!surface) return plain;
        if (surface.name.Contains("Snow") || surface.name.Contains("Ice")) return new Color(0.86f, 0.89f, 0.93f);
        var colour = surface.approximateColor;
        float grey = Mathf.Clamp(colour.grayscale, 0.45f, 0.75f);
        return Color.Lerp(Color.Lerp(new Color(grey * 1.04f, grey, grey * 0.92f), colour, 0.05f), plain, 0.6f);
    }

    // Dust and steam are drawn without the stage's lights, so they are tinted here by how bright and what colour the place is.
    internal static Color Daylight
    {
        get
        {
            if (Time.time < nextLight && Time.time > nextLight - 1.1f) return daylight;
            nextLight = Time.time + 1f;
            var light = RenderSettings.ambientSkyColor;
            if (RenderSettings.sun) light += RenderSettings.sun.color * (0.35f * RenderSettings.sun.intensity);
            light *= 1.38f;
            float grey = light.grayscale, level = Mathf.Clamp(Mathf.Sqrt(grey), 0.6f, 1.1f);
            // Half of the tint, or coloured skies would dye the dust.
            return daylight = Color.Lerp(Color.white, light * (1f / Mathf.Max(grey, 0.01f)), 0.5f) * level;
        }
    }
    private static Color daylight;
    private static float nextLight = -10f;

    // Something of his comes down here. strength 1 is his whole weight.
    internal static void Slam(Vector3 at, float size, float strength)
    {
        if (!Under(at, size, out var ground)) return;
        var here = Stage;
        var earth = Earth(ground);
        Vector3 up = ground.normal, point = ground.point;
        float big = size * Mathf.Lerp(0.55f, 1f, strength);
        ShinCrack.Open(point, up, size * strength, earth * 0.16f);

        here.paint.SetColor(Tint, earth * 0.66f);
        here.rockLook.SetPropertyBlock(here.paint);
        for (int i = Mathf.RoundToInt(26f * strength); i > 0; i--)
        {
            Vector2 round = Random.insideUnitCircle.normalized;
            var out_ = new Vector3(round.x, 0f, round.y);
            here.rocks.Emit(new ParticleSystem.EmitParams
            {
                position = point + out_ * (Random.Range(0.3f, 1.5f) * big) + up * (0.2f * size),
                velocity = (out_ * Random.Range(1f, 4.5f) + Vector3.up * Random.Range(2.5f, 7.5f)) * big,
                startSize = Mathf.Lerp(0.12f, 0.62f, Random.value * Random.value) * big,
                startLifetime = Random.Range(1.3f, 2.4f),
                rotation3D = Random.insideUnitSphere * 180f
            }, 1);
        }
        // A ring rolling away over the ground, and a plume where he struck.
        int ring = Mathf.RoundToInt(44f * strength);
        float turn = Random.value * 6.28f;
        for (int i = 0; i < ring; i++)
        {
            float a = turn + i * 6.283f / ring;
            Vector3 way = Vector3.ProjectOnPlane(new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)), up).normalized;
            here.dust.Emit(point + way * (0.7f * big) + up * (0.35f * size), (way * Random.Range(7f, 13f) + up * Random.Range(0.1f, 1f)) * big, Random.Range(1.5f, 3f) * big, Random.Range(0.9f, 1.9f), Cloud(earth, 0.85f));
        }
        for (int i = Mathf.RoundToInt(20f * strength); i > 0; i--)
            here.dust.Emit(point + Random.insideUnitSphere * (0.8f * big), (Vector3.up * Random.Range(1.5f, 8f) + Random.insideUnitSphere * 2.5f) * big, Random.Range(1.2f, 2.5f) * big, Random.Range(0.8f, 1.6f), Cloud(earth, 0.8f));
    }

    // Something heavy sweeping by just above the ground, or dragging along it.
    internal static void Skid(Vector3 at, Vector3 motion, float size, float strength)
    {
        if (!Under(at, size, out var ground) || at.y - ground.point.y > 9f * size) return;
        var here = Stage;
        var earth = Earth(ground);
        for (int i = 0; i < 2; i++)
            here.dust.Emit(ground.point + Random.insideUnitSphere * (0.5f * size) + ground.normal * (0.3f * size), Vector3.ClampMagnitude(motion, 9f * size) * Random.Range(0.1f, 0.4f) + (Vector3.up * Random.Range(0.2f, 1.6f) + Random.insideUnitSphere) * size,
                Random.Range(1.2f, 2.4f) * size * strength, Random.Range(0.7f, 1.3f), Cloud(earth, 0.6f * strength));
    }

    // Scalding blood smokes where it flies.
    internal static void Steam(Vector3 at, Vector3 motion, float size)
    {
        var light = Daylight;
        float shade = Random.Range(0.72f, 0.95f);
        Stage.dust.Emit(at + Random.insideUnitSphere * (0.4f * size), motion + (Random.insideUnitSphere * 1.2f + Vector3.up * 0.8f) * size, Random.Range(1f, 2.2f) * size, Random.Range(0.6f, 1.3f), new Color(shade * light.r, shade * 0.88f * light.g, shade * 0.86f * light.b, Random.Range(0.25f, 0.45f)));
    }

    // A blow landing on something living: a white wink of light, and torn scraps.
    internal static void Hit(ShinRig rig, Vector3 at, Vector3 facing, float strength)
    {
        var here = Stage;
        float size = rig.Scale;
        bool bloody = rig.Form < 4;
        here.flash.Emit(at, Vector3.zero, (bloody ? 2.2f : 3f) * size * strength, 0.10f, bloody ? new Color(1f, 0.72f, 0.62f, 0.8f) : new Color(1f, 0.90f, 0.80f, 0.8f));
        if (bloody) rig.Spurt(at, Mathf.RoundToInt(48f * strength), 3.6f);
        for (int i = Mathf.RoundToInt(9f * strength); i > 0; i--)
            here.chips.Emit(at, (facing * Random.Range(1f, 7f) + Random.onUnitSphere * 5f + Vector3.up * 2f) * size, Random.Range(0.07f, 0.17f) * size, Random.Range(0.25f, 0.6f), new Color(1f, 0.62f, 0.42f, 1f));
        for (int i = 0; i < 4; i++)
            here.dust.Emit(at, (facing * 2f + Random.insideUnitSphere * 3f) * size, Random.Range(0.7f, 1.3f) * size * strength, Random.Range(0.3f, 0.6f), Cloud(new Color(0.5f, 0.45f, 0.42f), 0.35f));
    }

    private static Color Cloud(Color earth, float thick)
    {
        earth *= Daylight;
        float shade = Random.Range(0.8f, 1.15f);
        return new Color(earth.r * shade, earth.g * shade, earth.b * shade, thick * Random.Range(0.7f, 1.1f));
    }
}

// Cracks running out from one spot, laid over whatever ground is there. They race open, stay a while, and close.
internal sealed class ShinCrack : MonoBehaviour
{
    private const int Steps = 7;
    private const float Opens = 0.12f, Stays = 3.6f, Closes = 1.1f;
    private readonly List<Vector3> middles = new(), sides = new();
    private readonly List<float> along = new();
    private Vector3[] points;
    private Mesh mesh;
    private float age;
    private bool still;

    internal static void Open(Vector3 at, Vector3 up, float size, Color colour)
    {
        var crack = new GameObject("Shin crack").AddComponent<ShinCrack>();
        crack.Build(at, up, size, colour);
    }

    private void Build(Vector3 at, Vector3 up, float size, Color colour)
    {
        transform.position = at;
        var normals = new List<Vector3>();
        var faces = new List<int>();
        int arms = Random.Range(8, 11);
        float turn = Random.value * 360f;
        for (int i = 0; i < arms; i++)
        {
            Vector3 way = Quaternion.AngleAxis(turn + (i + Random.Range(-0.3f, 0.3f)) * 360f / arms, up) * Vector3.Cross(up, Mathf.Abs(up.x) < 0.8f ? Vector3.right : Vector3.forward).normalized;
            Run(at, way, Random.Range(1.7f, 3.8f) * size, Random.Range(0.16f, 0.30f) * size, 0f, true);
        }
        points = new Vector3[middles.Count];
        mesh = new Mesh { name = "Shin crack", vertices = points };
        mesh.SetNormals(normals);
        mesh.SetTriangles(faces, 0);
        mesh.bounds = new Bounds(Vector3.zero, Vector3.one * (10f * size));
        mesh.MarkDynamic();
        gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
        var look = gameObject.AddComponent<MeshRenderer>();
        look.sharedMaterial = Dark;
        look.shadowCastingMode = ShadowCastingMode.Off;
        var paint = new MaterialPropertyBlock();
        colour.a = 1f;
        paint.SetColor("_Color", colour);
        look.SetPropertyBlock(paint);
        Shape(0f, 1f);

        void Run(Vector3 from, Vector3 way, float length, float width, float begun, bool splits)
        {
            Vector3 spot = from;
            int first = middles.Count, laid = 0;
            for (int k = 0; k <= Steps; k++)
            {
                if (!Physics.Raycast(spot + up * (0.9f * size), -up, out var ground, 2f * size, LayerIndex.world.mask, QueryTriggerInteraction.Ignore)) break;
                float t = k / (float)Steps;
                Vector3 side = Vector3.Cross(ground.normal, way).normalized * (width * (1f - t) * Random.Range(0.6f, 1.25f));
                Vector3 mid = ground.point + ground.normal * 0.05f - at;
                for (int s = -1; s <= 1; s += 2)
                {
                    middles.Add(mid);
                    sides.Add(side * s);
                    along.Add(begun + t * (1f - begun));
                    normals.Add(ground.normal);
                }
                laid++;
                if (splits && k is 2 or 4 && Random.value < 0.6f)
                    pending.Add((ground.point, Quaternion.AngleAxis(Random.Range(28f, 60f) * (Random.value < 0.5f ? -1f : 1f), up) * way, length * (1f - t) * 0.65f, width * (1f - t) * 0.7f, t));
                way = Quaternion.AngleAxis(Random.Range(-24f, 24f), up) * way;
                spot = ground.point + way * (length / Steps);
            }
            for (int k = 0; k < laid - 1; k++)
            {
                int v = first + k * 2;
                faces.AddRange(new[] { v, v + 2, v + 1, v + 1, v + 2, v + 3, v, v + 1, v + 2, v + 1, v + 3, v + 2 });
            }
            if (!splits) return;
            var branches = pending.ToArray();
            pending.Clear();
            foreach (var b in branches) Run(b.At, b.Way, b.Length, b.Width, b.Begun, false);
        }
    }

    private readonly List<(Vector3 At, Vector3 Way, float Length, float Width, float Begun)> pending = new();
    private static Material dark;
    private static Material Dark
    {
        get
        {
            if (dark) return dark;
            dark = RiftmawArt.Material("Shin crack", Color.white);
            dark.SetFloat("_Smoothness", 0f);
            return dark;
        }
    }

    private void Shape(float open, float wide)
    {
        for (int i = 0; i < points.Length; i++)
            points[i] = middles[i] + sides[i] * (wide * Mathf.Clamp01((open - along[i]) * 4f + 0.02f));
        mesh.vertices = points;
    }

    private void Update()
    {
        age += Time.deltaTime;
        if (age >= Stays + Closes) Destroy(gameObject);
        else if (age > Stays) Shape(1.3f, 1f - (age - Stays) / Closes);
        else if (!still)
        {
            still = age >= Opens;
            Shape(1.3f * Mathf.Clamp01(age / Opens), 1f);
        }
    }

    private void OnDestroy() => Destroy(mesh);
}
