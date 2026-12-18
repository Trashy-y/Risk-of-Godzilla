using System.Collections.Generic;
using System.IO;
using RoR2;
using UnityEngine;
using UnityEngine.Rendering;

namespace Riftmaw;

internal enum GodzillaSkin { Original, KingOfTheMonsters, Evolved }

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
    private static Mesh bodyMesh, faceMesh, evolvedBody;
    private static Mesh[] dorsalMeshes, dorsalMeshes2019, evolvedPlates;
    private static Material hide, faceMaterial, dorsal;
    private static Material hide2019, face2019, dorsal2019;
    private static Material evolvedHide, evolvedFace, evolvedDorsal;
    // Valleys between rows of spines, measured along the curled bind-pose ridge.
    private static readonly float[] PlateCuts =
    {
        8, 12, 17, 22, 26, 32, 36, 43, 49, 55, 60, 66, 71, 74, 77, 80, 82, 86, 91, 96, 101, 105, 113, 120, 129, 133, 136, 139
    };
    private static int DorsalBands => PlateCuts.Length + 1;
    internal static readonly int[] FirstLift = new int[DorsalBands];

    private static int PlateRow(Vector3 p)
    {
        float tail = 32f - 28f * Mathf.Atan2(p.x - 28f, p.y - 40f);
        float back = 78f + 0.84f * (p.z + 30f) - 0.545f * (p.y - 40f);
        float distance = Mathf.Lerp(back, tail, Mathf.InverseLerp(44f, 53f, Mathf.Max(p.y, p.x + 10f)));
        int row = 0;
        while (row < PlateCuts.Length && distance >= PlateCuts[row]) row++;
        return row;
    }
    private static float floor;

    private static Vector3 GamePosition(Vector3 point) => new Vector3(point.x - 0.3f, point.z - floor, 8.2f - point.y) * Scale;

    internal static GodzillaSkin SkinFor(Renderer plate)
    {
        // Check the fin material too: on the character select model the plate mesh alone reads as 2014.
        var mesh = ((SkinnedMeshRenderer)plate).sharedMesh;
        if (mesh == evolvedPlates[0] || plate.sharedMaterial == evolvedDorsal)
            return GodzillaSkin.Evolved;
        return mesh == dorsalMeshes2019[0] || plate.sharedMaterial == dorsal2019 ? GodzillaSkin.KingOfTheMonsters : GodzillaSkin.Original;
    }

    internal static Material SkinMaterial(Material material, GodzillaSkin skin)
    {
        return skin switch
        {
            GodzillaSkin.KingOfTheMonsters => material == dorsal ? dorsal2019 : material == faceMaterial ? face2019 : hide2019,
            GodzillaSkin.Evolved => material == dorsal ? evolvedDorsal : material == faceMaterial ? evolvedFace : evolvedHide,
            _ => material
        };
    }

    internal static SkinDefParams.MeshReplacement[] SkinMeshes(RiftmawRig rig, GodzillaSkin skin)
    {
        Mesh[] meshes = skin switch
        {
            GodzillaSkin.KingOfTheMonsters => dorsalMeshes2019,
            GodzillaSkin.Evolved => evolvedPlates,
            _ => dorsalMeshes
        };
        var replacements = new SkinDefParams.MeshReplacement[DorsalBands + 1];
        for (int i = 0; i < DorsalBands; i++)
            replacements[i] = new SkinDefParams.MeshReplacement { renderer = rig.DorsalRenderers[i], mesh = meshes[i] };
        replacements[DorsalBands] = new SkinDefParams.MeshReplacement
        {
            renderer = rig.HideRenderer,
            mesh = skin == GodzillaSkin.Evolved ? evolvedBody : bodyMesh
        };
        return replacements;
    }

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

        rig.HideRenderer = CreateRenderer(root, bones, "Godzilla Hide", bodyMesh, hide);
        rig.FaceRenderer = CreateRenderer(root, bones, "Godzilla Face", faceMesh, faceMaterial);
        rig.DorsalRenderers = new Renderer[DorsalBands];
        for (int i = 0; i < DorsalBands; i++)
            rig.DorsalRenderers[i] = CreateRenderer(root, bones, $"Godzilla Dorsal Plates {i + 1}", dorsalMeshes[i], dorsal);
        rig.PoseJaw(RiftmawRig.ClosedJaw, 1f);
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

    // Spread the hinge across the thick knee. Preserve the total leg
    // influence at the belly and ankle, and leave unrelated vertices untouched.
    private static void SoftenKnees(Vector3[] source, BoneWeight[] weights)
    {
        var indices = new int[4];
        var values = new float[4];
        for (int i = 0; i < source.Length; i++)
        {
            float z = source[i].z;
            if (z <= -43f || z >= -27f) continue;
            var w = weights[i];
            int thigh = source[i].x < 0.3f ? 6 : 7;
            int shin = thigh + 6;
            indices[0] = w.boneIndex0; indices[1] = w.boneIndex1;
            indices[2] = w.boneIndex2; indices[3] = w.boneIndex3;
            values[0] = w.weight0; values[1] = w.weight1;
            values[2] = w.weight2; values[3] = w.weight3;
            int upper = -1, lower = -1, free = -1;
            for (int j = 0; j < 4; j++)
            {
                if (values[j] == 0f) free = j;
                else if (indices[j] == thigh) upper = j;
                else if (indices[j] == shin) lower = j;
            }
            if (upper < 0 && lower < 0) continue;
            if (upper < 0) upper = free;
            if (lower < 0) lower = free;
            if (upper < 0 || lower < 0) continue;
            float total = values[upper] + values[lower];
            float bend = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-27f, -43f, z));
            indices[upper] = thigh; indices[lower] = shin;
            values[upper] = total * (1f - bend);
            values[lower] = total * bend;
            System.Array.Sort(values, indices);
            weights[i] = new BoneWeight
            {
                boneIndex0 = indices[3], boneIndex1 = indices[2],
                boneIndex2 = indices[1], boneIndex3 = indices[0],
                weight0 = values[3], weight1 = values[2], weight2 = values[1], weight3 = values[0]
            };
        }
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

        SoftenKnees(source, weights);
        var body = ReadIndices(header.hideIndices);
        var fins = ReadIndices(header.plateIndices);
        // The sculpt stores the short spines from the nape to the crown in
        // the hide. Follow the narrow, offset ridge above the skull. Move whole
        // triangles before computing seams so skinning and normals stay shared.
        int kept = 0;
        for (int i = 0; i < body.Count; i += 3)
        {
            int a = body[i], b = body[i + 1], c = body[i + 2];
            Vector3 p = (source[a] + source[b] + source[c]) / 3f;
            bool ridge = p.y > -3.45f && p.y < 13.6f && p.z > NeckRoot(p.y)
                && Mathf.Abs(p.x - Mathf.Max(0f, 0.64f - 0.115f * p.y)) < Mathf.Min(1.45f, 0.8f + 0.08f * p.y);
            if (ridge || CrownTip(source[a]) || CrownTip(source[b]) || CrownTip(source[c]))
            {
                fins.Add(a);
                fins.Add(b);
                fins.Add(c);
                continue;
            }
            body[kept++] = a;
            body[kept++] = b;
            body[kept++] = c;
        }
        body.RemoveRange(kept, body.Count - kept);
        static bool CrownTip(Vector3 p) => p.y > -3.5f && p.y < -2.6f && p.z > 22f;
        static float NeckRoot(float y) => Mathf.Max(15.65f, 20.12f - (y < 0f ? 0.48f : 0.64f) * y);

        var bindPoses = new Matrix4x4[bones.Length];
        for (int i = 0; i < bones.Length; i++)
            bindPoses[i] = bones[i].worldToLocalMatrix * root.localToWorldMatrix;

        var crestPaint = new Vector2[positions.Length];
        var rows = new int[positions.Length];
        var weldedToHide = new bool[positions.Length];
        foreach (int vertex in body)
            weldedToHide[vertex] = true;
        // Raise the existing points before computing normals and skin variants.
        // Keep the original sculpt coordinates for paint, joint weights and seams.
        for (int i = 0; i < positions.Length; i++)
        {
            Vector3 p = source[i];
            if (weldedToHide[i] || p.y < 29f || p.y > 49f || p.z < -38f || p.z > -14f)
                continue;

            // Project onto the diagonal where the back turns into the tail.
            float along = 0.545f * (p.y - 40f) - 0.839f * (p.z + 30f);
            float height = 0.839f * (p.y - 40f) + 0.545f * (p.z + 30f);
            float midline = 0.9f + 0.2f * Mathf.Max(0f, p.y - 40f);
            float taper = Smooth(-3.8f, 3f, height) * (1f - Smooth(0.35f, 2.8f, Mathf.Abs(p.x - midline)));
            // Follow individual peaks, leaving the notches between plates intact.
            float lift = Peak(along, -10.6f, 2.9f) * 2.7f + Peak(along, -5f, 2.9f) * 3.6f
                + Peak(along, -1.4f, 2f) * 2.5f + Peak(along, 2.35f, 2.1f) * 2.2f
                + Peak(along, 6f, 1.7f) * 1.45f + Peak(along, 7.6f, 1.4f) * 0.85f;
            positions[i] += new Vector3(0f, 0.545f, -0.839f) * (lift * taper * Scale);
        }
        static float Peak(float along, float center, float radius) =>
            1f - Smooth(0f, radius, Mathf.Abs(along - center));

        Vector3[] normals = ConnectedNormals(positions);
        Vector2[] paint = RiftmawSculpt.PaintCoordinates(source, positions, normals, body, fins, pigments);
        var hideIndices = new List<int>(body.Count);
        var faceIndices = new List<int>();
        for (int i = 0; i < body.Count; i += 3)
        {
            int a = body[i], b = body[i + 1], c = body[i + 2];
            var part = RiftmawSculpt.IsFace(source[a]) || RiftmawSculpt.IsFace(source[b]) || RiftmawSculpt.IsFace(source[c])
                ? faceIndices : hideIndices;
            part.Add(a);
            part.Add(b);
            part.Add(c);
        }
        Texture2D facialPaint = RiftmawSculpt.FaceTexture(faceIndices, source, normals, paint, out Vector2[] faceUv);
        RiftmawSculpt.AddScaleRelief(source, normals);
        bodyMesh = BuildPart("Godzilla_101 by venota", hideIndices);
        faceMesh = BuildPart("Godzilla 2014 facial detail", faceIndices, faceUv);

        var bands = new List<int>[DorsalBands];
        var paintedCrest = new bool[positions.Length];
        for (int i = 0; i < bands.Length; i++)
            bands[i] = new List<int>();
        for (int i = 0; i < fins.Count; i += 3)
        {
            int a = fins[i], b = fins[i + 1], c = fins[i + 2];
            int band = PlateRow((source[a] + source[b] + source[c]) / 3f);
            bands[band].Add(a);
            bands[band].Add(b);
            bands[band].Add(c);
            PaintCrest(a);
            PaintCrest(b);
            PaintCrest(c);
        }
        dorsalMeshes = new Mesh[DorsalBands];
        dorsalMeshes2019 = new Mesh[DorsalBands];
        evolvedPlates = new Mesh[DorsalBands];
        var largePlates = (Vector3[])positions.Clone();
        var evolvedPositions = (Vector3[])positions.Clone();
        for (int i = 0; i < largePlates.Length; i++)
        {
            Vector3 point = source[i];
            // Keep the extremities on their original joints as the abdomen narrows.
            float waist = Smooth(-34f, -20f, point.z) * (1f - Smooth(-15f, 0f, point.z));
            float trunk = 1f - Smooth(20f, 32f, point.y);
            float arm = weights[i].boneIndex0 is 4 or 5 or 16 or 17 ? weights[i].weight0 : 0f;
            float pinch = waist * trunk * (1f - arm);
            evolvedPositions[i].x *= 1f - 0.20f * pinch;
            evolvedPositions[i].z -= 0.065f * pinch * Smooth(-1f, 13f, -point.y);
            if (!paintedCrest[i] || weldedToHide[i])
                continue;

            float crest = Smooth(0.11f, 0.92f, crestPaint[i].x);
            float shoulder = Smooth(-30f, -15f, point.z) * Smooth(10f, 19f, point.y) * (1f - Smooth(17f, 25f, point.z));
            // Larger rear-facing lobes interrupt the major plates' outline between shoulder and tail.
            float lobe = Smooth(-0.52f, 0.92f, Mathf.Cos((point.z + 0.48f * point.y) * 1.02f));
            largePlates[i] += new Vector3((point.x - 0.30f) * 0.13f * shoulder,
                1.05f + shoulder * (1.7f + 2.0f * lobe), -0.45f - shoulder * (2.0f + 2.65f * lobe)) * (crest * Scale);

            float tip = Smooth(0.40f, 0.97f, crestPaint[i].x);
            float rake = 0.8f + 2.7f * shoulder;
            evolvedPositions[i] += new Vector3(point.x * 0.15f * shoulder,
                1.8f + shoulder * (3.6f + 1.5f * lobe), -rake - 1.9f * shoulder * lobe) * (tip * Scale);

            // The small plates at the hip project diagonally out of the sculpt.
            // Height above the spine alone loses their tips where the tail bends.
            // Blend the shared paint and glow here, after skin-specific shaping.
            if (point.y > 32f && point.y < 48f)
            {
                float ridge = point.y + 0.65f * (point.z + 30f);
                float center = 0.8f + 0.22f * Mathf.Max(0f, point.y - 40f);
                float coverage = Smooth(35f, 40f, ridge) * (1f - Smooth(1.7f, 4f, Mathf.Abs(point.x - center)))
                    * Smooth(32f, 38f, point.y) * (1f - Smooth(45f, 48f, point.y));
                crestPaint[i].x = Mathf.Max(crestPaint[i].x, coverage);
            }
        }
        // Keep the original height mask for shaping and lifting the plates.
        // Color follows the fin surface, including low tips and side lobes.
        // Fade only across the first two edges next to the hide, before the
        // mesh is split into charge rows so shared edges have identical UVs.
        var nearHide = new bool[positions.Length];
        for (int i = 0; i < fins.Count; i += 3)
        {
            int a = fins[i], b = fins[i + 1], c = fins[i + 2];
            if (weldedToHide[a] || weldedToHide[b] || weldedToHide[c])
                nearHide[a] = nearHide[b] = nearHide[c] = true;
        }
        var finColor = new Vector2[positions.Length];
        for (int i = 0; i < positions.Length; i++)
        {
            if (!paintedCrest[i]) continue;
            float coverage = weldedToHide[i] ? 0.18f : nearHide[i] ? 0.46f : 0.72f;
            // The tiny crown fins can be only one triangle across. Their
            // boundary vertices still need color, even where lift is pinned.
            if (source[i].y < 13.6f && source[i].z > 14f)
                coverage = Mathf.Max(coverage, 0.52f + 0.4f * Smooth(-0.2f, 1.2f, source[i].z - NeckRoot(source[i].y)));
            finColor[i] = new Vector2(Mathf.Lerp(coverage, 1f, crestPaint[i].x), crestPaint[i].y);
        }
        Vector3[] largePlateNormals = ConnectedNormals(largePlates);
        Vector3[] evolvedNormals = ConnectedNormals(evolvedPositions);
        RiftmawSculpt.AddScaleRelief(source, evolvedNormals);
        evolvedBody = BuildPart("Godzilla Evolved hide", hideIndices, partGeometry: evolvedPositions, partLighting: evolvedNormals);
        for (int i = 0; i < bands.Length; i++)
        {
            dorsalMeshes[i] = BuildPart($"Godzilla dorsal plates {i + 1}", bands[i], row: i, vertexUv: finColor);
            dorsalMeshes2019[i] = BuildPart($"Godzilla 2019 dorsal plates {i + 1}", bands[i], row: i, vertexUv: finColor,
                partGeometry: largePlates, partLighting: largePlateNormals);
            evolvedPlates[i] = BuildPart($"Godzilla Evolved dorsal spines {i + 1}", bands[i], row: i, vertexUv: finColor,
                partGeometry: evolvedPositions, partLighting: evolvedNormals);
        }

        hide = RiftmawArt.Material("Riftmaw charcoal hide", Color.white);
        hide.SetTexture("_MainTex", RiftmawSculpt.PaintTexture(false));
        hide.SetFloat("_Smoothness", 0.08f);
        faceMaterial = RiftmawArt.Material("Godzilla 2014 facial details", Color.white);
        faceMaterial.SetTexture("_MainTex", facialPaint);
        faceMaterial.SetFloat("_Smoothness", 0.13f);
        dorsal = RiftmawArt.Material("Riftmaw dorsal plates", Color.white, new Color(0.012f, 0.022f, 0.028f));
        dorsal.SetTexture("_MainTex", RiftmawSculpt.PaintTexture(true));
        dorsal.SetTexture("_EmTex", RiftmawSculpt.EmissionTexture());
        dorsal.SetFloat("_Smoothness", 0.12f);
        hide2019 = new Material(hide) { name = "Godzilla 2019 slate hide", color = new Color(0.76f, 0.84f, 0.89f) };
        hide2019.SetFloat("_Smoothness", 0.12f);
        face2019 = new Material(faceMaterial) { name = "Godzilla 2019 face", color = hide2019.color };
        dorsal2019 = new Material(dorsal) { name = "Godzilla 2019 dorsal fins", color = new Color(0.69f, 0.81f, 0.94f) };
        dorsal2019.SetFloat("_Smoothness", 0.19f);
        evolvedHide = new Material(hide) { name = "Godzilla Evolved charcoal hide", color = new Color(0.83f, 0.74f, 0.79f) };
        evolvedFace = new Material(faceMaterial) { name = "Godzilla Evolved face", color = evolvedHide.color };
        evolvedDorsal = new Material(dorsal) { name = "Godzilla Evolved pink dorsal spines" };
        evolvedDorsal.SetTexture("_MainTex", RiftmawSculpt.EvolvedDorsalTexture());
        evolvedDorsal.SetTexture("_EmTex", RiftmawSculpt.EvolvedEmissionTexture());
        evolvedDorsal.SetFloat("_Smoothness", 0.27f);

        Vector3[] ConnectedNormals(Vector3[] points)
        {
            var connectedMesh = new Mesh { indexFormat = IndexFormat.UInt32, vertices = points, subMeshCount = 2 };
            connectedMesh.SetTriangles(body, 0);
            connectedMesh.SetTriangles(fins, 1);
            connectedMesh.RecalculateNormals();
            Vector3[] result = connectedMesh.normals;
            Object.Destroy(connectedMesh);
            return result;
        }

        int Band(int vertex) => weights[vertex].boneIndex0 switch
        {
            11 or 22 or 23 or 24 => 0,
            10 or 21 => 1,
            20 => 2,
            9 or 19 => 3,
            8 => 4,
            3 => 5,
            _ => source[vertex].z < -8f ? 6 : source[vertex].z < 7f ? 7 : 8
        };

        void PaintCrest(int vertex)
        {
            if (paintedCrest[vertex])
                return;
            paintedCrest[vertex] = true;
            rows[vertex] = PlateRow(source[vertex]);
            Vector3 p = source[vertex];
            int bone = weights[vertex].boneIndex0;
            int band = Band(vertex);
            float crest;
            if (band >= 6 || bone == 3 && p.z > -25f)
            {
                float depth = p.y - (12f + 0.44f * (16f - p.z));
                float center = Mathf.Abs(p.x - 0.3f);
                crest = Smooth(1.6f, 6.9f, depth) * (1f - Smooth(3.8f, 7f, center));
            }
            else
            {
                BoneWeight w = weights[vertex];
                float spine = jointPositions[w.boneIndex0].z * w.weight0 + jointPositions[w.boneIndex1].z * w.weight1
                    + jointPositions[w.boneIndex2].z * w.weight2 + jointPositions[w.boneIndex3].z * w.weight3;
                float height = p.z - spine;
                crest = band >= 4 ? Smooth(4.2f, 12.5f, height) : Smooth(1.5f, 4.2f, height);
            }
            crestPaint[vertex] = new Vector2(crest, paint[vertex].y);
        }

        static float Smooth(float start, float end, float value) =>
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(start, end, value));

        Mesh BuildPart(string name, List<int> triangles, Vector2[] uniqueUv = null, Vector2[] vertexUv = null,
            Vector3[] partGeometry = null, Vector3[] partLighting = null, int row = -1)
        {
            var indices = new int[triangles.Count];
            var partPositions = new List<Vector3>();
            var partNormals = new List<Vector3>();
            var partUv = new List<Vector2>();
            var partWeights = new List<BoneWeight>();
            var remap = new Dictionary<int, int>();
            var closedLip = uniqueUv != null ? new Vector3[triangles.Count] : null;
            for (int i = 0; i < triangles.Count; i++)
            {
                int original = triangles[i];
                if (uniqueUv == null && remap.TryGetValue(original, out int mapped))
                {
                    indices[i] = mapped;
                    continue;
                }
                int next = partPositions.Count;
                if (uniqueUv == null)
                    remap[original] = next;
                indices[i] = next;
                partPositions.Add((partGeometry ?? positions)[original]);
                partNormals.Add((partLighting ?? normals)[original]);
                if (uniqueUv != null)
                    partUv.Add(uniqueUv[i]);
                else
                    partUv.Add((vertexUv ?? paint)[original]);
                partWeights.Add(weights[original]);
                if (closedLip != null)
                    closedLip[next] = ClosedLip(source[original], weights[original]);
            }
            var mesh = new Mesh
            {
                name = name,
                indexFormat = partPositions.Count > ushort.MaxValue ? IndexFormat.UInt32 : IndexFormat.UInt16,
                bindposes = bindPoses
            };
            mesh.SetVertices(partPositions);
            mesh.SetNormals(partNormals);
            mesh.SetUVs(0, partUv);
            mesh.boneWeights = partWeights.ToArray();
            mesh.SetTriangles(indices, 0);
            if (closedLip != null)
                mesh.AddBlendShapeFrame("Closed mouth fit", 100f, closedLip, null, null);
            if (row >= 0)
            {
                // Adjacent renderers duplicate the edge vertices. Drive both copies
                // from the same row and pin the base to the unmodified hide.
                int first = row, last = row;
                foreach (int v in remap.Keys)
                {
                    first = Mathf.Min(first, rows[v]);
                    last = Mathf.Max(last, rows[v]);
                }
                FirstLift[row] = first;
                for (int slot = first; slot <= last; slot++)
                {
                    var delta = new Vector3[partPositions.Count];
                    foreach (var pair in remap)
                    {
                        int v = pair.Key;
                        if (rows[v] != slot || weldedToHide[v]) continue;
                        float rise = Smooth(0.05f, 0.95f, crestPaint[v].x);
                        float spine = Smooth(10f, 20f, slot);
                        float length = Mathf.Lerp(0.09f, 0.32f, Smooth(0f, 22f, slot));
                        Vector3 axis = Vector3.Lerp(Vector3.up, new Vector3(0f, 0.42f, -0.91f), spine);
                        delta[pair.Value] = axis.normalized * (rise * length);
                    }
                    mesh.AddBlendShapeFrame($"Plate {slot}", 100f, delta, null, null);
                }
            }
            return mesh;
        }

        static Vector3 ClosedLip(Vector3 p, BoneWeight weight)
        {
            // Bring the lower lip forward to meet the snout and clear the cheek as the hinge closes.
            float jaw = (weight.boneIndex0 == 2 ? weight.weight0 : 0f) + (weight.boneIndex1 == 2 ? weight.weight1 : 0f)
                + (weight.boneIndex2 == 2 ? weight.weight2 : 0f) + (weight.boneIndex3 == 2 ? weight.weight3 : 0f);
            float front = Smooth(6.5f, 12.4f, -p.y) * Smooth(9.5f, 10.7f, p.z) * Smooth(0.47f, 0.97f, jaw);
            float cheek = Smooth(5f, 9f, -p.y) * (1f - Smooth(11f, 14f, -p.y))
                * Smooth(10.5f, 12.2f, p.z) * Smooth(0.38f, 0.85f, jaw);
            return new Vector3(0f, -0.63f * cheek, 1.65f * front) * Scale;
        }

        List<int> ReadIndices(int count)
        {
            var indices = new List<int>(count);
            for (int i = 0; i < count; i++)
                indices.Add(reader.ReadInt32());
            return indices;
        }
    }

}

