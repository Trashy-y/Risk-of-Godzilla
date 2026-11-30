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
        new(0f, 20f, -27f), new(-9.5f, 4f, 1f), new(9.5f, 4f, 1f),
        new(-9.5f, 8.8f, -24f), new(10.5f, 12.5f, -24f),
        new(2f, 36f, -39f), new(11f, 56f, -43f), new(35f, 65f, -43f), new(49f, 49f, -44f),
        new(-9.7f, 4.7f, -34f), new(10.9f, 8.7f, -34f),
        new(-9.5f, 8.4f, -45.7f), new(10.4f, 15.0f, -46.0f),
        new(-13f, 1f, -9f), new(14f, 1f, -9f), new(0f, 7f, -8f)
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
        bones[18] = Child(bones[0], "Chest", JointPositions[18], JointPositions[0]);
        bones[1] = Child(bones[18], "Head", JointPositions[1], JointPositions[18]);
        bones[2] = Child(bones[1], "Lower Jaw", JointPositions[2], JointPositions[1]);
        bones[3] = Child(bones[0], "Tail", JointPositions[3], JointPositions[0]);
        bones[4] = Child(bones[18], "Left Shoulder", JointPositions[4], JointPositions[18]);
        bones[5] = Child(bones[18], "Right Shoulder", JointPositions[5], JointPositions[18]);
        bones[6] = Child(bones[0], "Left Hip", JointPositions[6], JointPositions[0]);
        bones[7] = Child(bones[0], "Right Hip", JointPositions[7], JointPositions[0]);
        bones[8] = Child(bones[3], "Tail Lower", JointPositions[8], JointPositions[3]);
        bones[9] = Child(bones[8], "Tail Middle", JointPositions[9], JointPositions[8]);
        bones[10] = Child(bones[9], "Tail Outer Curve", JointPositions[10], JointPositions[9]);
        bones[11] = Child(bones[10], "Tail Tip", JointPositions[11], JointPositions[10]);
        bones[12] = Child(bones[6], "Left Knee", JointPositions[12], JointPositions[6]);
        bones[13] = Child(bones[7], "Right Knee", JointPositions[13], JointPositions[7]);
        bones[14] = Child(bones[12], "Left Ankle", JointPositions[14], JointPositions[12]);
        bones[15] = Child(bones[13], "Right Ankle", JointPositions[15], JointPositions[13]);
        bones[16] = Child(bones[4], "Left Elbow", JointPositions[16], JointPositions[4]);
        bones[17] = Child(bones[5], "Right Elbow", JointPositions[17], JointPositions[5]);
        rig.Torso = bones[0];
        rig.Chest = bones[18];
        rig.Head = bones[1];
        rig.Jaw = bones[2];
        rig.Tail = new[] { bones[3], bones[8], bones[9], bones[10], bones[11] };
        rig.LeftArm = bones[4];
        rig.RightArm = bones[5];
        rig.LeftElbow = bones[16];
        rig.RightElbow = bones[17];
        rig.LeftHip = bones[6];
        rig.LeftKnee = bones[12];
        rig.LeftAnkle = bones[14];
        rig.RightHip = bones[7];
        rig.RightKnee = bones[13];
        rig.RightAnkle = bones[15];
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
        for (int i = 0; i < vertexCount; i++)
        {
            Vector3 point = new(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
            source[i] = point;
            positions[i] = GamePosition(point);
            weights[i] = Weight(point);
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
            bindposes = bindPoses,
            boneWeights = weights,
            subMeshCount = 2
        };
        bodyMesh.SetTriangles(body, 0);
        bodyMesh.SetTriangles(fins, 1);
        bodyMesh.RecalculateNormals();
        bodyMesh.uv = RiftmawSculpt.PaintCoordinates(source, positions, bodyMesh.normals, body, fins);
        bodyMesh.RecalculateBounds();

        // The game's CharacterModel manages one material per renderer.
        // Preserve the smooth normals computed across the full sculpt before splitting it.
        dorsalMesh = Object.Instantiate(bodyMesh);
        dorsalMesh.name = "Godzilla_101 dorsal plates";
        dorsalMesh.subMeshCount = 1;
        dorsalMesh.SetTriangles(fins, 0);
        bodyMesh.subMeshCount = 1;

        hide = RiftmawArt.Material("Godzilla charcoal hide", Color.white);
        hide.SetTexture("_MainTex", RiftmawSculpt.PaintTexture(false));
        dorsal = RiftmawArt.Material("Godzilla dorsal plates", Color.white, new Color(0.012f, 0.022f, 0.028f));
        dorsal.SetTexture("_MainTex", RiftmawSculpt.PaintTexture(true));
        dorsal.SetTexture("_EmTex", RiftmawSculpt.EmissionTexture());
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
        bool left = p.x < 0.3f;
        // The right heel extends further back than the left and overlaps the tail's Y range.
        float footBoundary = left ? 15f : 22f;
        float lowerLeg = (1f - Fade(-40f, -34f, p.z)) *
            Fade(0.9f, 2.7f, ax) * (1f - Fade(16.5f, 20f, ax)) *
            (1f - Fade(footBoundary, footBoundary + 3f, p.y));
        float tailBase = Fade(17f + 4f * Fade(2f, 9f, ax), 30f, p.y);
        float tail = Mathf.Max(tailBase, Fade(19f, 27f, p.x) * Fade(6f, 15f, p.y)) *
            (1f - Fade(-14f, -2f, p.z));
        tail *= 1f - lowerLeg;
        if (tail > 0.001f)
            return TailWeight(p, tail);

        float chest = Fade(-21f, -3f, p.z);
        float head = Fade(6.2f, 13.6f, p.z) * (1f - Fade(9.1f, 15f, p.y));
        if (head > 0.001f)
        {
            float mouthLine = 12.2f + Mathf.Max(0f, -p.y - 3.5f) * 0.20f;
            float jaw = (1f - Fade(mouthLine - 0.95f, mouthLine + 1.1f, p.z)) *
                (1f - Fade(-1.25f, 3.5f, p.y)) * Fade(8f, 10.5f, p.z);
            return Weights((1, head * (1f - jaw)), (2, head * jaw), (18, 1f - head));
        }

        float leg = Mathf.Max(lowerLeg, (1f - Fade(-31f, -20f, p.z)) * Fade(1.5f, 5f, ax) *
            (1f - Fade(footBoundary, footBoundary + 5f, p.y)));
        if (leg > 0.001f && p.z < -20f)
        {
            float shin = 1f - Fade(-40f, -30f, p.z);
            float foot = 1f - Fade(-46f, -41f, p.z);
            if (foot > 0f)
                return Weights((left ? 12 : 13, leg * (1f - foot)), (left ? 14 : 15, leg * foot), (0, 1f - leg));
            return Weights((left ? 6 : 7, leg * (1f - shin)), (left ? 12 : 13, leg * shin), (0, 1f - leg));
        }

        float arm = Fade(8.6f, 13.7f, ax) * Fade(-23f, -15.4f, p.z) *
            (1f - Fade(1.1f, 7.2f, p.z)) * (1f - Fade(7.0f, 12.5f, p.y));
        float elbow = 1f - Fade(-14f, -6f, p.z);
        return Weights((left ? 4 : 5, arm * (1f - elbow)), (left ? 16 : 17, arm * elbow),
            (18, (1f - arm) * chest), (0, (1f - arm) * (1f - chest)));
    }

    private static readonly int[] TailJoints = { 3, 8, 9, 10, 11 };
    private static readonly Vector3 TailTip = new(30f, 19f, -45f);

    private static BoneWeight TailWeight(Vector3 point, float strength)
    {
        float best = float.PositiveInfinity;
        int segment = 0;
        float along = 0f;
        for (int i = 0; i < TailJoints.Length; i++)
        {
            Vector3 start = JointPositions[TailJoints[i]];
            Vector3 end = i + 1 < TailJoints.Length ? JointPositions[TailJoints[i + 1]] : TailTip;
            Vector3 line = end - start;
            float t = Mathf.Clamp01(Vector3.Dot(point - start, line) / line.sqrMagnitude);
            float distance = (point - (start + t * line)).sqrMagnitude;
            if (distance >= best)
                continue;
            best = distance;
            segment = i;
            along = t;
        }

        int next = Mathf.Min(segment + 1, TailJoints.Length - 1);
        if (next == segment)
            return Weights((TailJoints[segment], strength), (0, 1f - strength), (0, 0f));
        float blend = Fade(0.18f, 0.87f, along);
        return Weights((TailJoints[segment], strength * (1f - blend)), (TailJoints[next], strength * blend), (0, 1f - strength));
    }

    private static BoneWeight Weights((int joint, float weight) a, (int joint, float weight) b,
        (int joint, float weight) c, (int joint, float weight) d = default)
    {
        if (a.weight < b.weight) (a, b) = (b, a);
        if (c.weight < d.weight) (c, d) = (d, c);
        if (a.weight < c.weight) (a, c) = (c, a);
        if (b.weight < d.weight) (b, d) = (d, b);
        if (b.weight < c.weight) (b, c) = (c, b);
        return new BoneWeight
        {
            boneIndex0 = a.joint,
            weight0 = a.weight,
            boneIndex1 = b.joint,
            weight1 = b.weight,
            boneIndex2 = c.joint,
            weight2 = c.weight,
            boneIndex3 = d.joint,
            weight3 = d.weight
        };
    }

    private static float Fade(float start, float end, float value) =>
        Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(start, end, value));
}

