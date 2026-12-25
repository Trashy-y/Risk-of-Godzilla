using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using Riftmaw.Evolution;
using RoR2;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace Riftmaw.Shin;

// One evolution: both bodies' movement on a shared clock, read from the file tools/export_shin_evolution.py writes.
internal sealed class ShinScene
{
    internal int From, To;
    internal float Length;
    internal ShinClip Old, New;
    internal ShinPeel OldPeel, NewPeel;
    internal readonly List<(string Name, float Time)> Cues = new();
    private float[] morph, front, tint;
    private static readonly ShinScene[] Loaded = new ShinScene[4];

    // The moment the last of the old skin is gone and the game swaps one body for the next.
    internal float Gone => Cue("gone");
    internal float Split => Cue("split");
    // From here on moving or attacking cuts the scene short.
    internal float Free => Cue("free");
    internal float Morph(float time) => Value(morph, time);
    internal float Front(float time) => Value(front, time);
    internal float Tint(float time) => Value(tint, time);

    internal static ShinScene Get(int from) => Loaded[from] ??= Read(from);

    private float Cue(string name) => Cues.Find(cue => cue.Name == name).Time;

    private float Value(float[] curve, float time)
    {
        float at = Mathf.Clamp01(time / Length) * (curve.Length - 1);
        int i = Mathf.Min((int)at, curve.Length - 2);
        return Mathf.Lerp(curve[i], curve[i + 1], at - i);
    }

    private static ShinScene Read(int from)
    {
        using var packed = typeof(ShinScene).Assembly.GetManifestResourceStream($"Riftmaw.Shin.Evolve{from}{from + 1}.bytes")
            ?? throw new InvalidDataException($"Shin Godzilla's evolution from form {from} is missing from the mod.");
        using var unzip = new GZipStream(packed, CompressionMode.Decompress);
        using var memory = new MemoryStream();
        unzip.CopyTo(memory);
        memory.Position = 0;
        using var r = new BinaryReader(memory);
        var scene = new ShinScene { From = from, To = from + 1 };
        if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "EVOL" || r.ReadInt32() != scene.From || r.ReadInt32() != scene.To)
            throw new InvalidDataException($"Shin Godzilla's evolution from form {from} could not be read.");
        scene.Length = r.ReadSingle();
        int frames = r.ReadInt32();
        scene.morph = Curve();
        scene.front = Curve();
        scene.tint = Curve();
        for (int i = r.ReadByte(); i > 0; i--) scene.Cues.Add((Encoding.UTF8.GetString(r.ReadBytes(r.ReadByte())), r.ReadSingle()));
        var blood = new ShinBleed[r.ReadByte()];
        for (int i = 0; i < blood.Length; i++)
            blood[i] = new ShinBleed { Mouth = r.ReadByte() != 0, From = r.ReadSingle(), To = r.ReadSingle(), Amount = r.ReadSingle(), Outward = r.ReadSingle(), Forward = r.ReadSingle() };
        scene.Old = Clip(ShinModel.Get(scene.From), out scene.OldPeel);
        scene.Old.Blood = blood;
        scene.New = Clip(ShinModel.Get(scene.To), out scene.NewPeel);
        return scene;

        float[] Curve()
        {
            var curve = new float[frames];
            for (int i = 0; i < frames; i++) curve[i] = r.ReadSingle();
            return curve;
        }

        ShinClip Clip(ShinModel model, out ShinPeel peel)
        {
            int first = r.ReadInt32(), count = r.ReadInt32(), bones = model.Names.Length;
            var idle = model.Clips["Idle"];
            var clip = new ShinClip
            {
                Name = "Evolving", Frames = count, Start = scene.Length * first / (frames - 1), Length = scene.Length * (first + count - 1) / (frames - 1),
                Travel = new float[count], Turn = new Quaternion[bones][], Move = new Vector3[bones][], Grow = new float[bones][],
                Steps = Array.Empty<(float, bool)>(), Hits = Array.Empty<ShinHit>(), Blood = Array.Empty<ShinBleed>(),
                Next = scene.Length, GillDrip = idle.GillDrip, MouthDrip = idle.MouthDrip
            };
            for (int b = 0; b < bones; b++)
            {
                int kind = r.ReadByte();
                var keys = clip.Turn[b] = new Quaternion[(kind & 1) != 0 ? count : 1];
                for (int i = 0; i < keys.Length; i++)
                    keys[i] = new Quaternion(r.ReadInt16() / 32767f, r.ReadInt16() / 32767f, r.ReadInt16() / 32767f, r.ReadInt16() / 32767f).normalized;
                var path = clip.Move[b] = new Vector3[count];
                for (int i = 0; i < count; i++) path[i] = new Vector3(r.ReadInt16(), r.ReadInt16(), r.ReadInt16()) / 4000f;
                if ((kind & 2) == 0) continue;
                var size = clip.Grow[b] = new float[count];
                for (int i = 0; i < count; i++) size[i] = r.ReadUInt16() / 8192f;
            }
            var places = new float[model.Mesh.vertexCount];
            for (int i = 0; i < places.Length; i++) places[i] = r.ReadUInt16() / 10000f - 1.5f;
            peel = new ShinPeel(model, places);
            return clip;
        }
    }
}

// One form's skin with its triangles sorted by how far they lie from the chest, so any stretch of it can be drawn by choosing a range.
internal sealed class ShinPeel
{
    internal readonly Mesh Skin, Glow;
    internal readonly float[] Bones;
    // How far the glow spreads from the tear, on the same scale.
    internal const float Reach = 0.75f;
    private readonly float[] order;
    private const MeshUpdateFlags Quiet = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontResetBoneBounds;

    internal ShinPeel(ShinModel model, float[] places)
    {
        var corners = model.Mesh.triangles;
        order = new float[corners.Length / 3];
        var rank = new int[order.Length];
        for (int i = 0; i < order.Length; i++)
        {
            order[i] = (places[corners[i * 3]] + places[corners[i * 3 + 1]] + places[corners[i * 3 + 2]]) / 3f;
            rank[i] = i;
        }
        Array.Sort(order, rank);
        var sorted = new int[corners.Length];
        for (int i = 0; i < rank.Length; i++) Array.Copy(corners, rank[i] * 3, sorted, i * 3, 3);
        Skin = Object.Instantiate(model.Mesh);
        Skin.name = model.Mesh.name + " (peeling)";
        Skin.triangles = sorted;
        Glow = Object.Instantiate(Skin);
        Glow.name = model.Mesh.name + " (burning edge)";
        var points = Glow.vertices;
        var normals = Glow.normals;
        for (int i = 0; i < points.Length; i++) points[i] += normals[i] * 0.006f;
        Glow.vertices = points;
        Glow.colors32 = Enumerable.Repeat(new Color32(255, 255, 255, 255), points.Length).ToArray();
        // Laid out by distance from the chest, so the picture of the burning edge only has to slide.
        var uv = Glow.uv;
        for (int i = 0; i < uv.Length; i++) uv[i] = new Vector2(places[i] / (2f * Reach), uv[i].x * 5f + uv[i].y * 7f);
        Glow.uv = uv;

        // How far out each bone sits, for whatever hangs from it.
        Bones = new float[model.Names.Length];
        var share = new float[Bones.Length];
        var weights = model.Mesh.boneWeights;
        for (int i = 0; i < weights.Length; i++)
        {
            Bones[weights[i].boneIndex0] += places[i];
            share[weights[i].boneIndex0]++;
        }
        for (int i = 0; i < Bones.Length; i++)
            Bones[i] = share[i] > 0f ? Bones[i] / share[i] : model.Parents[i] >= 0 ? Bones[model.Parents[i]] : 0.7f;
    }

    internal void Show(Mesh mesh, float from, float to)
    {
        int first = Find(from), last = Mathf.Max(first, Find(to));
        mesh.SetSubMesh(0, new SubMeshDescriptor(first * 3, (last - first) * 3) { bounds = mesh.bounds, vertexCount = mesh.vertexCount }, Quiet);
    }

    private int Find(float place)
    {
        int at = Array.BinarySearch(order, place);
        return at < 0 ? ~at : at;
    }
}

// Plays an evolution on one of its two bodies. The old body carries the new one inside it as an empty shell until the game swaps them.
internal sealed class ShinChange
{
    private static readonly int Tint = Shader.PropertyToID("_TintColor"), Shade = Shader.PropertyToID("_Color"), Place = Shader.PropertyToID("_MainTex_ST");
    private readonly ShinRig rig;
    private readonly ShinScene scene;
    private readonly ShinPeel peel;
    private readonly bool fresh, lead;
    private readonly float size, otherSize;
    private readonly SkinnedMeshRenderer glow;
    private readonly MaterialPropertyBlock paint = new();
    private readonly CharacterModel character;
    private readonly Dictionary<ItemDisplay, (Vector3 Size, float Place)> worn = new();
    private readonly ShinRig inner;
    private readonly Light heat;
    private readonly Quaternion lean;
    private ShinSpray steam;
    private float time, steamOwed, bloodOwed, nextScan;
    internal bool Done { get; private set; }
    internal bool Fresh => fresh;
    internal float Time => time;

    // fresh: this is the new form. lead: this body belongs to the game and makes the noise, dust and blood.
    internal ShinChange(ShinRig rig, ShinScene scene, bool fresh, bool lead, float time, Quaternion lean)
    {
        this.rig = rig;
        this.scene = scene;
        this.fresh = fresh;
        this.lead = lead;
        this.time = time;
        this.lean = lean;
        peel = fresh ? scene.NewPeel : scene.OldPeel;
        size = rig.transform.localScale.y;
        otherSize = size * (fresh ? ShinContent.Size(scene.From) / ShinContent.Size(scene.To) : ShinContent.Size(scene.To) / ShinContent.Size(scene.From));
        rig.Skin.sharedMesh = peel.Skin;
        glow = RiftmawArt.Node(rig.transform, "Shin burning edge", Vector3.zero).gameObject.AddComponent<SkinnedMeshRenderer>();
        glow.sharedMesh = peel.Glow;
        glow.sharedMaterial = Burn(scene.To);
        glow.rootBone = rig.Skin.rootBone;
        glow.bones = rig.Bones;
        glow.quality = SkinQuality.Bone4;
        glow.localBounds = rig.Skin.localBounds;
        glow.shadowCastingMode = ShadowCastingMode.Off;
        glow.receiveShadows = false;
        if (!lead) return;

        character = rig.GetComponentInParent<CharacterModel>();
        steam = ShinSpray.Create(SprayKind.Steam, 2.4f, (scene.To == 4 ? 1.7f : 1.15f) * rig.Scale, 40f, 0f);
        heat = RiftmawArt.Node(rig.transform, "Shin change light", Vector3.zero).gameObject.AddComponent<Light>();
        heat.type = LightType.Point;
        heat.color = Hot;
        heat.range = scene.To == 4 ? 15f : 11f;
        heat.intensity = 0f;
        heat.shadows = LightShadows.None;
        if (fresh) return;
        inner = ShinModel.Get(scene.To).Create(rig.transform.parent, ShinContent.Size(scene.To));
        inner.Shell = true;
        inner.Change(scene, true, false, time, Quaternion.identity);
    }

    // Raw red while the third form tears out of the second; violet once there is a reactor inside him.
    private Color Hot => scene.To == 4 ? new Color(0.55f, 0.10f, 1f) : new Color(1f, 0.13f, 0.03f);
    private Color Dark => scene.To == 4 ? new Color(0.20f, 0.15f, 0.16f) : new Color(0.42f, 0.13f, 0.09f);

    // What is left of the adaptations on the old body.
    internal float Shed => fresh ? 0f : Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(scene.Split - 0.6f, scene.Split + 0.7f, time));

    internal void Dispose()
    {
        if (glow) Object.Destroy(glow.gameObject);
        if (heat) Object.Destroy(heat.gameObject);
        if (steam) steam.Finish();
        steam = null;
        if (inner) Object.Destroy(inner.gameObject);
        foreach (var item in worn)
            if (item.Key) item.Key.transform.localScale = item.Value.Size;
        worn.Clear();
        if (rig && rig.Skin) rig.Skin.sharedMesh = rig.Model.Mesh;
        if (rig)
        {
            rig.transform.localScale = Vector3.one * size;
            rig.transform.localRotation = Quaternion.identity;
        }
        Done = true;
    }

    internal void Update(float dt)
    {
        float before = time;
        time = rig.Current == Clip ? rig.CurrentTime : time + dt;
        float front = scene.Front(time), grown = scene.Morph(time);
        rig.transform.localScale = Vector3.one * Mathf.LerpUnclamped(size, otherSize, fresh ? 1f - grown : grown);
        if (fresh && lead)
            rig.transform.localRotation = Quaternion.Slerp(lean, Quaternion.identity, Mathf.SmoothStep(0f, 1f, (time - scene.Gone) / 1.2f));

        Skin(front);
        Edge(front);
        if (!lead) return;
        Items(front);
        for (int i = 0; i < scene.Cues.Count; i++)
        {
            var (name, at) = scene.Cues[i];
            // The swap itself belongs to the new body.
            if (at <= before - (fresh && before <= scene.Gone + 0.1f ? 0.1f : 0f) || at > time || (at >= scene.Gone) != fresh) continue;
            Cue(name);
        }
        Vent(dt, front);
        if (fresh && time >= scene.Length) Dispose();
    }

    internal ShinClip Clip => fresh ? scene.New : scene.Old;

    private void Skin(float front)
    {
        // The new skin starts a little ahead of the tear, so no gap ever shows between the two.
        if (fresh) peel.Show(peel.Skin, -9f, front + 0.45f);
        else peel.Show(peel.Skin, front, 9f);
        rig.Skin.enabled = fresh ? front > -0.9f : front < 2.9f;
        if (fresh) return;
        rig.Skin.GetPropertyBlock(paint);
        var skin = rig.Growth && rig.Growth.Has(Trait.HardenedCarapace) && paint.HasColor(Shade) ? paint.GetColor(Shade) : Color.white;
        paint.SetColor(Shade, skin * Color.Lerp(Color.white, Dark, 0.85f * scene.Tint(time)));
        rig.Skin.SetPropertyBlock(paint);
    }

    // The tear burns: white-hot at its lip, breaking up into veins along the skin on either side.
    private void Edge(float front)
    {
        bool lit = front > -1.2f && front < 3.6f;
        glow.enabled = lit;
        float pulse = 0.85f + 0.3f * Mathf.PerlinNoise(time * 7f, 3f);
        if (heat)
        {
            heat.intensity = (lit ? Mathf.Clamp01((front + 1.2f) / 1.2f) * Mathf.Clamp01((3.6f - front) / 1.2f) : 0f) * 3.2f * pulse;
            heat.transform.position = rig.Bones[Core].position + rig.transform.forward * 0.8f + Vector3.up * 0.4f;
        }
        if (!lit) return;
        peel.Show(peel.Glow, fresh ? front - ShinPeel.Reach : front, fresh ? front + 0.45f : front + ShinPeel.Reach);
        paint.Clear();
        paint.SetColor(Tint, Color.white * pulse);
        // The picture of the edge travels with the tear.
        paint.SetVector(Place, new Vector4(1f, 1f, 0.5f - front / (2f * ShinPeel.Reach), time * 0.05f));
        glow.SetPropertyBlock(paint);
    }

    private static readonly Material[] burns = new Material[5];

    private static Material Burn(int to)
    {
        if (burns[to]) return burns[to];
        const int along = 256, across = 256;
        Color lip = to == 4 ? new Color(1f, 0.80f, 1f) : new Color(1f, 0.80f, 0.42f);
        Color flame = to == 4 ? new Color(0.62f, 0.13f, 1f) : new Color(1f, 0.20f, 0.03f);
        Color ember = to == 4 ? new Color(0.24f, 0.03f, 0.62f) : new Color(0.60f, 0.03f, 0.015f);
        var pixels = new Color[along * across];
        for (int y = 0; y < across; y++)
        for (int x = 0; x < along; x++)
        {
            float d = ((x + 0.5f) / along * 2f - 1f) * ShinPeel.Reach, far = Mathf.Abs(d);
            // Folded so the picture repeats without a seam.
            float v = Mathf.Abs(y / (across * 0.5f) - 1f);
            float veins = 1f - Mathf.Clamp01(Mathf.Abs(Mathf.PerlinNoise(d * 9f + 20f, v * 13f + 5f) - 0.5f) * 9f);
            float fine = 1f - Mathf.Clamp01(Mathf.Abs(Mathf.PerlinNoise(d * 21f + 40f, v * 30f + 9f) - 0.5f) * 8f);
            float ragged = far + 0.05f * (Mathf.PerlinNoise(d * 6f + 3f, v * 22f + 2f) - 0.5f);
            float heat = Mathf.Exp(-ragged * ragged / 0.0022f);
            float crack = (0.75f * veins + 0.45f * fine) * Mathf.Exp(-far / 0.20f);
            float haze = 0.30f * Mathf.Exp(-far / 0.12f);
            float strength = Mathf.Clamp01(heat + crack + haze) * Mathf.Clamp01((ShinPeel.Reach - far) * 5f);
            Color color = Color.Lerp(ember, flame, Mathf.Clamp01(strength * 1.6f));
            color = Color.Lerp(color, lip, heat);
            color.a = strength;
            pixels[y * along + x] = color;
        }
        var texture = new Texture2D(along, across, TextureFormat.RGBA32, true) { name = "Shin burning edge", wrapModeU = TextureWrapMode.Clamp, wrapModeV = TextureWrapMode.Repeat };
        texture.SetPixels(pixels);
        texture.Apply(true, true);
        var material = RiftmawArt.Glow("Shin burning edge " + to, texture);
        if (material) material.SetFloat("_Cull", (float)CullMode.Back);
        return burns[to] = material;
    }

    private int core = -1;
    private int Core => core >= 0 ? core : core = Array.FindIndex(rig.Model.Names, n => n == (rig.Form == 3 ? "spine2" : "spine1"));

    // Whatever he wears sinks into the old skin as the tear reaches it, and pushes back out of the new one.
    private void Items(float front)
    {
        if (!character) return;
        if (time >= nextScan)
        {
            if (time > scene.Gone + 1f || !fresh) nextScan = time + 0.25f;
            foreach (var item in character.GetComponentsInChildren<ItemDisplay>(true))
            {
                if (worn.ContainsKey(item)) continue;
                float place = 1f;
                for (var at = item.transform.parent; at; at = at.parent)
                {
                    int bone = Array.IndexOf(rig.Bones, at);
                    if (bone < 0) continue;
                    place = peel.Bones[bone];
                    break;
                }
                worn[item] = (item.transform.localScale, place);
            }
        }
        foreach (var item in worn)
        {
            if (!item.Key) continue;
            float shown = fresh
                ? Mathf.InverseLerp(0f, 0.7f, time - scene.Gone - 0.3f - 0.7f * Mathf.Max(0f, item.Value.Place))
                : 1f - Mathf.InverseLerp(item.Value.Place - 0.7f, item.Value.Place - 0.1f, front);
            item.Key.transform.localScale = item.Value.Size * Mathf.Max(0.001f, Mathf.SmoothStep(0f, 1f, shown));
        }
    }

    private void Cue(string name)
    {
        var self = rig.Body.gameObject;
        Vector3 feet = rig.transform.position;
        float big = scene.To == 4 ? 1.4f : 1f;
        switch (name)
        {
            case "cry":
                Util.PlaySound("Play_alloyHunter_VO_death", self);
                rig.Shake(0.15f, 0.8f, 40f);
                break;
            case "fall":
                RiftmawArt.DustAt(feet, RiftmawArt.SlamDust, 2.4f * big, out _);
                RiftmawArt.DustAt(feet + rig.transform.forward * (1.6f * rig.Scale), RiftmawArt.SlamDust, 1.8f * big, out _);
                Util.PlaySound("Play_parent_attack1_slam", self);
                rig.Shake(0.4f, 0.5f, 60f);
                break;
            case "split":
                Util.PlaySound("Play_acid_larva_attack1_explo", self);
                break;
            case "heave":
                Util.PlaySound("Play_acid_larva_impact", self);
                rig.Shake(0.16f * big, 0.45f, 45f);
                Steam(14, 2.6f);
                break;
            case "arms":
                Util.PlaySound("Play_acid_larva_attack1_explo", self);
                rig.Shake(0.25f, 0.4f, 45f);
                rig.Spurt(rig.Bones[Core].position, 90, 3.4f);
                Steam(12, 3f);
                break;
            case "gone":
                Util.PlaySound("Play_acid_larva_attack1_explo", self);
                rig.Shake(0.3f * big, 0.6f, 60f);
                Steam(scene.To == 4 ? 34 : 20, 3.4f);
                break;
            case "left":
            case "right":
                rig.Footfall(feet + rig.transform.right * ((name == "right" ? 0.7f : -0.7f) * rig.Scale), 1.4f);
                break;
            case "roar":
                Util.PlaySound("Play_alloyHunter_VO_short_loud", self);
                rig.Shake(0.4f * big, 1.4f, 90f);
                break;
        }
    }

    // Steam and blood pour out along the tear.
    private void Vent(float dt, float front)
    {
        float open = Mathf.Clamp01((time - scene.Split + 0.3f) / 0.8f) * Mathf.Clamp01((scene.Gone + 2.2f - time) / 1.8f);
        steamOwed += (scene.To == 4 ? 34f : 20f) * open * dt;
        if (scene.To == 4 && !fresh && time > 0.8f && time < scene.Split) steamOwed += 9f * dt;
        while (steamOwed >= 1f)
        {
            steamOwed -= 1f;
            steam.Mote(Tear(front), Random.insideUnitSphere * 0.5f + Vector3.up * Random.Range(0.9f, 2.4f));
        }
        if (fresh || time < scene.Split || front < -0.3f) return;
        bloodOwed += (scene.To == 4 ? 45f : 110f) * dt;
        if (bloodOwed < 7f) return;
        rig.Spurt(Tear(front), (int)bloodOwed, 1.5f);
        bloodOwed = 0f;
    }

    private void Steam(int count, float speed)
    {
        for (int i = 0; i < count; i++)
        {
            Vector3 way = Random.onUnitSphere;
            way.y = Mathf.Abs(way.y) * 0.7f;
            steam.Mote(rig.Bones[Core].position + way * (0.5f * rig.Scale), way * (speed * Random.Range(0.5f, 1.2f)));
        }
    }

    // A point somewhere near the edge of the tear.
    private Vector3 Tear(float front)
    {
        int best = Core;
        float nearest = float.MaxValue;
        for (int i = 0; i < 7; i++)
        {
            int bone = Random.Range(0, rig.Bones.Length);
            float away = Mathf.Abs(peel.Bones[bone] - Mathf.Clamp(front, 0f, 2.3f));
            if (away >= nearest) continue;
            nearest = away;
            best = bone;
        }
        return rig.Bones[best].position + Random.insideUnitSphere * (0.35f * rig.Scale);
    }
}
