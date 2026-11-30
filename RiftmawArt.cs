using System.Collections.Generic;
using RoR2;
using UnityEngine;
using UnityEngine.Rendering;

namespace Riftmaw;

internal enum KaijuAction { Idle, Claw, Bite, Tail, Stomp, Charge, Beam }

public sealed class RiftmawRig : MonoBehaviour
{
    public CharacterBody Body;
    public Transform Torso, Head, Jaw, Tail, LeftArm, RightArm, LeftLeg, RightLeg, Mouth;
    public Renderer[] Vents;
    public LineRenderer Beam, BeamCore;
    private KaijuAction action;
    private bool mirrored;
    private float progress;
    private float gait;
    private MaterialPropertyBlock glow;

    internal void Pose(KaijuAction pose, float amount, bool flip = false)
    {
        action = pose;
        progress = amount;
        mirrored = flip;
    }

    internal void ClearAction()
    {
        action = KaijuAction.Idle;
        Beam.enabled = BeamCore.enabled = false;
    }

    internal void DrawBeam(Vector3 target)
    {
        Beam.SetPosition(0, Mouth.position);
        Beam.SetPosition(1, target);
        BeamCore.SetPosition(0, Mouth.position);
        BeamCore.SetPosition(1, target);
        Beam.enabled = BeamCore.enabled = true;
    }

    internal void Shockwave(Vector3 position, float radius)
    {
        var impact = new GameObject("Riftmaw Stomp");
        impact.transform.position = position;
        var ring = RiftmawArt.Line(impact.transform, "Impact Ring", new Color(0.49f, 0.95f, 0.81f), 0.20f);
        ring.loop = true;
        ring.useWorldSpace = false;
        ring.positionCount = 40;
        var wave = impact.AddComponent<StompRing>();
        wave.Ring = ring;
        wave.Radius = radius;
        ring.enabled = true;
    }

    private void LateUpdate()
    {
        float speed = Body ? Vector3.ProjectOnPlane(Body.characterMotor.velocity, Vector3.up).magnitude : 0f;
        float stride = Mathf.Clamp01(speed / 6f);
        gait += Time.deltaTime * (2f + 8f * stride);
        float step = Mathf.Sin(gait) * stride;
        float sway = Mathf.Sin(Time.time * 2.2f);
        float swing = Mathf.Sin(progress * Mathf.PI);
        float sweep = Mathf.Sin((progress - 0.45f) * Mathf.PI);
        float torsoYaw = 0f, torsoPitch = 0f, headPitch = 0f, jaw = 3f, tailYaw = 11f * sway;
        float leftArm = step * -21f, rightArm = step * 21f;
        float height = Mathf.Abs(step) * 0.10f;
        float heat = Body && Body.TryGetComponent<Reactor>(out var reactor) ? reactor.Heat / 100f : 0.24f;
        switch (action)
        {
            case KaijuAction.Claw:
                torsoYaw = sweep * (mirrored ? -48f : 48f) * swing;
                if (mirrored) rightArm = -75f * swing;
                else leftArm = -75f * swing;
                break;
            case KaijuAction.Bite:
                headPitch = -14f * swing + 30f * Mathf.Sin(progress * Mathf.PI * 2f);
                jaw = Mathf.Max(0f, 46f * Mathf.Sin(progress * Mathf.PI * 2f));
                torsoPitch = 14f * swing;
                break;
            case KaijuAction.Tail:
                torsoYaw = 67f * sweep * swing;
                tailYaw += 112f * sweep * swing;
                break;
            case KaijuAction.Stomp:
                torsoPitch = 28f * swing;
                height += 0.22f * Mathf.Sin(progress * Mathf.PI * 2f);
                leftArm = rightArm = 35f * swing;
                break;
            case KaijuAction.Charge:
            case KaijuAction.Beam:
                headPitch = action == KaijuAction.Charge ? -21f * progress : -4f;
                jaw = action == KaijuAction.Charge ? 50f * progress : 48f;
                heat = action == KaijuAction.Charge ? Mathf.Max(heat, 0.9f * progress) : 1f;
                height -= 0.13f;
                leftArm = rightArm = 19f;
                if (Body && action == KaijuAction.Beam)
                    headPitch = -Mathf.Asin(Mathf.Clamp(Body.inputBank.aimDirection.y, -0.8f, 0.8f)) * Mathf.Rad2Deg;
                break;
        }

        Torso.localPosition = new Vector3(0f, height, 0f);
        Torso.localRotation = Quaternion.Euler(torsoPitch, torsoYaw, 0f);
        Head.localRotation = Quaternion.Euler(headPitch, 0f, sway * 2f);
        Jaw.localRotation = Quaternion.Euler(jaw, 0f, 0f);
        Tail.localRotation = Quaternion.Euler(3f * sway, tailYaw, 0f);
        LeftArm.localRotation = Quaternion.Euler(leftArm, 0f, -8f);
        RightArm.localRotation = Quaternion.Euler(rightArm, 0f, 8f);
        LeftLeg.localRotation = Quaternion.Euler(24f * step, 0f, 0f);
        RightLeg.localRotation = Quaternion.Euler(-24f * step, 0f, 0f);

        glow ??= new MaterialPropertyBlock();
        var emission = new Color(0.04f, 0.95f, 0.69f) * Mathf.Lerp(0.32f, 3.1f, heat);
        foreach (var vent in Vents)
        {
            vent.GetPropertyBlock(glow);
            glow.SetColor("_EmColor", emission);
            vent.SetPropertyBlock(glow);
        }
        if (Beam.enabled)
        {
            Beam.SetPosition(0, Mouth.position);
            BeamCore.SetPosition(0, Mouth.position);
        }
    }
}

public sealed class StompRing : MonoBehaviour
{
    public LineRenderer Ring;
    public float Radius;
    private float age;

    private void Update()
    {
        age += Time.deltaTime / 0.34f;
        if (age >= 1f)
        {
            Destroy(gameObject);
            return;
        }
        float radius = Radius * (1f - Mathf.Pow(1f - age, 3f));
        for (int i = 0; i < Ring.positionCount; i++)
        {
            float angle = i * (2f * Mathf.PI / Ring.positionCount);
            Ring.SetPosition(i, new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius));
        }
        Ring.widthMultiplier = 0.25f * (1f - age);
    }
}

internal static class RiftmawArt
{
    private static Mesh facets;
    private static Mesh crystal;
    private static Material skin, dark, shell, belly, vent, teeth;
    private static Material energy;
    private static readonly Color Mint = new(0.23f, 0.96f, 0.75f);

    internal static GameObject CreateDisplay()
    {
        var source = new GameObject("RiftmawDisplaySource");
        source.SetActive(false);
        Object.DontDestroyOnLoad(source);
        var stage = Node(source.transform, "Riftmaw Display", Vector3.zero);
        var rig = Create(stage);
        rig.transform.localRotation = Quaternion.Euler(0f, 18f, 0f);
        var framing = stage.gameObject.AddComponent<ModelPanelParameters>();
        framing.focusPointTransform = Node(stage, "Focus", new(0f, 1.16f, 0f));
        framing.cameraPositionTransform = Node(stage, "Camera", new(3.4f, 2.2f, 5.2f));
        framing.minDistance = 3.3f;
        framing.maxDistance = 9f;
        return stage.gameObject;
    }

    internal static RiftmawRig Create(Transform parent)
    {
        skin ??= Material("Slate teal", new Color(0.12f, 0.27f, 0.28f));
        dark ??= Material("Obsidian", new Color(0.066f, 0.10f, 0.14f));
        shell ??= Material("Burnt copper", new Color(0.53f, 0.25f, 0.16f));
        belly ??= Material("Sandstone", new Color(0.60f, 0.52f, 0.38f));
        vent ??= Material("Reactor crystal", new Color(0.18f, 0.64f, 0.52f), Mint * 0.4f);
        teeth ??= Material("Ivory", new Color(0.87f, 0.82f, 0.61f));
        facets ??= BuildMesh(false);
        crystal ??= BuildMesh(true);
        Transform root = Node(parent, "Riftmaw Visual", Vector3.zero);
        var rig = root.gameObject.AddComponent<RiftmawRig>();
        var vents = new List<Renderer>();
        rig.Torso = Node(root, "Torso Jig", Vector3.zero);

        Part(rig.Torso, "Chest", skin, new(0f, 1.24f, 0.12f), new(0.79f, 0.85f, 0.58f), new(10f, 0f, 0f));
        Part(rig.Torso, "Belly", belly, new(0f, 1.16f, 0.52f), new(0.48f, 0.66f, 0.28f));
        Part(rig.Torso, "Carapace", dark, new(0f, 1.36f, -0.40f), new(0.93f, 0.79f, 0.64f));
        for (int side = -1; side <= 1; side += 2)
        {
            for (int i = 0; i < 3; i++)
            {
                Part(rig.Torso, "Shell Scale", shell,
                    new(side * (0.38f + 0.16f * i), 1.68f - 0.32f * i, -0.66f),
                    new(0.37f, 0.30f, 0.27f), new(10f, side * 24f, side * 20f), true);
                vents.Add(Part(rig.Torso, "Shell Vent", vent,
                    new(side * (0.28f + 0.15f * i), 1.92f - 0.29f * i, -0.81f),
                    new(0.12f, 0.19f, 0.10f), new(14f, 0f, side * 35f), true));
            }
        }

        rig.Head = Node(rig.Torso, "Head Pivot", new(0f, 1.88f, 0.34f));
        Part(rig.Head, "Skull", skin, new(0f, 0.18f, 0.26f), new(0.48f, 0.42f, 0.51f));
        Part(rig.Head, "Snout", dark, new(0f, 0.10f, 0.65f), new(0.39f, 0.22f, 0.42f));
        Part(rig.Head, "Brow Plate", shell, new(0f, 0.43f, 0.21f), new(0.42f, 0.13f, 0.46f), default, true);
        rig.Jaw = Node(rig.Head, "Jaw Pivot", new(0f, 0.03f, 0.28f));
        Part(rig.Jaw, "Lower Jaw", skin, new(0f, -0.21f, 0.35f), new(0.38f, 0.14f, 0.40f));
        Part(rig.Jaw, "Jaw Underside", belly, new(0f, -0.26f, 0.37f), new(0.29f, 0.10f, 0.35f));
        rig.Mouth = Node(rig.Head, "Mouth", new(0f, -0.17f, 0.98f));

        for (int side = -1; side <= 1; side += 2)
        {
            vents.Add(Part(rig.Head, "Eye", vent, new(side * 0.38f, 0.23f, 0.49f),
                new(0.092f, 0.068f, 0.11f), new(0f, 0f, side * 28f), true));
            Part(rig.Head, "Cheek Horn", shell, new(side * 0.40f, 0.35f, 0.02f),
                new(0.17f, 0.39f, 0.18f), new(-35f, 0f, -side * 29f), true);
            for (int i = 0; i < 3; i++)
                Part(rig.Head, "Fang", teeth, new(side * (0.31f - 0.045f * i), -0.088f, 0.45f + i * 0.19f),
                    new(0.058f, 0.113f, 0.061f), default, true);

            Transform arm = Node(rig.Torso, "Shoulder", new(side * 0.64f, 1.36f, 0.23f));
            Transform leg = Node(root, "Hip", new(side * 0.47f, 0.93f, -0.10f));
            Part(arm, "Arm", skin, new(side * 0.12f, -0.31f, 0.09f), new(0.28f, 0.55f, 0.27f), new(-17f, 0f, side * 12f));
            Part(arm, "Shoulder Armor", shell, new(side * 0.14f, 0.03f, -0.02f), new(0.31f, 0.26f, 0.32f), default, true);
            Part(arm, "Hand", dark, new(side * 0.23f, -0.67f, 0.27f), new(0.24f, 0.20f, 0.22f));
            Part(leg, "Leg", skin, new(side * 0.07f, -0.26f, 0f), new(0.38f, 0.54f, 0.40f), new(12f, 0f, side * 13f));
            Part(leg, "Foot", dark, new(side * 0.16f, -0.78f, 0.22f), new(0.39f, 0.17f, 0.45f));
            for (int digit = -1; digit <= 1; digit++)
            {
                Part(arm, "Hand Claw", teeth, new(side * 0.23f + digit * 0.12f, -0.79f, 0.42f),
                    new(0.053f, 0.083f, 0.16f), new(-20f, digit * 14f, 0f), true);
                Part(leg, "Toe Claw", teeth, new(side * 0.16f + digit * 0.15f, -0.81f, 0.59f),
                    new(0.067f, 0.07f, 0.15f), new(0f, digit * 16f, 0f), true);
            }
            if (side < 0) { rig.LeftArm = arm; rig.LeftLeg = leg; }
            else { rig.RightArm = arm; rig.RightLeg = leg; }
        }

        rig.Tail = Node(rig.Torso, "Tail Pivot", new(0f, 0.96f, -0.61f));
        for (int i = 0; i < 6; i++)
        {
            float width = 0.40f - 0.047f * i;
            Part(rig.Tail, "Tail Segment", i % 2 == 0 ? skin : dark,
                new(i * 0.087f, -0.23f * Mathf.Sin(i * 0.7f), -0.39f * i), new(width, width * 0.8f, 0.33f));
            if (i < 4)
                Part(rig.Tail, "Tail Armor", shell, new(i * 0.087f, 0.18f - 0.23f * Mathf.Sin(i * 0.7f), -0.39f * i),
                    new(width * 0.8f, 0.23f - i * 0.03f, 0.25f), default, true);
        }
        Part(rig.Tail, "Tail Club", shell, new(0.49f, 0.17f, -2.13f), new(0.26f, 0.27f, 0.42f), default, true);
        vents.Add(Part(rig.Tail, "Tail Crystal", vent, new(0.49f, 0.36f, -2.19f), new(0.10f, 0.21f, 0.22f), default, true));

        rig.Vents = vents.ToArray();
        rig.Beam = Line(root, "Atomic Beam", new Color(0.05f, 0.80f, 0.72f), 0.55f);
        rig.BeamCore = Line(root, "Atomic Beam Core", new Color(0.71f, 1f, 0.86f), 0.22f);
        return rig;
    }

    internal static LineRenderer Line(Transform parent, string name, Color color, float width)
    {
        var line = Node(parent, name, Vector3.zero).gameObject.AddComponent<LineRenderer>();
        energy ??= new Material(Shader.Find("Hopoo Games/FX/Vertex Colors Only"));
        line.sharedMaterial = energy;
        line.startColor = line.endColor = color;
        line.widthMultiplier = width;
        line.numCapVertices = 4;
        line.numCornerVertices = 2;
        line.positionCount = 2;
        line.shadowCastingMode = ShadowCastingMode.Off;
        line.enabled = false;
        return line;
    }

    private static Material Material(string name, Color color, Color emission = default)
    {
        var material = new Material(Shader.Find("Hopoo Games/Deferred/Standard")) { name = name, color = color };
        material.SetFloat("_Smoothness", 0.12f);
        if (emission.maxColorComponent > 0f)
        {
            material.SetFloat("_EmPower", 1f);
            material.SetColor("_EmColor", emission);
        }
        return material;
    }

    private static Transform Node(Transform parent, string name, Vector3 position)
    {
        var node = new GameObject(name);
        node.layer = parent.gameObject.layer;
        node.transform.SetParent(parent, false);
        node.transform.localPosition = position;
        return node.transform;
    }

    private static Renderer Part(Transform parent, string name, Material material, Vector3 position, Vector3 scale,
        Vector3 angles = default, bool gem = false)
    {
        Transform node = Node(parent, name, position);
        node.localScale = scale;
        node.localRotation = Quaternion.Euler(angles);
        node.gameObject.AddComponent<MeshFilter>().sharedMesh = gem ? crystal : facets;
        var renderer = node.gameObject.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        return renderer;
    }

    private static Mesh BuildMesh(bool gem)
    {
        int sides = gem ? 5 : 9;
        int latitude = gem ? 2 : 5;
        var vertices = new List<Vector3>();
        var triangles = new List<int>();
        for (int row = 0; row < latitude; row++)
        {
            for (int side = 0; side < sides; side++)
            {
                Vector3 top = Point(row, side);
                Vector3 topNext = Point(row, side + 1);
                Vector3 bottom = Point(row + 1, side);
                Vector3 bottomNext = Point(row + 1, side + 1);
                if (row > 0) Face(top, bottom, topNext);
                if (row < latitude - 1) Face(topNext, bottom, bottomNext);
            }
        }
        var mesh = new Mesh { name = gem ? "Riftmaw crystal" : "Riftmaw faceted ellipsoid" };
        mesh.SetVertices(vertices);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;

        Vector3 Point(int row, int side)
        {
            float angle = Mathf.PI * row / latitude;
            float around = 2f * Mathf.PI * side / sides;
            return new Vector3(Mathf.Sin(angle) * Mathf.Cos(around), Mathf.Cos(angle), Mathf.Sin(angle) * Mathf.Sin(around));
        }

        void Face(Vector3 a, Vector3 b, Vector3 c)
        {
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), a + b + c) < 0f)
                (b, c) = (c, b);
            triangles.Add(vertices.Count);
            triangles.Add(vertices.Count + 1);
            triangles.Add(vertices.Count + 2);
            vertices.Add(a);
            vertices.Add(b);
            vertices.Add(c);
        }
    }

    internal static Sprite Icon(string key)
    {
        const int size = 96;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "Riftmaw " + key };
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            Vector2 p = new((x + 0.5f) / size * 2f - 1f, (y + 0.5f) / size * 2f - 1f);
            float edge = Mathf.Max(Mathf.Abs(p.x), Mathf.Abs(p.y));
            Color color = Color.Lerp(new Color(0.035f, 0.08f, 0.10f), new Color(0.13f, 0.26f, 0.27f), Mathf.Clamp01(1f - p.magnitude));
            if (edge > 0.88f && edge < 0.93f)
                color = new Color(0.29f, 0.43f, 0.40f);
            bool mark = key switch
            {
                "CLAW" => Mathf.Abs(p.x) < 0.66f && Mathf.Abs(p.y) < 0.69f &&
                    Mathf.Abs(Mathf.Repeat(p.x - p.y * 0.47f + 0.18f, 0.40f) - 0.20f) < 0.069f,
                "TAIL" => Mathf.Abs(p.magnitude - 0.55f) < 0.11f && (p.x > -0.25f || p.y < -0.10f),
                "STOMP" => Mathf.Abs(p.x) + Mathf.Abs(p.y * 1.5f) < 0.65f ||
                    Mathf.Abs(p.y + 0.48f) < 0.075f && Mathf.Abs(p.x) < 0.72f,
                "BEAM" => Mathf.Abs(p.y - p.x * 0.48f) < 0.15f && Mathf.Abs(p.x) < 0.73f ||
                    (p - new Vector2(-0.50f, -0.24f)).sqrMagnitude < 0.11f,
                "Portrait" => Mathf.Abs(p.x) * 0.9f + Mathf.Abs(p.y + 0.07f) * 1.25f < 0.68f ||
                    Mathf.Abs(p.x) > 0.31f && Mathf.Abs(p.x) < 0.58f && p.y > 0.17f && p.y < 0.57f,
                _ => Mathf.Abs(p.x) * 1.5f + Mathf.Abs(p.y) < 0.70f &&
                    Mathf.Abs(p.x) * 1.5f + Mathf.Abs(p.y) > 0.32f
            };
            if (mark)
                color = key is "CLAW" or "STOMP" ? new Color(0.92f, 0.59f, 0.34f) : Mint;
            if (key == "Portrait" && Mathf.Abs(p.y - 0.04f) < 0.072f && Mathf.Abs(p.x) > 0.16f && Mathf.Abs(p.x) < 0.42f)
                color = new Color(0.04f, 0.12f, 0.13f);
            pixels[y * size + x] = color;
        }
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
    }
}


