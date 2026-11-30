using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

namespace Riftmaw;

internal static class RiftmawModel
{
    private const float Scale = 2.65f / 73.47f;
    private const string ResourceName = "Riftmaw.Model.rfm";
    private static readonly string[] JointNames =
    {
        "Torso", "Head", "Lower Jaw", "Tail", "Left Shoulder", "Right Shoulder", "Left Hip", "Right Hip",
        "Tail Lower", "Tail Middle", "Tail Outer Curve", "Tail Tip", "Left Knee", "Right Knee",
        "Left Ankle", "Right Ankle", "Left Elbow", "Right Elbow", "Chest",
        "Tail Lower Bend", "Tail Middle Bend", "Tail Outer Bend", "Tail Return", "Tail Return Bend", "Tail End"
    };
    private static Vector3[] jointPositions;
    private static int[] jointParents;
    private static Mesh bodyMesh, dorsalMesh;
    private static Material hide, dorsal;
    private static float floor;

    private static Vector3 GamePosition(Vector3 point) => new Vector3(point.x - 0.3f, point.z - floor, 8.2f - point.y) * Scale;

    internal static RiftmawRig Create(Transform parent)
    {
        Transform root = RiftmawArt.Node(parent, "Riftmaw Visual", Vector3.zero);
        root.localScale = Vector3.one * 1.22f;
        var rig = root.gameObject.AddComponent<RiftmawRig>();
        if (jointPositions == null)
            ReadSkeleton();
        var bones = new Transform[jointPositions.Length];

        Transform CreateBone(int index)
        {
            if (bones[index])
                return bones[index];
            Vector3 position = GamePosition(jointPositions[index]);
            int parentIndex = jointParents[index];
            if (parentIndex < 0)
                return bones[index] = RiftmawArt.Node(root, JointNames[index], position);

            Transform jointParent = CreateBone(parentIndex);
            return bones[index] = RiftmawArt.Node(jointParent, JointNames[index],
                position - GamePosition(jointPositions[parentIndex]));
        }

        for (int i = 0; i < bones.Length; i++)
            CreateBone(i);
        rig.Torso = bones[0];
        rig.Chest = bones[18];
        rig.Head = bones[1];
        rig.Jaw = bones[2];
        rig.Tail = new[] { bones[3], bones[8], bones[19], bones[9], bones[20], bones[10], bones[21],
            bones[11], bones[22], bones[23], bones[24] };
        rig.TailTipOffset = GamePosition(new Vector3(29.8f, 28.8f, -45.3f)) - GamePosition(jointPositions[24]);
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
        rig.Mouth = Child(rig.Head, "Mouth", new Vector3(0.3f, -13.6f, 14.35f), jointPositions[1]);

        if (!bodyMesh)
            BuildAssets(bones, root);

        CreateRenderer(root, bones, "Godzilla Hide", bodyMesh, hide);
        rig.DorsalRenderer = CreateRenderer(root, bones, "Godzilla Dorsal Plates", dorsalMesh, dorsal);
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
        Bounds extent = mesh.bounds;
        extent.Encapsulate(new Bounds(new Vector3(0f, 1.35f, -1.25f), new Vector3(10.8f, 4.4f, 10.8f)));
        renderer.localBounds = extent;
        return renderer;
    }

    private static Transform Child(Transform parent, string name, Vector3 point, Vector3 pivot) =>
        RiftmawArt.Node(parent, name, GamePosition(point) - GamePosition(pivot));

    private static BinaryReader OpenModel()
    {
        return new BinaryReader(typeof(RiftmawModel).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidDataException("The Riftmaw model resource is missing."));
    }

    private static (int jointCount, int vertexCount, int hideIndices, int plateIndices, float floor) ReadHeader(BinaryReader reader)
    {
        if (reader.ReadUInt32() != 0x324D4652)
            throw new InvalidDataException("The Riftmaw model header is invalid.");
        int joints = reader.ReadInt32(), vertices = reader.ReadInt32();
        int hide = reader.ReadInt32(), plates = reader.ReadInt32();
        float ground = reader.ReadSingle();
        if (joints != JointNames.Length || vertices <= 0 || hide <= 0 || plates <= 0 ||
            hide % 3 != 0 || plates % 3 != 0 ||
            reader.BaseStream.Length != 24L + joints * 16L + vertices * 24L + (hide + (long)plates) * 4L)
            throw new InvalidDataException("The Riftmaw model tables are invalid.");
        return (joints, vertices, hide, plates, ground);
    }

    private static Vector3 Vector(BinaryReader reader) => new(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());

    private static void ReadSkeleton()
    {
        using var reader = OpenModel();
        var header = ReadHeader(reader);
        var positions = new Vector3[header.jointCount];
        var parents = new int[header.jointCount];
        for (int i = 0; i < positions.Length; i++)
        {
            positions[i] = Vector(reader);
            parents[i] = reader.ReadInt32();
        }
        floor = header.floor;
        jointPositions = positions;
        jointParents = parents;
    }

    private static void BuildAssets(Transform[] bones, Transform root)
    {
        using var reader = OpenModel();
        var header = ReadHeader(reader);
        reader.BaseStream.Seek(header.jointCount * 16L, SeekOrigin.Current);

        var source = new Vector3[header.vertexCount];
        var positions = new Vector3[header.vertexCount];
        var weights = new BoneWeight[header.vertexCount];
        var pigments = new byte[header.vertexCount];
        for (int i = 0; i < positions.Length; i++)
        {
            source[i] = Vector(reader);
            positions[i] = GamePosition(source[i]);
            weights[i] = new BoneWeight
            {
                boneIndex0 = reader.ReadByte(),
                boneIndex1 = reader.ReadByte(),
                boneIndex2 = reader.ReadByte(),
                boneIndex3 = reader.ReadByte(),
                weight0 = reader.ReadByte() / 255f,
                weight1 = reader.ReadByte() / 255f,
                weight2 = reader.ReadByte() / 255f,
                weight3 = reader.ReadByte() / 255f
            };
            pigments[i] = reader.ReadByte();
            reader.BaseStream.Seek(3, SeekOrigin.Current);
        }

        var body = ReadIndices(header.hideIndices);
        var fins = ReadIndices(header.plateIndices);
        var bindPoses = new Matrix4x4[bones.Length];
        for (int i = 0; i < bones.Length; i++)
            bindPoses[i] = bones[i].worldToLocalMatrix * root.localToWorldMatrix;

        bodyMesh = new Mesh
        {
            name = "Godzilla_101 by venota",
            indexFormat = positions.Length > ushort.MaxValue ? IndexFormat.UInt32 : IndexFormat.UInt16,
            vertices = positions,
            bindposes = bindPoses,
            boneWeights = weights,
            subMeshCount = 2
        };
        bodyMesh.SetTriangles(body, 0);
        bodyMesh.SetTriangles(fins, 1);
        bodyMesh.RecalculateNormals();
        bodyMesh.uv = RiftmawSculpt.PaintCoordinates(source, positions, bodyMesh.normals, body, fins, pigments);
        bodyMesh.RecalculateBounds();

        // CharacterModel manages one material per renderer.
        dorsalMesh = Object.Instantiate(bodyMesh);
        dorsalMesh.name = "Riftmaw dorsal plates";
        dorsalMesh.subMeshCount = 1;
        dorsalMesh.SetTriangles(fins, 0);
        bodyMesh.subMeshCount = 1;

        hide = RiftmawArt.Material("Riftmaw charcoal hide", Color.white);
        hide.SetTexture("_MainTex", RiftmawSculpt.PaintTexture(false));
        hide.SetFloat("_Smoothness", 0.08f);
        dorsal = RiftmawArt.Material("Riftmaw dorsal plates", Color.white, new Color(0.012f, 0.022f, 0.028f));
        dorsal.SetTexture("_MainTex", RiftmawSculpt.PaintTexture(true));
        dorsal.SetTexture("_EmTex", RiftmawSculpt.EmissionTexture());
        dorsal.SetFloat("_Smoothness", 0.17f);

        List<int> ReadIndices(int count)
        {
            var indices = new List<int>(count);
            for (int i = 0; i < count; i++)
                indices.Add(reader.ReadInt32());
            return indices;
        }
    }
}
