using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using Riftmaw.Evolution;
using RoR2;
using UnityEngine;
using UnityEngine.Rendering;

namespace Riftmaw.Shin;

// The extra geometry an adaptation adds to one form, read from the file tools/make_shin_looks.py writes.
internal sealed class ShinLookSet
{
    internal readonly Dictionary<string, Mesh> Meshes = new();
    internal ShinModel.Source[] Tips;
    internal Material Plates;
    private static readonly ShinLookSet[] Loaded = new ShinLookSet[5];

    internal static ShinLookSet Get(int form) => Loaded[form] ??= Read(ShinModel.Get(form));

    private static ShinLookSet Read(ShinModel model)
    {
        using var packed = typeof(ShinLookSet).Assembly.GetManifestResourceStream($"Riftmaw.Shin.Looks{model.Form}.bytes")
            ?? throw new InvalidDataException($"Shin Godzilla's adaptation looks for form {model.Form} are missing from the mod.");
        using var unzip = new GZipStream(packed, CompressionMode.Decompress);
        using var memory = new MemoryStream();
        unzip.CopyTo(memory);
        memory.Position = 0;
        using var r = new BinaryReader(memory);
        if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "LOOK" || r.ReadInt32() != model.Form)
            throw new InvalidDataException($"Shin Godzilla's adaptation looks for form {model.Form} could not be read.");
        var set = new ShinLookSet();
        for (int layers = r.ReadInt32(); layers > 0; layers--)
        {
            string name = Encoding.UTF8.GetString(r.ReadBytes(r.ReadByte()));
            var mesh = r.ReadByte() != 0 ? Copy(r, model.Mesh) : Own(r);
            mesh.name = $"Shin form {model.Form} {name}";
            mesh.bindposes = model.Mesh.bindposes;
            mesh.subMeshCount = r.ReadInt32();
            for (int i = 0; i < mesh.subMeshCount; i++)
            {
                var corners = new int[r.ReadInt32()];
                for (int c = 0; c < corners.Length; c++) corners[c] = r.ReadInt32();
                mesh.SetTriangles(corners, i);
            }
            mesh.RecalculateBounds();
            if (name == "throat") mesh.colors32 = System.Array.ConvertAll(mesh.colors32, Heat);
            if (name == "plates") Flatten(mesh, 0.16f * (model.Form == 4 ? 1.5f : 1f));
            set.Meshes[name] = mesh;
        }
        set.Tips = new ShinModel.Source[r.ReadInt32()];
        for (int i = 0; i < set.Tips.Length; i++) set.Tips[i] = new ShinModel.Source { Bone = r.ReadInt32(), Offset = Point(r) };
        // The plates are the same hide, dried out and darkened.
        set.Plates = new Material(model.Skin) { name = model.Skin.name + " plates", color = model.Form == 2 ? new Color(0.40f, 0.35f, 0.33f) : model.Form == 3 ? new Color(0.60f, 0.47f, 0.45f) : new Color(0.80f, 0.77f, 0.80f) };
        set.Plates.SetFloat("_Smoothness", 0.42f);
        set.Plates.SetFloat("_EmPower", 0f);
        return set;
    }

    private static Vector3 Point(BinaryReader r) => new(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
    private static Color32 Alpha(BinaryReader r) => new(255, 255, 255, r.ReadByte());

    // White-hot where the throat burns brightest, violet towards the edges.
    private static Color32 Heat(Color32 c)
    {
        float a = c.a / 255f;
        Color hot = Color.Lerp(new Color(0.60f, 0.10f, 1f), new Color(1f, 0.72f, 1f), Mathf.Pow(a, 2.5f));
        hot.a = Mathf.Pow(a, 1.4f);
        return hot;
    }

    // A patch of his own skin, lifted slightly off the surface.
    private static Mesh Copy(BinaryReader r, Mesh skin)
    {
        int count = r.ReadInt32();
        float lift = r.ReadSingle();
        var from = new int[count];
        for (int i = 0; i < count; i++) from[i] = r.ReadInt32();
        var colors = new Color32[count];
        for (int i = 0; i < count; i++) colors[i] = Alpha(r);
        var points = skin.vertices;
        var normals = skin.normals;
        var uv = skin.uv;
        var weights = skin.boneWeights;
        return new Mesh
        {
            indexFormat = Format(count),
            vertices = System.Array.ConvertAll(from, i => points[i] + normals[i] * lift),
            normals = System.Array.ConvertAll(from, i => normals[i]),
            uv = System.Array.ConvertAll(from, i => uv[i]),
            boneWeights = System.Array.ConvertAll(from, i => weights[i]),
            colors32 = colors
        };
    }

    private static Mesh Own(BinaryReader r)
    {
        int count = r.ReadInt32();
        var points = new Vector3[count];
        for (int i = 0; i < count; i++) points[i] = Point(r);
        var normals = new Vector3[count];
        for (int i = 0; i < count; i++) normals[i] = new Vector3(r.ReadSByte(), r.ReadSByte(), r.ReadSByte()).normalized;
        var uv = new Vector2[count];
        for (int i = 0; i < count; i++) uv[i] = new Vector2(r.ReadSingle(), r.ReadSingle());
        var colors = new Color32[count];
        for (int i = 0; i < count; i++) colors[i] = Alpha(r);
        var weights = new BoneWeight[count];
        for (int i = 0; i < count; i++)
            weights[i] = new BoneWeight { boneIndex0 = r.ReadByte(), boneIndex1 = r.ReadByte(), boneIndex2 = r.ReadByte(), boneIndex3 = r.ReadByte() };
        for (int i = 0; i < count; i++)
        {
            weights[i].weight0 = r.ReadUInt16() / 65535f;
            weights[i].weight1 = r.ReadUInt16() / 65535f;
            weights[i].weight2 = r.ReadUInt16() / 65535f;
            weights[i].weight3 = r.ReadUInt16() / 65535f;
        }
        return new Mesh { indexFormat = Format(count), vertices = points, normals = normals, uv = uv, colors32 = colors, boneWeights = weights };
    }

    private static IndexFormat Format(int count) => count > ushort.MaxValue ? IndexFormat.UInt32 : IndexFormat.UInt16;

    // A blend shape that sinks the plates under the skin, so a new set can push its way out.
    private static void Flatten(Mesh mesh, float depth)
    {
        var sink = System.Array.ConvertAll(mesh.normals, n => n * -depth);
        mesh.AddBlendShapeFrame("Sunk", 100f, sink, null, null);
    }
}

// What his adaptations do to his body: lit fins, plates, fissures, chest cracks, arcs between the spikes and a burning throat.
internal sealed class ShinLooks
{
    private sealed class Layer
    {
        internal SkinnedMeshRenderer Renderer, Wound;
        internal float Grown, Kick;
        internal bool Lit, Visible;
    }

    private static readonly (Trait Trait, string Mesh)[] Order =
    {
        (Trait.DorsalTargeting, "fins"), (Trait.HardenedCarapace, "plates"), (Trait.AcceleratedRegeneration, "fissures"),
        (Trait.ThermalDischarge, "chest"), (Trait.AtomicInterception, null), (Trait.FocusedFission, "throat")
    };
    private static readonly Color Violet = new(0.50f, 0.12f, 1f), Crimson = new(1f, 0.05f, 0.04f), Ember = new(1f, 0.30f, 0.03f);
    private static readonly int Tint = Shader.PropertyToID("_TintColor"), Fade = Shader.PropertyToID("_Fade"), Shade = Shader.PropertyToID("_Color");
    private static Material crack, wound, skinGlow, arcGlow;
    private const float GrowTime = 3f;

    private readonly ShinRig rig;
    private readonly ShinLookSet set;
    private readonly CharacterModel character;
    private readonly Dictionary<Trait, Layer> layers = new();
    private readonly MaterialPropertyBlock paint = new();
    private readonly LineRenderer[] arcs = new LineRenderer[5];
    private readonly float[] arcUntil = new float[5], arcFrom = new float[5];
    private readonly Vector3[] bend = new Vector3[7];
    private ShinSpray motes;
    private float shown = 1f, nextMote, flicker;

    internal ShinLooks(ShinRig owner)
    {
        rig = owner;
        set = ShinLookSet.Get(rig.Form);
        character = rig.GetComponentInParent<CharacterModel>();
    }

    // An adaptation just did its work: flare for a moment.
    internal void Kick(Trait trait)
    {
        if (layers.TryGetValue(trait, out var layer)) layer.Kick = 1f;
    }

    internal void Dispose()
    {
        if (motes) Object.Destroy(motes.gameObject);
    }

    private Layer Add(Trait trait, string mesh, bool grown)
    {
        var layer = new Layer { Grown = grown ? 1f : 0f, Lit = trait != Trait.HardenedCarapace };
        layers[trait] = layer;
        if (mesh == null)
        {
            for (int i = 0; i < arcs.Length; i++)
            {
                arcs[i] = RiftmawArt.Line(rig.transform, "Interception arc", Color.white, 1f);
                arcs[i].positionCount = bend.Length;
                arcs[i].useWorldSpace = true;
                arcs[i].enabled = false;
                if (Arc()) arcs[i].sharedMaterial = arcGlow;
            }
            motes = ShinSpray.CreateMotes(new Color(0.70f, 0.38f, 1f), (rig.Form == 4 ? 0.34f : 0.18f) * rig.Scale);
            return layer;
        }
        var skin = RiftmawArt.Node(rig.transform, "Shin " + mesh, Vector3.zero).gameObject.AddComponent<SkinnedMeshRenderer>();
        skin.sharedMesh = set.Meshes[mesh];
        skin.rootBone = rig.Skin.rootBone;
        skin.bones = rig.Bones;
        skin.quality = SkinQuality.Bone4;
        skin.localBounds = rig.Skin.localBounds;
        layer.Renderer = skin;
        if (mesh is "chest" or "fissures")
        {
            // A charred edge under the glow, so the cracks read on pale and red skin alike.
            layer.Wound = Object.Instantiate(skin, rig.transform);
            layer.Wound.name = "Shin " + mesh + " edge";
            layer.Wound.sharedMaterial = Wound();
            layer.Wound.shadowCastingMode = ShadowCastingMode.Off;
            layer.Wound.receiveShadows = false;
        }
        if (layer.Lit)
        {
            var material = mesh is "chest" or "fissures" ? Crack() : SkinGlow();
            var all = new Material[skin.sharedMesh.subMeshCount];
            for (int i = 0; i < all.Length; i++) all[i] = material;
            skin.sharedMaterials = all;
            skin.shadowCastingMode = ShadowCastingMode.Off;
            skin.receiveShadows = false;
        }
        else
        {
            skin.sharedMaterial = set.Plates;
            skin.SetBlendShapeWeight(0, 100f * (1f - layer.Grown));
        }
        return layer;
    }

    private static Material Crack()
    {
        if (crack) return crack;
        crack = RiftmawArt.Glow("Shin cracks", CrackTexture("Shin crack core", 26f, 0.16f));
        if (crack) crack.renderQueue = 3001;
        return crack;
    }

    private static Material Wound()
    {
        if (wound) return wound;
        wound = RiftmawArt.Glow("Shin crack edge", CrackTexture("Shin crack edge", 5f, 0f));
        if (wound) wound.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        return wound;
    }

    // Uneven heat under the skin, crossed by brighter veins.
    private static Texture2D Mottle()
    {
        const int size = 128;
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            // Folding the noise back on itself makes the edges meet when it repeats.
            float u = Mathf.Abs(x / (size * 0.5f) - 1f), v = Mathf.Abs(y / (size * 0.5f) - 1f);
            float cloud = Mathf.PerlinNoise(u * 5f + 2f, v * 5f + 7f);
            float vein = 1f - Mathf.Clamp01(Mathf.Abs(Mathf.PerlinNoise(u * 11f + 13f, v * 11f + 3f) - 0.5f) * 7f);
            pixels[y * size + x] = new Color32(255, 255, 255, (byte)(255f * Mathf.Clamp01(0.22f + 0.45f * cloud + 0.55f * vein)));
        }
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = "Shin mottled glow", wrapMode = TextureWrapMode.Repeat };
        texture.SetPixels32(pixels);
        texture.Apply(true, true);
        return texture;
    }

    // Bright down the middle with a ragged edge; tightness sets how quickly it falls off, halo how much soft light surrounds it.
    private static Texture2D CrackTexture(string name, float tightness, float halo)
    {
        const int length = 128, across = 32;
        var pixels = new Color32[length * across];
        for (int y = 0; y < across; y++)
        for (int x = 0; x < length; x++)
        {
            float v = (y + 0.5f) / across * 2f - 1f, u = x / (float)length * Mathf.PI * 2f;
            float ragged = v + 0.10f * Mathf.Sin(u * 3f) + 0.06f * Mathf.Sin(u * 7f + 1.3f);
            float edge = 1f - v * v, alpha = Mathf.Exp(-ragged * ragged * tightness) * Mathf.Clamp01(edge * 3f) + halo * edge * edge;
            pixels[y * length + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(255f * Mathf.Clamp01(alpha)));
        }
        var texture = new Texture2D(length, across, TextureFormat.RGBA32, true) { name = name, wrapModeU = TextureWrapMode.Repeat, wrapModeV = TextureWrapMode.Clamp };
        texture.SetPixels32(pixels);
        texture.Apply(true, true);
        return texture;
    }

    private static Material Arc()
    {
        if (!arcGlow) arcGlow = RiftmawArt.Glow("Shin arcs", RiftmawArt.BeamTexture());
        return arcGlow;
    }

    internal static Material SkinGlow()
    {
        if (skinGlow) return skinGlow;
        skinGlow = RiftmawArt.Glow("Shin skin glow", Mottle());
        if (skinGlow) skinGlow.SetFloat("_Cull", (float)CullMode.Back);
        return skinGlow;
    }

    // shed: how much of this he has lost along with his old skin. Nothing new grows on a body he is leaving.
    internal void Update(float dt, ShinGrowth growth, bool dead, float shed, bool leaving)
    {
        foreach (var (trait, mesh) in Order)
            if (!leaving && growth.Has(trait) && !layers.ContainsKey(trait))
                Add(trait, mesh, !growth.Shown.Add(trait));
        if (layers.Count == 0) return;

        shown = Mathf.MoveTowards(shown, dead ? 0f : 1f, dt / 3.5f);
        flicker += dt;
        rig.Skin.GetPropertyBlock(paint);
        float near = paint.HasFloat(Fade) ? paint.GetFloat(Fade) : 1f;
        bool visible = !character || character.visibility == VisibilityLevel.Visible;
        float light = visible ? shown * Mathf.Clamp01(near) * (1f - shed) : 0f;
        foreach (var pair in layers)
        {
            var layer = pair.Value;
            layer.Grown = Mathf.MoveTowards(layer.Grown, 1f, dt / GrowTime);
            layer.Visible = visible;
            layer.Kick = Mathf.MoveTowards(layer.Kick, 0f, dt / 0.7f);
            float grown = Mathf.SmoothStep(0f, 1f, layer.Grown), lit = light * grown * (1f + 1.6f * layer.Kick);
            switch (pair.Key)
            {
                case Trait.DorsalTargeting: Fins(layer, lit); break;
                case Trait.HardenedCarapace: Plates(layer, grown * (1f - shed)); break;
                case Trait.AcceleratedRegeneration: Glow(layer, Crimson, light * grown, light * grown * (0.75f + (layer.Kick > 0f ? 1.05f : 0.65f) * Heartbeat(layer.Kick > 0f ? 0.8f : 1.7f))); break;
                case Trait.ThermalDischarge: Glow(layer, Ember, light * grown, lit * (1.7f + 0.5f * Waver(1.1f, 0f))); break;
                case Trait.AtomicInterception: Arcs(lit, dt); break;
                case Trait.FocusedFission: Glow(layer, Color.white, 0f, lit * (1.15f + 0.30f * Waver(0.8f, 5f) + 0.9f * rig.Glow)); break;
            }
        }
    }

    private float Waver(float speed, float offset) => Mathf.PerlinNoise(flicker * speed + offset, offset * 1.7f) * 2f - 1f;

    // Two quick beats, then a rest.
    private float Heartbeat(float period)
    {
        float t = Mathf.Repeat(flicker, period);
        return Mathf.Exp(-Mathf.Pow((t - 0.16f) / 0.10f, 2f)) + 0.65f * Mathf.Exp(-Mathf.Pow((t - 0.46f) / 0.15f, 2f));
    }

    private void Glow(Layer layer, Color color, float edge, float strength)
    {
        if (layer.Wound)
        {
            // The scars stay after the light has gone out of them.
            edge = Mathf.Max(edge, shown < 1f ? 0.7f : 0f);
            layer.Wound.enabled = edge > 0.01f && layer.Visible;
            paint.Clear();
            paint.SetColor(Tint, new Color(0.10f, 0.012f, 0.012f, 0.88f * edge));
            layer.Wound.SetPropertyBlock(paint);
        }
        layer.Renderer.enabled = strength > 0.01f;
        layer.Renderer.GetPropertyBlock(paint);
        paint.SetColor(Tint, color * strength);
        layer.Renderer.SetPropertyBlock(paint);
    }

    // Each group of spikes brightens on its own clock, as if searching.
    private void Fins(Layer layer, float strength)
    {
        layer.Renderer.enabled = strength > 0.01f;
        for (int i = 0; i < layer.Renderer.sharedMesh.subMeshCount; i++)
        {
            float seek = Mathf.Pow(Mathf.Clamp01(0.5f + 0.75f * Waver(0.75f, 11f * i + 3f)), 2f);
            paint.Clear();
            paint.SetColor(Tint, Violet * (strength * (0.30f + 0.95f * seek) * (rig.Form == 4 ? 2f : 1.5f)));
            layer.Renderer.SetPropertyBlock(paint, i);
        }
    }

    private void Plates(Layer layer, float grown)
    {
        layer.Renderer.SetBlendShapeWeight(0, 100f * (1f - grown));
        // Listed with the body, so cloaking, hit flashes and the camera fade treat the plates as skin.
        if (character && System.Array.FindIndex(character.baseRendererInfos, info => info.renderer == layer.Renderer) < 0)
        {
            var infos = character.baseRendererInfos;
            System.Array.Resize(ref infos, infos.Length + 1);
            infos[infos.Length - 1] = new CharacterModel.RendererInfo
            {
                renderer = layer.Renderer, defaultMaterial = set.Plates, defaultShadowCastingMode = ShadowCastingMode.On
            };
            character.baseRendererInfos = infos;
        }
        rig.Skin.GetPropertyBlock(paint);
        paint.SetColor(Shade, Color.Lerp(Color.white, rig.Form == 4 ? new Color(0.66f, 0.62f, 0.66f) : new Color(0.72f, 0.64f, 0.63f), grown));
        rig.Skin.SetPropertyBlock(paint);
    }

    private Vector3 Tip(int index)
    {
        var tip = set.Tips[index];
        return rig.Bones[tip.Bone].TransformPoint(tip.Offset);
    }

    // Purple arcs jump from spike to spike while sparks gather around them.
    private void Arcs(float strength, float dt)
    {
        for (int i = 0; i < arcs.Length; i++)
        {
            var arc = arcs[i];
            if (flicker >= arcUntil[i])
            {
                bool on = !arc.enabled && strength > 0.05f;
                arc.enabled = on;
                arcUntil[i] = flicker + (on ? Random.Range(0.10f, 0.24f) : Random.Range(0.10f, 0.75f));
                if (!on) continue;
                int from = Random.Range(0, set.Tips.Length), to = Mathf.Clamp(from + Random.Range(1, 4) * (Random.value < 0.5f ? -1 : 1), 0, set.Tips.Length - 1);
                if (to == from) to = from == 0 ? 1 : from - 1;
                Vector3 a = Tip(from), b = Tip(to);
                float reach = (b - a).magnitude;
                for (int k = 0; k < bend.Length; k++)
                {
                    float t = k / (bend.Length - 1f), slack = Mathf.Sin(t * Mathf.PI);
                    bend[k] = rig.transform.InverseTransformPoint(Vector3.Lerp(a, b, t) + slack * (Random.insideUnitSphere * 0.24f + Vector3.up * 0.22f) * reach);
                }
                arc.useWorldSpace = false;
                arc.SetPositions(bend);
                arcFrom[i] = flicker;
            }
            if (!arc.enabled) continue;
            float life = Mathf.Clamp01((arcUntil[i] - flicker) / Mathf.Max(0.01f, arcUntil[i] - arcFrom[i]));
            arc.widthMultiplier = rig.Scale * (0.05f + 0.10f * life) * (rig.Form == 4 ? 2f : 1f) * Mathf.Min(1.6f, strength);
            arc.startColor = arc.endColor = new Color(0.78f, 0.48f, 1f, Mathf.Clamp01(strength));
        }
        if (strength < 0.05f || flicker < nextMote) return;
        nextMote = flicker + 0.018f;
        Vector3 at = Tip(Random.Range(0, set.Tips.Length)), away = Random.onUnitSphere * (rig.Form == 4 ? 0.75f : 0.45f) * rig.Scale;
        motes.Mote(at + away, -away * 1.5f + Vector3.up * 0.15f);
    }
}
