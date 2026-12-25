using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;

namespace Riftmaw.Shin;

internal enum HitShape : byte { Cone, Line, Circle, Seek }

internal struct ShinHit
{
    internal float From, To, Reach, Size;
    internal HitShape Shape;
}

internal struct ShinBleed
{
    internal bool Mouth;
    internal float From, To, Amount, Outward, Forward;
}

// One baked animation. Rotations are local to the parent bone; a track that never changes holds a single key.
internal sealed class ShinClip
{
    internal string Name;
    internal float Length, Next, GillDrip, MouthDrip;
    internal bool Loops, Upper;
    internal int Frames;
    // When the first frame plays. Only the second body of an evolution comes in late.
    internal float Start;
    internal float[] Travel;
    internal Quaternion[][] Turn;
    internal Vector3[][] Move;
    // How much bigger than its parent each bone is, while he changes shape. Null for every ordinary clip.
    internal float[][] Grow;
    internal (float Time, bool Right)[] Steps;
    internal ShinHit[] Hits;
    internal ShinBleed[] Blood;
    internal readonly Dictionary<string, float> Marks = new();

    internal float Mark(string name) => Marks.TryGetValue(name, out float time) ? time : Length;

    private void Locate(float time, out int a, out int b, out float blend)
    {
        float frame = Mathf.Clamp01((time - Start) / (Length - Start)) * (Frames - 1);
        a = Mathf.Min((int)frame, Frames - 1);
        b = Mathf.Min(a + 1, Frames - 1);
        blend = frame - a;
    }

    internal float TravelAt(float time)
    {
        Locate(time, out int a, out int b, out float blend);
        return Mathf.Lerp(Travel[a], Travel[b], blend);
    }

    internal void Sample(float time, Vector3[] rest, Quaternion[] turn, Vector3[] move)
    {
        if (Loops) time = Mathf.Repeat(time, Length);
        Locate(time, out int a, out int b, out float blend);
        for (int i = 0; i < turn.Length; i++)
        {
            var keys = Turn[i];
            turn[i] = keys.Length == 1 ? keys[0] : Quaternion.Lerp(keys[a], keys[b], blend);
            var path = Move[i];
            move[i] = path == null ? rest[i] : Vector3.Lerp(path[a], path[b], blend);
        }
    }

    internal float GrownAt(float time, int bone)
    {
        var sizes = Grow[bone];
        if (sizes == null) return 1f;
        Locate(time, out int a, out int b, out float blend);
        return Mathf.Lerp(sizes[a], sizes[b], blend);
    }
}

// Everything the mod knows about one form's looks, read from the file tools/export_shin.py writes.
internal sealed class ShinModel
{
    internal struct Source { internal int Bone; internal Vector3 Offset, Outward; }

    internal int Form;
    internal string[] Names;
    internal int[] Parents;
    internal Vector3[] Heads, Rest;
    internal bool[] Legs, Necks;
    internal Mesh Mesh;
    internal Material Skin;
    internal Source[] Gills;
    internal Source Snout, Lip;
    internal readonly Dictionary<string, ShinClip> Clips = new();
    private static readonly ShinModel[] Loaded = new ShinModel[5];

    internal static ShinModel Get(int form) => Loaded[form] ??= Read(form);

    private static ShinModel Read(int form)
    {
        using var packed = typeof(ShinModel).Assembly.GetManifestResourceStream($"Riftmaw.Shin.Form{form}.bytes")
            ?? throw new InvalidDataException($"Shin Godzilla form {form} is missing from the mod.");
        using var unzip = new GZipStream(packed, CompressionMode.Decompress);
        using var memory = new MemoryStream();
        unzip.CopyTo(memory);
        memory.Position = 0;
        using var r = new BinaryReader(memory);
        if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "SHIN" || r.ReadInt32() != form)
            throw new InvalidDataException($"Shin Godzilla form {form} could not be read.");
        var model = new ShinModel { Form = form };
        model.ReadBones(r);
        model.ReadMesh(r);
        model.ReadSkin(r);
        model.ReadSources(r);
        int clips = r.ReadInt32();
        for (int i = 0; i < clips; i++)
        {
            var clip = ReadClip(r, model.Names.Length);
            model.Clips[clip.Name] = clip;
        }
        return model;
    }

    private static string Text(BinaryReader r) => Encoding.UTF8.GetString(r.ReadBytes(r.ReadByte()));
    private static Vector3 Point(BinaryReader r) => new(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());

    private void ReadBones(BinaryReader r)
    {
        int count = r.ReadInt32();
        Names = new string[count];
        Parents = new int[count];
        Heads = new Vector3[count];
        Rest = new Vector3[count];
        Legs = new bool[count];
        Necks = new bool[count];
        for (int i = 0; i < count; i++)
        {
            Names[i] = Text(r);
            Parents[i] = r.ReadInt32();
            Heads[i] = Point(r);
            Rest[i] = Parents[i] < 0 ? Heads[i] : Heads[i] - Heads[Parents[i]];
            string plain = Names[i].Replace("bip_", "");
            Necks[i] = plain.StartsWith("neck") || plain.StartsWith("head");
        }
        // A leg is every bone between the pelvis and a toe, plus whatever hangs from it.
        int pelvis = System.Array.FindIndex(Names, n => n.Contains("pelvis"));
        for (int i = 0; i < count; i++)
        {
            if (!Names[i].ToLowerInvariant().Contains("toe")) continue;
            for (int b = i; b >= 0 && b != pelvis; b = Parents[b]) Legs[b] = true;
        }
        for (int i = 0; i < count; i++)
            if (Parents[i] >= 0 && Parents[i] != pelvis && Legs[Parents[i]]) Legs[i] = true;
        Legs[pelvis] = true;
        for (int b = Parents[pelvis]; b >= 0; b = Parents[b]) Legs[b] = true;
    }

    private void ReadMesh(BinaryReader r)
    {
        int count = r.ReadInt32(), corners = r.ReadInt32();
        var points = new Vector3[count];
        for (int i = 0; i < count; i++) points[i] = Point(r);
        var normals = new Vector3[count];
        for (int i = 0; i < count; i++) normals[i] = new Vector3(r.ReadSByte(), r.ReadSByte(), r.ReadSByte()).normalized;
        var uv = new Vector2[count];
        for (int i = 0; i < count; i++) uv[i] = new Vector2(r.ReadSingle(), r.ReadSingle());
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
        var triangles = new int[corners];
        for (int i = 0; i < corners; i++) triangles[i] = r.ReadInt32();
        var binds = new Matrix4x4[Heads.Length];
        for (int i = 0; i < binds.Length; i++) binds[i] = Matrix4x4.Translate(-Heads[i]);
        Mesh = new Mesh
        {
            name = $"Shin Godzilla form {Form}",
            indexFormat = count > ushort.MaxValue ? IndexFormat.UInt32 : IndexFormat.UInt16,
            vertices = points,
            normals = normals,
            uv = uv,
            boneWeights = weights,
            bindposes = binds,
            triangles = triangles
        };
        Mesh.RecalculateBounds();
        Mesh.UploadMeshData(false);
    }

    private static Texture2D Picture(BinaryReader r, string name)
    {
        int length = r.ReadInt32();
        if (length == 0) return null;
        var texture = new Texture2D(2, 2, TextureFormat.RGB24, true) { name = name, wrapMode = TextureWrapMode.Repeat, anisoLevel = 4 };
        texture.LoadImage(r.ReadBytes(length), false);
        texture.Compress(true);
        texture.Apply(true, true);
        return texture;
    }

    private void ReadSkin(BinaryReader r)
    {
        var colour = Picture(r, $"Shin form {Form} skin");
        var glow = Picture(r, $"Shin form {Form} glow");
        Skin = RiftmawArt.Material($"Shin Godzilla form {Form}", Color.white);
        Skin.mainTexture = colour;
        // Wet, raw skin on the young forms; dry, cooled crust on the last.
        Skin.SetFloat("_Smoothness", Form == 4 ? 0.16f : 0.42f);
        if (!glow) return;
        Skin.SetTexture("_EmTex", glow);
        Skin.SetFloat("_EmPower", 1f);
        Skin.SetColor("_EmColor", GlowColor);
    }

    internal static readonly Color GlowColor = new(0.55f, 0.55f, 0.55f);

    private static Source ReadSource(BinaryReader r, bool outward) =>
        new() { Bone = r.ReadInt32(), Offset = Point(r), Outward = outward ? Point(r).normalized : Vector3.forward };

    private void ReadSources(BinaryReader r)
    {
        Gills = new Source[r.ReadInt32()];
        for (int i = 0; i < Gills.Length; i++) Gills[i] = ReadSource(r, true);
        Snout = ReadSource(r, false);
        Lip = ReadSource(r, false);
    }

    private static ShinClip ReadClip(BinaryReader r, int bones)
    {
        var clip = new ShinClip { Name = Text(r), Length = r.ReadSingle(), Loops = r.ReadByte() != 0, Frames = r.ReadInt32() };
        clip.Travel = new float[clip.Frames];
        for (int i = 0; i < clip.Frames; i++) clip.Travel[i] = r.ReadSingle();
        clip.Turn = new Quaternion[bones][];
        clip.Move = new Vector3[bones][];
        for (int b = 0; b < bones; b++)
        {
            int kind = r.ReadByte();
            var keys = clip.Turn[b] = new Quaternion[(kind & 1) != 0 ? clip.Frames : 1];
            for (int i = 0; i < keys.Length; i++)
                keys[i] = new Quaternion(r.ReadInt16() / 32767f, r.ReadInt16() / 32767f, r.ReadInt16() / 32767f, r.ReadInt16() / 32767f).normalized;
            if ((kind & 2) == 0) continue;
            var path = clip.Move[b] = new Vector3[clip.Frames];
            for (int i = 0; i < path.Length; i++) path[i] = Point(r);
        }
        clip.Steps = new (float, bool)[r.ReadByte()];
        for (int i = 0; i < clip.Steps.Length; i++) clip.Steps[i] = (r.ReadSingle(), r.ReadByte() != 0);
        clip.Hits = new ShinHit[r.ReadByte()];
        for (int i = 0; i < clip.Hits.Length; i++)
            clip.Hits[i] = new ShinHit { From = r.ReadSingle(), To = r.ReadSingle(), Shape = (HitShape)r.ReadByte(), Reach = r.ReadSingle(), Size = r.ReadSingle() };
        clip.Next = r.ReadSingle();
        clip.Upper = r.ReadByte() != 0;
        clip.Blood = new ShinBleed[r.ReadByte()];
        for (int i = 0; i < clip.Blood.Length; i++)
            clip.Blood[i] = new ShinBleed { Mouth = r.ReadByte() != 0, From = r.ReadSingle(), To = r.ReadSingle(), Amount = r.ReadSingle(), Outward = r.ReadSingle(), Forward = r.ReadSingle() };
        int drips = r.ReadByte();
        for (int i = 0; i < drips; i++)
            if (r.ReadByte() != 0) clip.MouthDrip = r.ReadSingle();
            else clip.GillDrip = r.ReadSingle();
        int marks = r.ReadByte();
        for (int i = 0; i < marks; i++) clip.Marks[Text(r)] = r.ReadSingle();
        return clip;
    }

    // Builds the skeleton and skin under a parent. The scale turns the baked metres into the size he stands in game.
    internal ShinRig Create(Transform parent, float worldScale)
    {
        Transform root = RiftmawArt.Node(parent, $"Shin Visual {Form}", Vector3.zero);
        // Asleep until the rig knows its form and bones.
        root.gameObject.SetActive(false);
        root.localScale = Vector3.one * (worldScale / parent.lossyScale.y);
        var bones = new Transform[Names.Length];
        for (int i = 0; i < bones.Length; i++)
            bones[i] = RiftmawArt.Node(Parents[i] < 0 ? root : bones[Parents[i]], Names[i], Rest[i]);
        var skin = RiftmawArt.Node(root, "Shin Skin", Vector3.zero).gameObject.AddComponent<SkinnedMeshRenderer>();
        skin.sharedMesh = Mesh;
        skin.sharedMaterial = Skin;
        skin.rootBone = root;
        skin.bones = bones;
        skin.quality = SkinQuality.Bone4;
        Bounds extent = Mesh.bounds;
        extent.Expand(extent.size.magnitude * 0.6f);
        skin.localBounds = extent;
        var rig = root.gameObject.AddComponent<ShinRig>();
        rig.Form = Form;
        rig.Bones = bones;
        rig.Skin = skin;
        root.gameObject.SetActive(true);
        return rig;
    }
}
