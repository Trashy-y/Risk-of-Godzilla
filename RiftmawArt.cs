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
        float stride = Mathf.Clamp01(speed / 5.25f);
        gait += Time.deltaTime * (1.35f + 5.6f * stride);
        float step = Mathf.Sin(gait) * stride;
        float sway = Mathf.Sin(Time.time * 1.55f);
        float swing = Mathf.Sin(progress * Mathf.PI);
        float sweep = Mathf.Sin((progress - 0.45f) * Mathf.PI);
        float torsoYaw = 0f, torsoPitch = 0f, headPitch = 0f, jaw = 3f, tailYaw = 6f * sway;
        float leftArm = step * -21f, rightArm = step * 21f;
        float height = Mathf.Abs(step) * 0.07f;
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
        var emission = new Color(0.17f, 0.78f, 1f) * Mathf.Lerp(0.10f, 3.3f, heat * heat);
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
    private static Mesh crystal, spine;
    private static Material skin, dark, shell, belly, vent, teeth, eye;
    private static Material energy;
    private static readonly Color Ice = new(0.38f, 0.87f, 1f);

    internal static GameObject CreateDisplay()
    {
        var source = new GameObject("RiftmawDisplaySource");
        source.SetActive(false);
        Object.DontDestroyOnLoad(source);
        var stage = Node(source.transform, "Riftmaw Display", Vector3.zero);
        var rig = Create(stage);
        rig.transform.localScale = Vector3.one * 0.76f;
        rig.transform.localRotation = Quaternion.Euler(0f, 26f, 0f);
        var fill = Node(stage, "Preview Fill", new(0.45f, 2.1f, 1.5f)).gameObject.AddComponent<Light>();
        fill.color = new Color(0.68f, 0.82f, 1f);
        fill.range = 3.2f;
        fill.intensity = 1.5f;
        var framing = stage.gameObject.AddComponent<ModelPanelParameters>();
        framing.focusPointTransform = Node(stage, "Focus", new(0f, 1.01f, -0.04f));
        framing.cameraPositionTransform = Node(stage, "Camera", new(3.1f, 2.1f, 4.8f));
        framing.minDistance = 3.2f;
        framing.maxDistance = 9f;
        return stage.gameObject;
    }

    internal static RiftmawRig Create(Transform parent)
    {
        skin ??= Material("Basalt hide", new Color(0.25f, 0.28f, 0.29f));
        dark ??= Material("Obsidian", new Color(0.12f, 0.15f, 0.17f));
        shell ??= Material("Weathered fins", new Color(0.36f, 0.43f, 0.45f));
        belly ??= Material("Ash gray scales", new Color(0.42f, 0.43f, 0.39f));
        vent ??= Material("Reactor fractures", new Color(0.26f, 0.45f, 0.54f), Ice * 0.11f);
        teeth ??= Material("Ivory", new Color(0.87f, 0.82f, 0.61f));
        eye ??= Material("Amber eyes", new Color(0.83f, 0.47f, 0.12f), new Color(0.65f, 0.29f, 0.07f));
        facets ??= BuildMesh(false);
        spine ??= BuildSpine();
        crystal ??= BuildMesh(true);
        Transform root = Node(parent, "Riftmaw Visual", Vector3.zero);
        root.localScale = Vector3.one * 1.22f;
        var rig = root.gameObject.AddComponent<RiftmawRig>();
        var vents = new List<Renderer>();
        rig.Torso = Node(root, "Torso Jig", Vector3.zero);

        Part(rig.Torso, "Chest", skin, new(0f, 1.36f, 0.13f), new(0.79f, 0.96f, 0.61f), new(7f, 0f, 0f));
        Part(rig.Torso, "Abdomen", skin, new(0f, 0.95f, -0.18f), new(0.79f, 0.66f, 0.62f));
        Part(rig.Torso, "Belly", belly, new(0f, 1.18f, 0.51f), new(0.52f, 0.68f, 0.31f));
        for (int i = 0; i < 5; i++)
        {
            float spread = 0.44f + 0.035f * Mathf.Sin(i * 0.85f);
            Part(rig.Torso, "Ventral Scute", i % 2 == 0 ? dark : skin,
                new(0f, 0.80f + 0.17f * i, 0.74f + 0.08f * Mathf.Sin(i * 0.7f)), new(spread, 0.078f, 0.10f));
            float prominence = Mathf.Sin((i + 1) * Mathf.PI / 6f);
            Vector3 position = new(0f, 1.91f - 0.245f * i, -0.38f - 0.105f * i);
            Vector3 rotation = new(-25f - i * 6f, i % 2 == 0 ? -8f : 8f, 0f);
            Part(rig.Torso, "Ridge Fin", shell, position, new(0.21f, 0.32f + 0.30f * prominence, 0.27f), rotation, shape: spine);
            vents.Add(Part(rig.Torso, "Ridge Fracture", vent, position + new Vector3(0.035f, 0.035f, -0.19f),
                new(0.076f, 0.22f + 0.18f * prominence, 0.10f), rotation, shape: spine));
            for (int side = -1; side <= 1; side += 2)
            {
                Part(rig.Torso, "Ridge Flank", dark, position + new Vector3(side * 0.34f, -0.11f, 0.04f),
                    new(0.14f, 0.20f + 0.16f * prominence, 0.21f), new(-34f, side * 14f, -side * 31f), shape: spine);
                Part(rig.Torso, "Flank Scute", shell, new(side * (0.69f - i * 0.025f), 1.64f - i * 0.14f, -0.18f),
                    new(0.16f, 0.12f, 0.23f), new(9f, side * -12f, side * 23f), true);
            }
        }

        Part(rig.Torso, "Neck", skin, new(0f, 1.99f, 0.29f), new(0.46f, 0.58f, 0.46f), new(19f, 0f, 0f));
        rig.Head = Node(rig.Torso, "Head Pivot", new(0f, 2.07f, 0.39f));
        Part(rig.Head, "Skull", skin, new(0f, 0.20f, 0.23f), new(0.41f, 0.33f, 0.49f));
        Part(rig.Head, "Squared Muzzle", dark, new(0f, 0.085f, 0.59f), new(0.33f, 0.21f, 0.41f));
        Part(rig.Head, "Nose Ridge", skin, new(0f, 0.19f, 0.65f), new(0.25f, 0.115f, 0.27f), new(5f, 0f, 0f));
        rig.Jaw = Node(rig.Head, "Jaw Pivot", new(0f, 0.01f, 0.25f));
        Part(rig.Jaw, "Lower Jaw", skin, new(0f, -0.16f, 0.34f), new(0.34f, 0.16f, 0.41f));
        Part(rig.Jaw, "Throat", belly, new(0f, -0.23f, 0.25f), new(0.26f, 0.08f, 0.30f));
        rig.Mouth = Node(rig.Head, "Mouth", new(0f, -0.10f, 0.94f));

        for (int side = -1; side <= 1; side += 2)
        {
            Part(rig.Head, "Eye Socket", dark, new(side * 0.34f, 0.18f, 0.43f), new(0.115f, 0.09f, 0.18f));
            Part(rig.Head, "Eye", eye, new(side * 0.405f, 0.188f, 0.47f),
                new(0.033f, 0.044f, 0.061f), new(5f, 0f, side * 20f), true);
            Part(rig.Head, "Brow", shell, new(side * 0.29f, 0.28f, 0.46f),
                new(0.145f, 0.09f, 0.25f), new(11f, 0f, side * 13f), true);
            for (int i = 0; i < 3; i++)
                Part(rig.Head, "Fang", teeth, new(side * (0.31f - 0.045f * i), -0.088f, 0.45f + i * 0.19f),
                    new(0.058f, 0.113f, 0.061f), default, true);

            Transform arm = Node(rig.Torso, "Shoulder", new(side * 0.64f, 1.36f, 0.23f));
            Transform leg = Node(root, "Hip", new(side * 0.53f, 1.02f, -0.10f));
            Part(arm, "Arm", skin, new(side * 0.12f, -0.31f, 0.09f), new(0.28f, 0.55f, 0.27f), new(-17f, 0f, side * 12f));
            Part(arm, "Shoulder Armor", shell, new(side * 0.14f, 0.03f, -0.02f), new(0.31f, 0.26f, 0.32f), default, true);
            Part(arm, "Hand", dark, new(side * 0.23f, -0.67f, 0.27f), new(0.24f, 0.20f, 0.22f));
            Part(leg, "Leg", skin, new(side * 0.07f, -0.26f, 0f), new(0.44f, 0.64f, 0.46f), new(12f, 0f, side * 13f));
            Part(leg, "Foot", dark, new(side * 0.13f, -0.85f, 0.23f), new(0.43f, 0.17f, 0.48f));
            for (int digit = -1; digit <= 1; digit++)
            {
                Part(arm, "Hand Claw", teeth, new(side * 0.23f + digit * 0.12f, -0.79f, 0.42f),
                    new(0.053f, 0.083f, 0.16f), new(-20f, digit * 14f, 0f), true);
                Part(leg, "Toe Claw", teeth, new(side * 0.16f + digit * 0.15f, -0.89f, 0.64f),
                    new(0.067f, 0.07f, 0.15f), new(0f, digit * 16f, 0f), true);
            }
            if (side < 0) { rig.LeftArm = arm; rig.LeftLeg = leg; }
            else { rig.RightArm = arm; rig.RightLeg = leg; }
        }

        rig.Tail = Node(rig.Torso, "Tail Pivot", new(0f, 0.98f, -0.50f));
        for (int i = 0; i < 13; i++)
        {
            float fraction = i / 12f;
            float width = Mathf.Lerp(0.54f, 0.065f, fraction);
            float x = 0.68f * fraction * fraction;
            float y = -0.32f * Mathf.Sin(fraction * 2.7f) + fraction * fraction * 0.19f;
            float z = -3.42f * fraction;
            Part(rig.Tail, "Tail Vertebra", skin, new(x, y, z), new(width, width * 0.81f, 0.35f - fraction * 0.15f));
            if (i < 9)
                Part(rig.Tail, "Tail Ridge", shell, new(x, y + width * 0.65f, z),
                    new(width * 0.34f, 0.22f - i * 0.014f, 0.16f), new(-44f, 0f, 0f), shape: spine);
        }

        rig.Vents = vents.ToArray();
        rig.Beam = Line(root, "Atomic Beam", new Color(0.15f, 0.65f, 1f), 0.75f);
        rig.BeamCore = Line(root, "Atomic Beam Core", new Color(0.74f, 0.92f, 1f), 0.27f);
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
        string uniqueName = name;
        for (int index = 2; parent.Find(uniqueName) != null; index++)
            uniqueName = $"{name} {index}";
        var node = new GameObject(uniqueName);
        node.layer = parent.gameObject.layer;
        node.transform.SetParent(parent, false);
        node.transform.localPosition = position;
        return node.transform;
    }

    private static Renderer Part(Transform parent, string name, Material material, Vector3 position, Vector3 scale,
        Vector3 angles = default, bool gem = false, Mesh shape = null)
    {
        Transform node = Node(parent, name, position);
        node.localScale = scale;
        node.localRotation = Quaternion.Euler(angles);
        node.gameObject.AddComponent<MeshFilter>().sharedMesh = shape ?? (gem ? crystal : facets);
        var renderer = node.gameObject.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        return renderer;
    }

    private static Mesh BuildSpine()
    {
        Vector2[] outline =
        {
            new(-0.76f, -0.78f), new(0.93f, -0.78f), new(0.65f, -0.28f),
            new(0.91f, 0.14f), new(0.44f, 0.21f), new(0.51f, 0.66f),
            new(0.18f, 0.55f), new(-0.13f, 1f), new(-0.43f, 0.65f),
            new(-0.56f, 0.24f), new(-0.84f, 0.03f)
        };
        var vertices = new List<Vector3>();
        var indices = new List<int>();
        var leftRidge = new Vector3(-0.64f, -0.03f, 0f);
        var rightRidge = new Vector3(0.64f, -0.03f, 0f);
        for (int i = 0; i < outline.Length; i++)
        {
            Vector2 current = outline[i];
            Vector2 next = outline[(i + 1) % outline.Length];
            Vector3 a = new(0f, current.y, current.x);
            Vector3 b = new(0f, next.y, next.x);
            Face(rightRidge, b, a);
            Face(leftRidge, a, b);
        }

        var mesh = new Mesh { name = "Riftmaw split dorsal fin" };
        mesh.SetVertices(vertices);
        mesh.SetTriangles(indices, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;

        void Face(Vector3 a, Vector3 b, Vector3 c)
        {
            for (int i = 0; i < 3; i++)
                indices.Add(vertices.Count + i);
            vertices.Add(a);
            vertices.Add(b);
            vertices.Add(c);
        }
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
                color = key is "CLAW" or "STOMP" ? new Color(0.92f, 0.59f, 0.34f) : Ice;
            if (key == "Portrait" && Mathf.Abs(p.y - 0.04f) < 0.072f && Mathf.Abs(p.x) > 0.16f && Mathf.Abs(p.x) < 0.42f)
                color = new Color(0.04f, 0.12f, 0.13f);
            pixels[y * size + x] = color;
        }
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
    }
}





