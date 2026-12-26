using System.Collections.Generic;
using RoR2;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.PostProcessing;

namespace Riftmaw.Shin;

// The look of his atomic breath, after the film. The spikes light one by one from his tail to his head, smoke spills over the ground, it
// catches and becomes a flood of fire, the fire turns violet as it is squeezed thinner and thinner, and what is left is a thin, ragged,
// white-hot beam that starts a little way in front of his mouth. Where it has cut, the ground goes up a moment later. The world dims
// around him while it lasts.
internal sealed class ShinBreath : MonoBehaviour
{
    private static readonly Color Violet = new(0.50f, 0.16f, 1f), Orange = new(1f, 0.46f, 0.12f), Ember = new(1f, 0.20f, 0.06f);
    private static Material smokeLook, steamLook, strandLook, billowLook, starLook, softLook, fogLook, glareLook, tongueLook, haloLook, raggedLook, coreLook, shaftLook;

    private const int Points = 18, MostFires = 46;
    private const float Delay = 0.28f, BeamPace = 95f;
    private ShinRig rig;
    private float size, birth, scroll, dark, darkWish;
    private bool finished;
    private Puffs smoke, soot, steam, fireStream, violetStream, fireFlood, violetFlood, flames, embers, debris, fog, flare, strikes, stars;
    private LineRenderer halo, sheath, core;
    private Light mouthLight, backLight, groundLight;
    private SkinnedMeshRenderer throat;
    private MaterialPropertyBlock paint;
    private ShinModel.Source[] spikes;
    private PostProcessVolume dusk;
    private readonly Vector3[] path = new Vector3[Points];
    private readonly Queue<(Vector3 At, Vector3 Up, float When)> cuts = new();
    private readonly List<(Vector3 At, float Until, float Big)> fires = new();
    private Vector3 lastCut;
    // Raw: the younger body, which glows red through its cracks and cannot hold the light together yet.
    private bool raw;
    private readonly List<SkinnedMeshRenderer> cracks = new();
    private readonly List<Ray> rays = new();
    private int dorsalFrom, dorsalTo;
    // How dark the world gets around him, against the full breath.
    internal float Dim = 1f;
    private float nextCut, nextFire;

    // One particle system whose puffs are placed by hand, at a steady rate whatever the frame rate.
    internal sealed class Puffs
    {
        internal readonly ParticleSystem System;
        private float owed;

        internal Puffs(Transform parent, string name, Material look, int most, float drag, float rise, Gradient fade, AnimationCurve swell, float order, float stretch = 0f, bool upright = false, bool sheet = true)
        {
            System = new GameObject(name).AddComponent<ParticleSystem>();
            System.transform.SetParent(parent, false);
            var main = System.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = most;
            main.gravityModifier = -rise;
            if (!upright) main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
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
            if (sheet)
            {
                // Four different pieces of flame or smoke, so no two neighbours look alike.
                var tiles = System.textureSheetAnimation;
                tiles.enabled = true;
                tiles.numTilesX = tiles.numTilesY = 2;
                tiles.frameOverTime = new ParticleSystem.MinMaxCurve(0f);
                tiles.startFrame = new ParticleSystem.MinMaxCurve(0f, 0.999f);
                if (stretch <= 0f)
                {
                    var spin = System.rotationOverLifetime;
                    spin.enabled = true;
                    spin.z = new ParticleSystem.MinMaxCurve(-0.7f, 0.7f);
                }
            }
            var renderer = System.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = look;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.maxParticleSize = 3f;
            // Fire always burns in front of the smoke; left to sort themselves they would trade places from frame to frame.
            renderer.sortingFudge = order;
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

    internal static ShinBreath Create(ShinRig rig, bool raw = false)
    {
        var breath = new GameObject("Shin Atomic Breath").AddComponent<ShinBreath>();
        breath.rig = rig;
        breath.raw = raw;
        breath.size = rig.Scale;
        breath.Build();
        return breath;
    }

    private void Build()
    {
        birth = Time.time;
        Paint();
        var swell = AnimationCurve.EaseInOut(0f, 0.45f, 1f, 1.7f);
        // Small as it leaves his mouth, or the streaks would reach out behind his head.
        var steady = new AnimationCurve(new Keyframe(0f, 0.16f), new Keyframe(0.22f, 0.8f), new Keyframe(1f, 1.5f));
        var shrink = AnimationCurve.Linear(0f, 1f, 1f, 0.2f);
        var burning = Fade(1f, (0f, Color.white), (0.4f, new Color(1f, 0.90f, 0.74f)), (0.75f, new Color(0.72f, 0.56f, 0.40f)), (1f, new Color(0.26f, 0.19f, 0.14f)));
        var glowing = Fade(1f, (0f, Color.white), (0.5f, new Color(0.9f, 0.7f, 1f)), (1f, new Color(0.45f, 0.3f, 0.8f)));
        var sooty = Fade(0.9f, (0f, Color.white), (1f, new Color(1.5f, 1.4f, 1.5f)));
        fog = new Puffs(transform, "Fog", fogLook, 60, 0.02f, 0.002f, sooty, swell, 160f);
        smoke = new Puffs(transform, "Smoke", smokeLook, 620, 0.045f, 0.012f, sooty, swell, 90f);
        soot = new Puffs(transform, "Soot", smokeLook, 160, 0.02f, 0.05f, sooty, swell, 60f);
        steam = new Puffs(transform, "Steam", steamLook, 420, 0.035f, 0.035f, Fade(1f, (0f, Color.white), (1f, new Color(0.8f, 0.76f, 0.78f))), swell, 40f);
        fireFlood = new Puffs(transform, "Fire flood", billowLook, 520, 0.05f, 0.09f, burning, swell, -30f);
        violetFlood = new Puffs(transform, "Violet flood", billowLook, 220, 0.05f, 0.07f, glowing, swell, -35f);
        flames = new Puffs(transform, "Flames", tongueLook, 420, 0f, 0.03f, burning, shrink, -32f, 1.5f);
        fireStream = new Puffs(transform, "Fire stream", strandLook, 420, 0f, 0f, burning, steady, -40f, 1.7f);
        violetStream = new Puffs(transform, "Violet stream", strandLook, 420, 0f, 0f, glowing, steady, -45f, 2.2f);
        embers = new Puffs(transform, "Embers", softLook, 420, 0.02f, 0.10f, burning, shrink, -50f, sheet: false);
        debris = new Puffs(transform, "Debris", softLook, 300, 0f, -1.1f, burning, shrink, -50f, 2.2f, sheet: false);
        flare = new Puffs(transform, "Flare", glareLook, 40, 0f, 0f, glowing, AnimationCurve.Linear(0f, 1f, 1f, 0.8f), -60f, sheet: false);
        strikes = new Puffs(transform, "Strikes", glareLook, 30, 0f, 0f, glowing, AnimationCurve.Linear(0f, 1f, 1f, 0.8f), -60f, sheet: false);
        stars = new Puffs(transform, "Stars", starLook, 320, 0f, 0f, Fade(1f, (0f, Color.white), (1f, Color.white)), new AnimationCurve(new Keyframe(0f, 0.2f), new Keyframe(0.3f, 1f), new Keyframe(1f, 0.1f)), -60f, upright: true, sheet: false);

        halo = Ribbon("Halo", new Color(0.50f, 0.15f, 1f, 0.40f), haloLook);
        sheath = Ribbon("Sheath", new Color(0.98f, 0.46f, 1f, 0.95f), raggedLook);
        core = Ribbon("Core", new Color(1f, 0.95f, 0.93f, 1f), coreLook);
        mouthLight = Lamp("Mouth light", Orange, 16f);
        backLight = Lamp("Back light", Violet, 14f);
        groundLight = Lamp("Ground light", Orange, 26f);

        // His spikes, in order from the tip of his tail to the back of his head.
        var set = ShinLookSet.Get(rig.Form);
        spikes = (ShinModel.Source[])set.Tips.Clone();
        System.Array.Sort(spikes, (a, b) => (rig.Model.Heads[a.Bone].z + a.Offset.z).CompareTo(rig.Model.Heads[b.Bone].z + b.Offset.z));
        // His back, without the tail and the head: where the dorsal beams break out.
        dorsalFrom = spikes.Length * 2 / 5;
        dorsalTo = Mathf.Max(dorsalFrom + 1, spikes.Length * 9 / 10);
        throat = Lit("throat");
        if (raw)
            foreach (string mesh in new[] { "fissures", "chest" })
                if (Lit(mesh) is { } crack) cracks.Add(crack);

        SkinnedMeshRenderer Lit(string name)
        {
            if (!set.Meshes.TryGetValue(name, out var hot)) return null;
            var skin = RiftmawArt.Node(rig.transform, "Shin breath " + name, Vector3.zero).gameObject.AddComponent<SkinnedMeshRenderer>();
            skin.sharedMesh = hot;
            skin.rootBone = rig.Skin.rootBone;
            skin.bones = rig.Bones;
            skin.quality = SkinQuality.Bone4;
            skin.localBounds = rig.Skin.localBounds;
            var all = new Material[hot.subMeshCount];
            for (int i = 0; i < all.Length; i++) all[i] = ShinLooks.SkinGlow();
            skin.sharedMaterials = all;
            skin.shadowCastingMode = ShadowCastingMode.Off;
            skin.receiveShadows = false;
            skin.enabled = false;
            return skin;
        }

        // The night closes in while he burns.
        var grade = ScriptableObject.CreateInstance<ColorGrading>();
        grade.enabled.Override(true);
        grade.colorFilter.Override(new Color(0.50f, 0.42f, 0.66f));
        // Asleep until it is marked global: the game files a volume by what it is when it wakes, and never forgets one that changes afterwards.
        var veil = new GameObject("Shin dusk") { layer = LayerIndex.postProcess.intVal };
        veil.SetActive(false);
        veil.transform.SetParent(transform, false);
        dusk = veil.AddComponent<PostProcessVolume>();
        dusk.isGlobal = true;
        dusk.priority = 60f;
        dusk.weight = 0f;
        dusk.sharedProfile = ScriptableObject.CreateInstance<PostProcessProfile>();
        dusk.sharedProfile.AddSettings(grade);
        veil.SetActive(true);
    }

    private LineRenderer Ribbon(string name, Color colour, Material look)
    {
        var line = RiftmawArt.Line(transform, name, colour, 1f);
        line.positionCount = Points;
        line.textureMode = LineTextureMode.Tile;
        line.numCapVertices = 0;
        // It comes to a point where it starts, and swells as it goes.
        line.widthCurve = new AnimationCurve(new Keyframe(0f, 0f), new Keyframe(0.05f, 0.62f), new Keyframe(0.35f, 1.05f), new Keyframe(1f, 2.3f));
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

    // The same smoke and light, for the other effects that need them.
    internal static Material Cloud { get { Paint(); return steamLook; } }
    internal static Material Glare { get { Paint(); return glareLook; } }
    internal static Material Soft { get { Paint(); return softLook; } }

    internal static Gradient Fade(float peak, params (float At, Color Colour)[] keys)
    {
        var gradient = new Gradient();
        gradient.SetKeys(System.Array.ConvertAll(keys, k => new GradientColorKey(k.Colour, k.At)),
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(peak, 0.1f), new GradientAlphaKey(peak * 0.5f, 0.55f), new GradientAlphaKey(0f, 1f) });
        return gradient;
    }

    // charge: how far the light has climbed his back, 0 to 1. heat: 0 to 1 as the fire turns to the beam.
    internal void Charge(float charge, float power, float throatPower)
    {
        float dt = Time.deltaTime;
        darkWish = Mathf.Clamp01(charge) * 0.9f * Dim;
        int reached = Mathf.CeilToInt(Mathf.Clamp01(charge) * spikes.Length);
        if (reached > 0)
        {
            for (int i = stars.Due(230f * power * Mathf.Clamp01(charge), dt); i > 0; i--)
                Star(spikes[Random.Range(0, reached)], Random.Range(0.25f, 0.95f), Random.Range(0.14f, 0.40f));
            // The front of the light, as it climbs.
            if (charge < 1f)
                for (int i = flare.Due(26f, dt); i > 0; i--)
                {
                    var at = rig.At(spikes[Mathf.Max(0, reached - 1 - Random.Range(0, 5))]);
                    flare.Emit(at, Vector3.zero, Random.Range(0.9f, 1.6f) * size, 0.18f, raw ? new Color(1f, 0.30f, 0.10f, 0.45f) : new Color(0.62f, 0.32f, 1f, 0.55f));
                }
        }
        Shine(backLight, rig.BackPoint(1), raw ? Ember : Violet, power * charge * (4.2f + 0.8f * Mathf.Sin(Time.time * 37f)));
        Throat(throatPower);

        void Star(ShinModel.Source spike, float width, float life) =>
            stars.Emit(rig.At(spike), Vector3.zero, width * size, life, raw ? Color.Lerp(new Color(1f, 0.26f, 0.08f), new Color(1f, 0.80f, 0.55f), Random.value)
                : Color.Lerp(new Color(0.78f, 0.52f, 1f), new Color(1f, 0.95f, 1f), Random.value));
    }

    private void Throat(float power) => Light(throat, raw ? new Color(1f, 0.55f, 0.35f) : new Color(1f, 0.86f, 1f), power);

    // The heat inside him showing through every crack in his skin.
    internal void Overheat(float power)
    {
        foreach (var crack in cracks) Light(crack, new Color(1f, 0.30f, 0.08f), power);
    }

    private void Light(SkinnedMeshRenderer skin, Color colour, float power)
    {
        if (!skin) return;
        skin.enabled = power > 0.02f;
        paint ??= new MaterialPropertyBlock();
        paint.SetColor("_TintColor", colour * (power * (1f + 0.12f * Mathf.Sin(Time.time * 53f))));
        skin.SetPropertyBlock(paint);
    }

    // Scalding steam bursting out of his gills and off his back, rolling away along the ground all round him.
    internal void Vent(float power)
    {
        if (power <= 0f) return;
        float dt = Time.deltaTime;
        Vector3 middle = rig.transform.position;
        var light = ShinImpact.Daylight;
        for (int i = steam.Due(230f * power, dt); i > 0; i--)
        {
            bool low = Random.value < 0.68f;
            Vector3 from = low || rig.Model.Gills.Length == 0 ? rig.At(spikes[Random.Range(0, spikes.Length)]) : rig.At(rig.Model.Gills[Random.Range(0, rig.Model.Gills.Length)]);
            // What comes off his back sinks and spreads in a ring; what his gills throw out goes up and to the sides.
            Vector2 round = Random.insideUnitCircle.normalized;
            Vector3 way = new Vector3(round.x, low ? Random.Range(0f, 0.12f) : Random.Range(0.1f, 0.9f), round.y);
            if (low) from = middle + way * (Random.Range(0.4f, 1.6f) * size) + Vector3.up * (Random.Range(0.3f, 1.4f) * size);
            float shade = Random.Range(0.62f, 0.95f);
            steam.Emit(from, way * (Random.Range(4f, 13f) * size), Random.Range(1.3f, 3f) * size, Random.Range(0.9f, 2.1f), new Color(shade * light.r, shade * 0.92f * light.g, shade * 0.90f * light.b, Random.Range(0.35f, 0.6f)));
        }
        for (int i = embers.Due(26f * power, dt); i > 0; i--)
            embers.Emit(rig.At(spikes[Random.Range(0, spikes.Length)]), (Vector3.up * Random.Range(1f, 5f) + Random.insideUnitSphere * 3f) * size, Random.Range(0.08f, 0.18f) * size, Random.Range(0.5f, 1.3f), new Color(1f, 0.5f, 0.2f, 1f));
    }

    // ---------------------------------------------------------------- dorsal beams

    // One straight beam from one lit spike. It stays rooted there as he moves, and swings a little while it lasts.
    private sealed class Ray
    {
        internal LineRenderer Halo, Core;
        internal ShinModel.Source From;
        internal Vector3 Way, Drift, Target;
        internal bool Aimed, Landed, Live;
        internal float Born, Life, Width;
    }

    // A fan of beams off his back. Two come together on each target, and the rest rake the sky.
    internal void Volley(IReadOnlyList<Vector3> targets, float seconds, int loose)
    {
        int count = targets.Count * 2 + loose, reach = dorsalTo - dorsalFrom;
        for (int i = 0; i < count; i++)
        {
            bool aimed = i < targets.Count * 2;
            // Spread evenly along his back, so that no two leave from the same spot.
            float along = aimed ? 0.35f + 0.6f * Random.value : (i - targets.Count * 2 + Random.value) / loose;
            var ray = rays.Find(r => !r.Live);
            if (ray == null)
            {
                rays.Add(ray = new Ray { Halo = Straight("Dorsal halo", new Color(0.46f, 0.26f, 1f, 0.55f), haloLook), Core = Straight("Dorsal beam", new Color(1f, 0.93f, 0.90f, 1f), shaftLook) });
            }
            ray.From = spikes[dorsalFrom + Mathf.Clamp((int)(along * reach), 0, reach - 1)];
            // From his hips they lean back behind him, from his shoulders up and over his head.
            float pitch = Mathf.Lerp(136f, 62f, along) + Random.Range(-9f, 9f), lean = Random.Range(-38f, 38f);
            ray.Way = Quaternion.AngleAxis(lean, Vector3.forward) * new Vector3(0f, Mathf.Sin(pitch * Mathf.Deg2Rad), Mathf.Cos(pitch * Mathf.Deg2Rad));
            ray.Drift = Random.onUnitSphere * 9f;
            ray.Aimed = aimed;
            ray.Landed = false;
            ray.Target = aimed ? targets[i / 2] : default;
            ray.Born = Time.time + (aimed ? 0f : Random.Range(0f, 0.06f));
            ray.Life = seconds * Random.Range(0.85f, 1.1f);
            ray.Width = Random.Range(0.75f, 1.25f) * (aimed ? 1.25f : 1f);
            ray.Live = true;
        }

        LineRenderer Straight(string name, Color colour, Material look)
        {
            var line = Ribbon(name, colour, look);
            line.positionCount = 2;
            line.widthCurve = new AnimationCurve(new Keyframe(0f, 0.45f), new Keyframe(0.15f, 0.8f), new Keyframe(1f, 1.6f));
            return line;
        }
    }

    private void Rays(float dt, float now)
    {
        foreach (var ray in rays)
        {
            if (!ray.Live) continue;
            float age = now - ray.Born;
            if (age >= ray.Life * 0.93f || !rig)
            {
                ray.Live = ray.Halo.enabled = ray.Core.enabled = false;
                continue;
            }
            if (age < 0f) continue;
            Vector3 from = rig.At(ray.From);
            Vector3 to = ray.Aimed ? ray.Target : from + rig.transform.rotation * (Quaternion.Euler(ray.Drift * age) * ray.Way) * (60f * size);
            // Snaps out at full strength, holds, and dies away. It is gone before it gets too thin to draw.
            float power = Mathf.Clamp01(age / 0.04f) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.55f, 1f, age / ray.Life)));
            float width = 0.30f * ray.Width * size * power * (1f + 0.5f * Mathf.Exp(-age * 16f) + 0.08f * Mathf.Sin(now * 71f + ray.Width * 40f));
            foreach (var line in new[] { ray.Halo, ray.Core })
            {
                line.enabled = true;
                line.SetPosition(0, from);
                line.SetPosition(1, to);
            }
            ray.Halo.widthMultiplier = width * 3.4f;
            ray.Core.widthMultiplier = width;
            if (Random.value < dt * 22f) flare.Emit(from, Vector3.zero, Random.Range(1.2f, 2f) * size, 0.12f, new Color(0.86f, 0.74f, 1f, 0.75f));
            if (!ray.Aimed || ray.Landed || age < 0.03f) continue;
            ray.Landed = true;
            Fireball(to, (to - from).normalized);
        }
    }

    // Something caught at the end of a beam goes up in a ball of white fire.
    private void Fireball(Vector3 at, Vector3 along)
    {
        flare.Emit(at, Vector3.zero, 6.5f * size, 0.16f, new Color(1f, 0.84f, 0.66f, 1f));
        for (int i = 0; i < 11; i++)
            fireFlood.Emit(at + Random.insideUnitSphere * (0.35f * size), (Random.onUnitSphere * Random.Range(2f, 6.5f) + along * 2.5f) * size,
                Random.Range(1f, 2.2f) * size, Random.Range(0.35f, 0.85f), new Color(1f, Random.Range(0.62f, 0.86f), Random.Range(0.28f, 0.6f), 0.95f));
        for (int i = 0; i < 9; i++)
            debris.Emit(at, (Random.onUnitSphere * Random.Range(5f, 13f) + along * 5f + Vector3.up * 3f) * size, Random.Range(0.12f, 0.28f) * size, Random.Range(0.5f, 1.1f), new Color(1f, 0.74f, 0.36f, 1f));
        for (int i = 0; i < 2; i++)
            soot.Emit(at, (Vector3.up * Random.Range(1f, 3f) + Random.insideUnitSphere * 1.5f) * size, Random.Range(1.4f, 2.4f) * size, Random.Range(0.9f, 1.6f), Smoke(0.5f));
    }

    // smoking and burning: how hard each pours, 0 to 1. heat: 0 while the fire is orange, 1 once it has turned violet and pinched to a thread.
    internal void Pour(Vector3 mouth, Vector3 direction, float smoking, float burning, float heat, float far = 22f)
    {
        float dt = Time.deltaTime, now = Time.time;
        bool landed = Physics.Raycast(mouth, direction, out var ground, far * size, LayerIndex.world.mask, QueryTriggerInteraction.Ignore);
        Vector3 end = landed ? ground.point : mouth + direction * (far * size), up = landed ? ground.normal : Vector3.up;
        float drop = Vector3.Distance(mouth, end);
        Vector3 ahead = Vector3.ProjectOnPlane(direction, up).normalized, aside = Vector3.Cross(up, ahead);

        if (smoking > 0f)
        {
            float pace = 8.5f * size;
            for (int i = smoke.Due(70f * smoking, dt); i > 0; i--)
                smoke.Emit(mouth + Random.insideUnitSphere * (0.25f * size), (direction + Random.insideUnitSphere * 0.15f) * pace, Random.Range(1.3f, 2.5f) * size, drop / pace * 1.9f, Smoke(0f));
            if (landed && now - birth > drop / pace)
                for (int i = soot.Due(115f * smoking, dt); i > 0; i--)
                    smoke.Emit(end + up * (0.4f * size) + aside * (Random.Range(-1f, 1f) * size), (ahead * Random.Range(-2f, 15f) + aside * Random.Range(-10f, 10f) + up * Random.Range(0f, 1.2f)) * size,
                        Random.Range(3f, 6f) * size, Random.Range(2.6f, 4.6f), Smoke(0.15f));
        }
        if (burning > 0f)
        {
            // It comes up in surges, and each one is thinner than the last.
            float surge = 1f + (0.20f * Mathf.Sin(now * 7.3f) + 0.12f * Mathf.Sin(now * 17.1f)) * (1f - 0.5f * heat);
            float pace = Mathf.Lerp(24f, 48f, heat) * size, wide = Mathf.Lerp(1.12f, 0.17f, Mathf.Pow(heat, 1.5f)) * surge;
            Jet(fireStream, 250f * burning * (1f - heat * 0.9f), Color.Lerp(new Color(1f, 0.70f, 0.32f), new Color(1f, 0.48f, 0.42f), heat * 1.6f), 0.085f);
            Jet(violetStream, 230f * burning * Mathf.Clamp01(heat * 1.8f), Color.Lerp(new Color(1f, 0.52f, 0.60f), new Color(0.90f, 0.66f, 1f), heat), 0.045f);
            if (landed)
            {
                Flood(fireFlood, 165f * burning * (1f - heat), Color.Lerp(new Color(1f, 0.68f, 0.30f, 0.9f), new Color(1f, 0.52f, 0.30f, 0.7f), heat), 1f);
                Flood(violetFlood, 55f * burning * Mathf.Clamp01(heat * 1.6f) * (1.25f - heat), new Color(0.95f, 0.32f, 0.72f, 0.6f), 0.7f);
                Sparks(end, up, burning * 75f, 1f);
                for (int i = soot.Due(12f * burning, dt); i > 0; i--)
                    soot.Emit(end + ahead * (Random.Range(2f, 12f) * size) + aside * (Random.Range(-6f, 6f) * size) + up * (2f * size), (Vector3.up * Random.Range(1.5f, 4f) + ahead * 2f) * size, Random.Range(2.6f, 5f) * size, Random.Range(1.8f, 3.2f), Smoke(0.5f));
                if (now >= nextFire)
                {
                    nextFire = now + 0.09f;
                    Ignite(end + ahead * (Random.Range(-1f, 14f) * size) + aside * (Random.Range(-8f, 8f) * size), Random.Range(3f, 5.5f), Random.Range(0.7f, 1.5f));
                }
            }

            void Jet(Puffs jet, float rate, Color colour, float spread)
            {
                for (int i = jet.Due(rate, dt); i > 0; i--)
                    jet.Emit(mouth + direction * (Random.value * pace * dt + 0.9f * wide * size) + Random.insideUnitSphere * (0.30f * wide * size), (direction + Random.insideUnitSphere * (spread * wide)) * (pace * Random.Range(0.8f, 1.15f)),
                        Random.Range(0.9f, 1.9f) * wide * size, drop / pace * (landed ? 1.8f : 1.15f), colour);
            }

            void Flood(Puffs flood, float rate, Color colour, float scale)
            {
                for (int i = flood.Due(rate, dt); i > 0; i--)
                    flood.Emit(end + up * (0.6f * size) + aside * (Random.Range(-1f, 1f) * wide * size), (ahead * Random.Range(-2f, 24f) + aside * Random.Range(-14f, 14f) * wide + up * Random.Range(0.3f, 4.5f)) * size,
                        Random.Range(2.4f, 5.4f) * size * scale, Random.Range(1.0f, 2.1f), colour);
            }
        }
        Fog(burning, dt);
        Flash(mouth, Color.Lerp(new Color(1f, 0.6f, 0.3f, 0.6f), new Color(0.8f, 0.5f, 1f, 0.8f), heat), burning * Mathf.Lerp(1.5f, 0.8f, heat), dt);
        Shine(mouthLight, mouth + direction * size, Color.Lerp(Orange, Violet, heat), burning * 6f + smoking * 1.2f);
        Shine(groundLight, end + up * size, Color.Lerp(Orange, Violet, heat * 0.7f), landed ? burning * (8f + 1.5f * Mathf.Sin(now * 23f)) : 0f);
    }

    // The beam itself. age: seconds since it broke out; it needs a moment to cross the distance.
    internal void Beam(Vector3 mouth, Vector3 direction, float length, bool landed, float age)
    {
        float dt = Time.deltaTime, now = Time.time, reached = Mathf.Min(length, 4f * size + age * BeamPace);
        landed &= reached >= length - 0.01f;
        float ahead = Mathf.Min(0.55f * size, reached * 0.3f), power = Mathf.Clamp01(age / 0.1f);
        Vector3 start = mouth + direction * ahead, end = mouth + direction * reached, side = Vector3.Cross(direction, Vector3.up).normalized, over = Vector3.Cross(side, direction);
        for (int i = 0; i < Points; i++)
        {
            float t = i / (Points - 1f), shiver = 0.06f * size * Mathf.Min(1f, t * 5f);
            path[i] = Vector3.Lerp(start, end, t * t * 0.55f + t * 0.45f)
                + side * ((Mathf.PerlinNoise(now * 29f, i * 1.7f) - 0.5f) * shiver * 2f) + over * ((Mathf.PerlinNoise(i * 1.7f, now * 29f) - 0.5f) * shiver * 2f);
        }
        float flicker = 1f + 0.12f * Mathf.Sin(now * 83f) + 0.07f * Mathf.Sin(now * 47f), kick = 1f + 1.1f * Mathf.Exp(-age * 5f);
        Draw(halo, 2.7f * flicker * kick);
        Draw(sheath, 1.05f * flicker * kick);
        Draw(core, 0.60f * kick);
        scroll -= dt;
        Slide(haloLook, scroll * 5f);
        Slide(raggedLook, scroll * 6.5f);
        Slide(coreLook, scroll * 8.5f);

        Fog(1f, dt);
        Flash(mouth, new Color(0.92f, 0.72f, 1f, 1f), 1.5f * power * kick, dt);
        // Sparks torn off along its length.
        for (int i = embers.Due(34f * power, dt); i > 0; i--)
            embers.Emit(Vector3.Lerp(start, end, Random.value * 0.8f), (direction * Random.Range(4f, 16f) + Random.insideUnitSphere * 3f) * size, Random.Range(0.10f, 0.24f) * size, Random.Range(0.25f, 0.6f), new Color(1f, 0.62f, 1f, 1f));
        Shine(mouthLight, mouth + direction * (0.6f * size), Violet, 7.5f * power * flicker);
        Shine(groundLight, end - direction * size, Color.Lerp(Orange, Violet, 0.35f), landed ? 8f * power : 0f);

        if (reached < length - 0.01f) return;
        // Whatever it strikes blazes at the point of impact.
        for (int i = violetFlood.Due(26f, dt); i > 0; i--)
            violetFlood.Emit(end - direction * (0.4f * size), (Random.insideUnitSphere * 4f - direction * 2f) * size, Random.Range(1f, 2.1f) * size, Random.Range(0.16f, 0.34f), new Color(1f, 0.70f, 0.95f, 0.9f));
        if (landed && now >= nextCut && ((end - lastCut).sqrMagnitude > size * size * 1.4f || now >= nextCut + 0.14f))
        {
            nextCut = now + 0.05f;
            lastCut = end;
            cuts.Enqueue((end, -direction, now + Delay));
            Sparks(end, -direction, 150f, 1.2f);
        }

        void Draw(LineRenderer line, float width)
        {
            line.enabled = power > 0.01f;
            line.SetPositions(path);
            line.widthMultiplier = width * size * power;
        }

        static void Slide(Material look, float by)
        {
            if (look) look.mainTextureOffset = new Vector2(Mathf.Repeat(by, 1f), 0f);
        }
    }

    // Something living stands in the beam: it burns white where it is struck, and the fire is blown out behind it.
    internal void Strike(Vector3 at, Vector3 direction)
    {
        float dt = Time.deltaTime;
        for (int i = strikes.Due(42f, dt); i > 0; i--)
        {
            strikes.Emit(at + Random.insideUnitSphere * (0.4f * size), Vector3.zero, Random.Range(3.4f, 5.2f) * size, 0.09f, new Color(0.95f, 0.62f, 1f, 0.8f));
            if (Random.value < 0.6f)
                violetFlood.Emit(at + Random.insideUnitSphere * (0.5f * size), (direction * Random.Range(3f, 12f) + Random.insideUnitSphere * 6f) * size, Random.Range(1.2f, 2.6f) * size, Random.Range(0.25f, 0.5f), new Color(1f, 0.66f, 0.92f, 0.85f));
            fireFlood.Emit(at + Random.insideUnitSphere * (0.6f * size), (direction * Random.Range(2f, 9f) + Vector3.up * Random.Range(1f, 6f) + Random.insideUnitSphere * 5f) * size, Random.Range(1.2f, 2.8f) * size, Random.Range(0.4f, 0.9f), new Color(1f, 0.62f, 0.28f, 0.85f));
        }
        Sparks(at, -direction, 60f, 1.1f);
    }

    internal void HideBeam() => halo.enabled = sheath.enabled = core.enabled = false;

    // What still hangs from his mouth when the beam has died.
    internal void Wisps(Vector3 mouth, Vector3 direction, float amount)
    {
        darkWish = 0.5f * amount * Dim;
        for (int i = smoke.Due(22f * amount, Time.deltaTime); i > 0; i--)
            smoke.Emit(mouth, direction * (Random.Range(0.6f, 2.2f) * size) + Vector3.up * Random.Range(0.4f, 1.4f), Random.Range(0.7f, 1.4f) * size, Random.Range(1.2f, 2.2f), new Color(0.26f, 0.21f, 0.30f, 0.5f));
        Shine(mouthLight, mouth, Violet, 2.5f * amount);
        Shine(groundLight, groundLight.transform.position, Orange, 4f * amount);
    }

    internal void Finish()
    {
        HideBeam();
        mouthLight.enabled = backLight.enabled = false;
        if (throat) Destroy(throat.gameObject);
        foreach (var crack in cracks)
            if (crack) Destroy(crack.gameObject);
        finished = true;
        darkWish = 0f;
        Destroy(gameObject, 6.5f);
    }

    private void OnDestroy()
    {
        if (throat) Destroy(throat.gameObject);
        foreach (var crack in cracks)
            if (crack) Destroy(crack.gameObject);
        if (!dusk || !dusk.sharedProfile) return;
        foreach (var setting in dusk.sharedProfile.settings) Destroy(setting);
        Destroy(dusk.sharedProfile);
    }

    private void Update()
    {
        float dt = Time.deltaTime, now = Time.time;
        Rays(dt, now);
        if (finished) Shine(groundLight, groundLight.transform.position, Orange, fires.Count * 0.12f);
        dark = Mathf.MoveTowards(dark, darkWish, dt * (darkWish > dark ? 0.6f : 0.8f));
        if (dusk)
        {
            var view = Camera.main;
            float near = view ? Mathf.InverseLerp(130f, 60f, Vector3.Distance(view.transform.position, mouthLight.transform.position)) : 0f;
            float weight = Mathf.SmoothStep(0f, 1f, dark) * near;
            if (!Mathf.Approximately(weight, dusk.weight))
            {
                dusk.weight = weight;
                PostProcessVolume.DispatchVolumeSettingsChangedEvent();
            }
        }
        while (cuts.Count > 0 && cuts.Peek().When <= now)
        {
            var (at, up, _) = cuts.Dequeue();
            Erupt(at, up);
        }
        for (int i = fires.Count - 1; i >= 0; i--)
            if (now >= fires[i].Until) fires.RemoveAt(i);
        // Patches of ground that go on burning.
        if (fires.Count > 0)
            for (int i = flames.Due(Mathf.Min(fires.Count * 11f, 330f), dt); i > 0; i--)
            {
                var (at, until, big) = fires[Random.Range(0, fires.Count)];
                float left = Mathf.Clamp01((until - now) / 1.2f);
                Vector3 off = Random.insideUnitSphere * (0.9f * big * size);
                off.y = 0f;
                // Each tongue stands on the ground with its faded end down, so the ground never cuts it off flat.
                float tall = Random.Range(0.55f, 1.25f) * big * size * (0.4f + 0.6f * left);
                flames.Emit(at + off + Vector3.up * (tall * 0.8f), Vector3.up * (Random.Range(1f, 2.8f) * big * size) + Random.insideUnitSphere * (0.4f * size), tall, Random.Range(0.3f, 0.65f), new Color(1f, 0.64f, 0.20f, 0.95f));
            }
    }

    private void Erupt(Vector3 at, Vector3 up)
    {
        for (int i = 0; i < 6; i++)
            fireFlood.Emit(at + Random.insideUnitSphere * (0.5f * size), (up * Random.Range(0.5f, 4f) + Vector3.up * Random.Range(2f, 10f) + Random.insideUnitSphere * 3.5f) * size,
                Random.Range(1.5f, 3.4f) * size, Random.Range(0.55f, 1.15f), new Color(1f, 0.64f, 0.28f, 0.95f));
        flare.Emit(at + Vector3.up * size, Vector3.zero, 5.5f * size, 0.14f, new Color(1f, 0.72f, 0.42f, 0.8f));
        for (int i = 0; i < 7; i++)
            debris.Emit(at, (Vector3.up * Random.Range(6f, 15f) + up * Random.Range(0f, 5f) + Random.insideUnitSphere * 7f) * size, Random.Range(0.14f, 0.34f) * size, Random.Range(0.7f, 1.5f), new Color(1f, 0.74f, 0.36f, 1f));
        soot.Emit(at + Vector3.up * size, Vector3.up * (Random.Range(2f, 5f) * size), Random.Range(2f, 3.6f) * size, Random.Range(1.6f, 2.8f), Smoke(0.5f));
        Ignite(at, Random.Range(2.2f, 4f), Random.Range(0.6f, 1.2f));
    }

    private void Ignite(Vector3 near, float seconds, float big)
    {
        if (fires.Count >= MostFires || !Physics.Raycast(near + Vector3.up * (4f * size), Vector3.down, out var hit, 10f * size, LayerIndex.world.mask, QueryTriggerInteraction.Ignore)) return;
        fires.Add((hit.point, Time.time + seconds, big));
    }

    // The violet haze he stands in.
    private void Fog(float power, float dt)
    {
        for (int i = fog.Due(9f * power, dt); i > 0; i--)
        {
            Vector2 round = Random.insideUnitCircle * (6f * size);
            fog.Emit(rig.transform.position + new Vector3(round.x, Random.Range(0.5f, 5.5f) * size, round.y), Random.insideUnitSphere * (0.6f * size), Random.Range(5f, 9f) * size, Random.Range(2.4f, 4.2f), new Color(0.26f, 0.12f, 0.55f, 0.16f));
        }
    }

    private void Sparks(Vector3 at, Vector3 up, float rate, float hard)
    {
        for (int i = debris.Due(rate, Time.deltaTime); i > 0; i--)
        {
            var velocity = (up * Random.Range(2f, 9f) + Vector3.up * Random.Range(1f, 8f) + Random.insideUnitSphere * 7f) * (size * hard);
            var colour = new Color(1f, 0.70f, 0.34f, 1f);
            if (Random.value < 0.5f) debris.Emit(at, velocity, Random.Range(0.10f, 0.26f) * size, Random.Range(0.5f, 1.2f), colour);
            else embers.Emit(at, velocity * 0.7f, Random.Range(0.10f, 0.26f) * size, Random.Range(1f, 2.6f), colour);
        }
    }

    private void Flash(Vector3 mouth, Color colour, float width, float dt)
    {
        if (width <= 0.02f) return;
        for (int i = flare.Due(36f, dt); i > 0; i--) flare.Emit(mouth, Vector3.zero, width * Random.Range(2.4f, 3.2f) * size, 0.09f, colour);
    }

    private static void Shine(Light lamp, Vector3 at, Color colour, float power)
    {
        lamp.enabled = power > 0.02f;
        lamp.transform.position = at;
        lamp.color = colour;
        lamp.intensity = power;
    }

    // warm: how much of the fire's light it catches.
    private static Color Smoke(float warm)
    {
        float shade = Random.Range(0.05f, 0.17f);
        return new Color(shade * (1.1f + warm), shade * (1f + 0.25f * warm), shade * 1.12f, Random.Range(0.55f, 0.85f));
    }

    // ---------------------------------------------------------------- textures

    private static void Paint()
    {
        if (strandLook) return;
        var strands = Sheet("Shin fire strands", 2.2f, 9f, 0.55f, 2.4f);
        var billows = Sheet("Shin fire billows", 3.4f, 3.4f, 0.9f, 1.5f);
        strandLook = Look("strands", strands, 2.2f);
        billowLook = Look("billows", billows, 1.9f);
        tongueLook = Look("tongues", Tongues(), 1.8f);
        smokeLook = Look("smoke", Sheet("Shin smoke billows", 2.8f, 2.8f, 1.1f, 0.95f), 1f, true);
        steamLook = Look("steam", Sheet("Shin steam billows", 2.4f, 2.4f, 0.8f, 1.1f), 1f, true);
        shaftLook = Look("shaft", RiftmawArt.BeamTexture(), 4f);
        fogLook = Look("fog", ShinSpray.Puff(), 1f);
        glareLook = Look("glare", Glow(), 1.5f);
        softLook = Look("soft", ShinSpray.Puff(), 2f);
        starLook = Look("star", Star(), 2.2f);
        haloLook = Look("halo", RiftmawArt.BeamTexture(), 1f);
        raggedLook = Look("ragged", Ragged("Shin beam edge", 0.44f, 0.30f, 0.20f, 3f), 1.3f);
        coreLook = Look("core", Ragged("Shin beam core", 0.46f, 0.20f, 0.16f, 11f), 3.5f);
        foreach (var look in new[] { haloLook, raggedLook, coreLook, shaftLook })
            if (look) look.mainTextureScale = new Vector2(0.055f, 1f);

        static Material Look(string name, Texture texture, float boost, bool solid = false)
        {
            var look = RiftmawArt.Glow("Shin breath " + name, texture);
            if (!look) return null;
            look.SetFloat("_Boost", boost);
            if (solid) look.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            return look;
        }
    }

    private static Texture2D Finish(string name, int width, int height, System.Func<int, int, float> alpha, bool repeats = false)
    {
        var pixels = new Color32[width * height];
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
            pixels[y * width + x] = new Color32(255, 255, 255, (byte)(255f * Mathf.Clamp01(alpha(x, y))));
        var texture = new Texture2D(width, height, TextureFormat.RGBA32, true) { name = name, wrapModeU = repeats ? TextureWrapMode.Repeat : TextureWrapMode.Clamp, wrapModeV = TextureWrapMode.Clamp };
        texture.SetPixels32(pixels);
        texture.Apply(true, true);
        return texture;
    }

    // Four torn scraps of flame or smoke on one sheet. Folding the noise into ridges is what gives it filaments instead of fluff.
    private static Texture2D Sheet(string name, float along, float across, float warp, float contrast)
    {
        const int tile = 128;
        return Finish(name, tile * 2, tile * 2, (px, py) =>
        {
            float seed = px / tile * 17.3f + py / tile * 41.7f, x = (px % tile + 0.5f) / tile, y = (py % tile + 0.5f) / tile;
            float bx = Mathf.PerlinNoise(x * 2.4f + seed, y * 2.4f + 5f) - 0.5f, by = Mathf.PerlinNoise(x * 2.4f + 9f, y * 2.4f + seed) - 0.5f;
            float u = x + bx * warp * 0.35f, v = y + by * warp * 0.35f, sum = 0f, weight = 0f;
            for (int k = 0; k < 4; k++)
            {
                float f = 1 << k, w = 1f / f;
                sum += w * (1f - Mathf.Abs(Mathf.PerlinNoise(u * along * f + seed + k * 7f, v * across * f + seed * 0.7f + k * 3f) * 2f - 1f));
                weight += w;
            }
            float r = new Vector2(x * 2f - 1f + bx * 0.5f, y * 2f - 1f + by * 0.5f).magnitude, edge = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((1f - r) * 1.5f));
            // Fades to nothing before the edge of its tile, whatever the noise says.
            float rim = Mathf.Clamp01(Mathf.Min(Mathf.Min(x, 1f - x), Mathf.Min(y, 1f - y)) * 10f);
            return edge * rim * Mathf.Pow(Mathf.Clamp01(sum / weight * 1.18f), contrast * 2f);
        });
    }

    // Bright in the middle, with a long soft skirt that never shows an edge.
    private static Texture2D Glow() => Finish("Shin glare", 128, 128, (px, py) =>
    {
        float x = (px + 0.5f) / 64f - 1f, y = (py + 0.5f) / 64f - 1f, r = Mathf.Sqrt(x * x + y * y);
        return (0.55f * Mathf.Exp(-r * r * 26f) + 0.40f * Mathf.Exp(-r * 4.5f)) * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((1f - r) * 2.5f));
    });

    // Four licks of flame, pointed at both ends and bent this way and that.
    private static Texture2D Tongues() => Finish("Shin flame tongues", 256, 256, (px, py) =>
    {
        float seed = px / 128 * 23.1f + py / 128 * 57.3f, x = (px % 128 + 0.5f) / 128f, y = (py % 128 + 0.5f) / 64f - 1f;
        float middle = (Mathf.PerlinNoise(x * 3f + seed, 4f) - 0.5f) * 0.8f, wide = 0.52f * Mathf.Pow(4f * x * (1f - x), 1.3f) * (0.75f + 0.5f * Mathf.PerlinNoise(x * 7f + seed, 11f));
        float inside = 1f - Mathf.Abs(y - middle) / Mathf.Max(wide, 0.001f);
        return Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(inside * 1.5f)) * (0.55f + 0.6f * Mathf.PerlinNoise(x * 6f + seed, y * 5f + 20f));
    });

    private static Texture2D Star() => Finish("Shin star", 64, 64, (px, py) =>
    {
        float x = Mathf.Abs((px + 0.5f) / 32f - 1f), y = Mathf.Abs((py + 0.5f) / 32f - 1f), r2 = x * x + y * y;
        float rays = Mathf.Exp(-x * 26f - y * 4f) + Mathf.Exp(-y * 26f - x * 4f);
        return (Mathf.Exp(-r2 * 34f) + 0.7f * rays + 0.12f * Mathf.Exp(-r2 * 5f)) * Mathf.Clamp01((1f - Mathf.Max(x, y)) * 5f);
    });

    // A ribbon whose edges are torn. It repeats along its length: the noise is read off a circle.
    private static Texture2D Ragged(string name, float half, float tear, float soft, float seed) => Finish(name, 512, 64, (px, py) =>
    {
        float v = Mathf.Abs((py + 0.5f) / 32f - 1f), a = px / 512f * Mathf.PI * 2f, side = py < 32 ? 0f : 31f;
        float n = 0.55f * Ring(a, 1.6f, seed + side) + 0.30f * Ring(a, 5f, seed + 3f + side) + 0.15f * Ring(a, 13f, seed + 8f + side);
        float reach = half + tear * (n * 2f - 1f) * 1.6f;
        return Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((reach - v) / soft + 0.5f)) * (0.80f + 0.35f * Ring(a, 7f, seed + 20f)) * Mathf.Clamp01((1f - v) * 6f);

        static float Ring(float a, float radius, float seed) => Mathf.PerlinNoise(50f + Mathf.Cos(a) * radius + seed, 50f + Mathf.Sin(a) * radius + seed * 1.7f);
    }, true);
}
