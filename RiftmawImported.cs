using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

namespace Riftmaw;

internal static class RiftmawImported
{
    private const float Scale = 2.65f / 73.47f;
    private const float Floor = -51.30434f;
    private static readonly Vector3[] JointPositions =
    {
        new(0f, 7f, -22f), new(0.3f, 0.7f, 11.7f), new(0.3f, -2.4f, 13f),
        new(0f, 20f, -27f), new(-9.5f, 4f, 1.0f), new(9.5f, 4f, 1.0f),
        new(-8.1f, 9.6f, -24f), new(8.1f, 9.6f, -24f)
    };
    private static readonly Vector3 Neck = JointPositions[1];
    private static Mesh bodyMesh;
    private static Mesh dorsalMesh;
    private static Material hide;
    private static Material dorsal;

    private static Vector3 GamePosition(Vector3 p) => new Vector3(p.x - 0.30f, p.z - Floor, 8.2f - p.y) * Scale;

    internal static RiftmawRig Create(Transform parent)
    {
        Transform root = RiftmawArt.Node(parent, "Riftmaw Visual", Vector3.zero);
        root.localScale = Vector3.one * 1.22f;
        var rig = root.gameObject.AddComponent<RiftmawRig>();
        Transform[] bones = new Transform[JointPositions.Length];
        bones[0] = RiftmawArt.Node(root, "Torso", GamePosition(JointPositions[0]));
        bones[1] = Child(bones[0], "Head", JointPositions[1], JointPositions[0]);
        bones[2] = Child(bones[1], "Lower Jaw", JointPositions[2], JointPositions[1]);
        bones[3] = Child(bones[0], "Tail", JointPositions[3], JointPositions[0]);
        bones[4] = Child(bones[0], "Left Shoulder", JointPositions[4], JointPositions[0]);
        bones[5] = Child(bones[0], "Right Shoulder", JointPositions[5], JointPositions[0]);
        bones[6] = Child(bones[0], "Left Hip", JointPositions[6], JointPositions[0]);
        bones[7] = Child(bones[0], "Right Hip", JointPositions[7], JointPositions[0]);
        rig.Torso = bones[0];
        rig.Head = bones[1];
        rig.Jaw = bones[2];
        rig.Tail = bones[3];
        rig.LeftArm = bones[4];
        rig.RightArm = bones[5];
        rig.LeftLeg = bones[6];
        rig.RightLeg = bones[7];
        rig.TorsoRestPosition = bones[0].localPosition;
        rig.Mouth = Child(rig.Head, "Mouth", new Vector3(0.2f, -13f, 14.4f), Neck);

        if (!bodyMesh)
            BuildAssets(bones, root);

        CreateRenderer(root, bones, "Godzilla Hide", bodyMesh, hide);
        rig.DorsalRenderer = CreateRenderer(root, bones, "Godzilla Dorsal Plates", dorsalMesh, dorsal);
        rig.Beam = RiftmawArt.Line(root, "Atomic Beam", new Color(0.15f, 0.65f, 1f), 0.75f);
        rig.BeamCore = RiftmawArt.Line(root, "Atomic Beam Core", new Color(0.74f, 0.92f, 1f), 0.27f);
        return rig;
    }

    private static SkinnedMeshRenderer CreateRenderer(Transform root, Transform[] bones, string name, Mesh mesh, Material material)
    {
        var renderer = RiftmawArt.Node(root, name, Vector3.zero).gameObject.AddComponent<SkinnedMeshRenderer>();
        renderer.sharedMesh = mesh;
        renderer.sharedMaterial = material;
        renderer.rootBone = root;
        renderer.bones = bones;
        renderer.quality = SkinQuality.Bone4;
        renderer.localBounds = new Bounds(new Vector3(0f, 1.4f, -0.4f), new Vector3(5.8f, 3.9f, 5.6f));
        return renderer;
    }

    private static Transform Child(Transform parent, string name, Vector3 point, Vector3 pivot) =>
        RiftmawArt.Node(parent, name, GamePosition(point) - GamePosition(pivot));

    private static void BuildAssets(Transform[] bones, Transform root)
    {
        using var stream = typeof(RiftmawImported).Assembly.GetManifestResourceStream("Riftmaw.Godzilla101.rfm")
            ?? throw new InvalidDataException("The imported Godzilla mesh resource is missing.");
        using var reader = new BinaryReader(stream);
        if (reader.ReadUInt32() != 0x314D4652)
            throw new InvalidDataException("The imported Godzilla mesh header is invalid.");

        int vertexCount = reader.ReadInt32();
        int indexCount = reader.ReadInt32();
        if (vertexCount <= 0 || indexCount <= 0 || indexCount % 3 != 0 ||
            stream.Length != 12L + vertexCount * 12L + indexCount * 4L)
            throw new InvalidDataException("The imported Godzilla mesh tables are invalid.");

        var source = new Vector3[vertexCount];
        var positions = new Vector3[vertexCount];
        var weights = new BoneWeight[vertexCount];
        var uv = new Vector2[vertexCount];
        for (int i = 0; i < vertexCount; i++)
        {
            Vector3 point = new(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
            source[i] = point;
            positions[i] = GamePosition(point);
            weights[i] = Weight(point);
            float sideAngle = Mathf.Atan2(point.x, 8f - point.y) / (2f * Mathf.PI) + 0.5f;
            uv[i] = new Vector2(sideAngle * 2f, (point.z - Floor) / 65f);
        }

        var body = new List<int>(indexCount);
        var fins = new List<int>();
        for (int i = 0; i < indexCount; i += 3)
        {
            int a = reader.ReadInt32(), b = reader.ReadInt32(), c = reader.ReadInt32();
            Vector3 point = (source[a] + source[b] + source[c]) / 3f;
            var triangleGroup = IsDorsal(point) ? fins : body;
            triangleGroup.Add(a);
            triangleGroup.Add(b);
            triangleGroup.Add(c);
        }

        var bindPoses = new Matrix4x4[bones.Length];
        for (int i = 0; i < bones.Length; i++)
            bindPoses[i] = bones[i].worldToLocalMatrix * root.localToWorldMatrix;

        bodyMesh = new Mesh
        {
            name = "Godzilla_101 by venota, rigged for Riftmaw",
            indexFormat = IndexFormat.UInt32,
            vertices = positions,
            uv = uv,
            bindposes = bindPoses,
            boneWeights = weights,
            subMeshCount = 2
        };
        bodyMesh.SetTriangles(body, 0);
        bodyMesh.SetTriangles(fins, 1);
        bodyMesh.RecalculateNormals();
        bodyMesh.RecalculateTangents();
        bodyMesh.RecalculateBounds();

        // The game's CharacterModel manages one material per renderer.
        // Preserve the smooth normals computed across the full sculpt before splitting it.
        dorsalMesh = Object.Instantiate(bodyMesh);
        dorsalMesh.name = "Godzilla_101 dorsal plates";
        dorsalMesh.subMeshCount = 1;
        dorsalMesh.SetTriangles(fins, 0);
        bodyMesh.subMeshCount = 1;

        var surface = RiftmawSculpt.Surface("Imported Godzilla slate hide", 54, 0.30f, false);
        hide = RiftmawArt.Material("Godzilla charcoal hide", new Color(0.36f, 0.38f, 0.35f));
        dorsal = RiftmawArt.Material("Godzilla dorsal plates", new Color(0.36f, 0.38f, 0.37f),
            new Color(0.027f, 0.12f, 0.18f));
        RiftmawArt.ApplySurface(hide, surface, 0.37f);
        RiftmawArt.ApplySurface(dorsal, surface, 0.33f);
    }

    private static bool IsDorsal(Vector3 p)
    {
        float neckAndBack = 12f + 0.44f * (16f - p.z);
        if (p.z > -27f && p.y > neckAndBack && Mathf.Abs(p.x) < 9.2f)
            return true;
        if (p.y < 29f || p.z < -44f)
            return false;
        return p.z > -33f - Mathf.Clamp(p.y - 32f, 0f, 15f) * 0.64f;
    }

    private static BoneWeight Weight(Vector3 p)
    {
        float ax = Mathf.Abs(p.x - 0.3f);
        float tail = Fade(17f, 28f, p.y) * (1f - Fade(-15f, -3f, p.z));
        if (tail > 0.001f)
            return Pair(3, tail);

        float head = Fade(6.2f, 13.6f, p.z) * (1f - Fade(9.1f, 15f, p.y));
        if (head > 0.001f)
        {
            float mouthLine = 12.2f + Mathf.Max(0f, -p.y - 3.5f) * 0.20f;
            float jaw = (1f - Fade(mouthLine - 0.95f, mouthLine + 1.1f, p.z)) *
                (1f - Fade(-1.25f, 3.5f, p.y)) * Fade(8f, 10.5f, p.z);
            return Weights((1, head * (1f - jaw)), (2, head * jaw), (0, 1f - head));
        }

        float leg = (1f - Fade(-29.5f, -19.5f, p.z)) * Fade(2f, 5f, ax) * (1f - Fade(18.7f, 24f, p.y));
        if (leg > 0.001f)
            return Pair(p.x < 0.3f ? 6 : 7, leg);

        float arm = Fade(8.6f, 13.7f, ax) * Fade(-23f, -15.4f, p.z) *
            (1f - Fade(1.1f, 7.2f, p.z)) * (1f - Fade(7.0f, 12.5f, p.y));
        return Pair(p.x < 0.3f ? 4 : 5, arm);
    }

    private static BoneWeight Weights((int joint, float weight) a, (int joint, float weight) b,
        (int joint, float weight) c)
    {
        if (a.weight < b.weight) (a, b) = (b, a);
        if (b.weight < c.weight) (b, c) = (c, b);
        if (a.weight < b.weight) (a, b) = (b, a);
        return new BoneWeight
        {
            boneIndex0 = a.joint,
            weight0 = a.weight,
            boneIndex1 = b.joint,
            weight1 = b.weight,
            boneIndex2 = c.joint,
            weight2 = c.weight
        };
    }

    private static BoneWeight Pair(int joint, float weight) => new()
    {
        boneIndex0 = weight > 0.5f ? joint : 0,
        weight0 = Mathf.Max(weight, 1f - weight),
        boneIndex1 = weight > 0.5f ? 0 : joint,
        weight1 = Mathf.Min(weight, 1f - weight)
    };

    private static float Fade(float start, float end, float value) =>
        Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(start, end, value));
}

