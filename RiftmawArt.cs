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
    private static Mesh crystal, spine, torso, skull, mandible, forelimb, hindlimb, tail, fang;
    private static Material skin, dark, shell, belly, vent, teeth, eye, oral;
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
        BuildSculpt();
        Transform root = Node(parent, "Riftmaw Visual", Vector3.zero);
        root.localScale = Vector3.one * 1.22f;
        var rig = root.gameObject.AddComponent<RiftmawRig>();
        var vents = new List<Renderer>();
        rig.Torso = Node(root, "Torso Jig", Vector3.zero);

        Part(rig.Torso, "Torso Sculpt", skin, Vector3.zero, Vector3.one, shape: torso);
        Part(rig.Torso, "Ventral Hide", belly, new(0f, 1.15f, 0.43f), new(0.55f, 0.79f, 0.265f), new(9f, 0f, 0f));
        for (int i = 0; i < 5; i++)
        {
            float spread = 0.40f + 0.035f * Mathf.Sin(i * 0.85f);
            Part(rig.Torso, "Ventral Scute", belly,
                new(0f, 0.80f + 0.17f * i, 0.66f + 0.082f * Mathf.Sin(i * 0.7f)), new(spread, 0.047f, 0.062f));
            float prominence = Mathf.Sin((i + 1) * Mathf.PI / 6f);
            Vector3 position = new(0f, 2.02f - 0.257f * i, -0.38f - 0.12f * i);
            Vector3 rotation = new(-25f - i * 6f, i % 2 == 0 ? -8f : 8f, 0f);
            Part(rig.Torso, "Ridge Fin", shell, position, new(0.15f, 0.25f + 0.32f * prominence, 0.29f), rotation, shape: spine);
            vents.Add(Part(rig.Torso, "Ridge Fracture", vent, position + new Vector3(0.035f, 0.035f, -0.19f),
                new(0.076f, 0.22f + 0.18f * prominence, 0.10f), rotation, shape: spine));
            for (int side = -1; side <= 1; side += 2)
            {
                Part(rig.Torso, "Ridge Flank", dark, position + new Vector3(side * 0.34f, -0.11f, 0.04f),
                    new(0.115f, 0.14f + 0.19f * prominence, 0.23f), new(-34f, side * 14f, -side * 31f), shape: spine);
                Part(rig.Torso, "Flank Scute", shell, new(side * (0.69f - i * 0.025f), 1.64f - i * 0.14f, -0.18f),
                    new(0.07f, 0.065f, 0.14f), new(9f, side * -12f, side * 23f), true);
            }
        }

        rig.Head = Node(rig.Torso, "Head Pivot", new(0f, 2.12f, 0.45f));
        Part(rig.Head, "Skull Sculpt", skin, Vector3.zero, Vector3.one, shape: skull);
        rig.Jaw = Node(rig.Head, "Jaw Pivot", new(0f, -0.045f, 0.10f));
        Part(rig.Jaw, "Mandible Sculpt", dark, Vector3.zero, Vector3.one, shape: mandible);
        Part(rig.Jaw, "Mouth Interior", oral, new(0f, -0.021f, 0.44f), new(0.20f, 0.045f, 0.32f));
        rig.Mouth = Node(rig.Head, "Mouth", new(0f, 0.015f, 0.83f));

        for (int side = -1; side <= 1; side += 2)
        {
            Part(rig.Head, "Eye Socket", dark, new(side * 0.268f, 0.195f, 0.35f), new(0.077f, 0.064f, 0.118f));
            Part(rig.Head, "Iris", eye, new(side * 0.315f, 0.194f, 0.393f), new(0.028f, 0.026f, 0.041f));
            Part(rig.Head, "Pupil", dark, new(side * 0.334f, 0.194f, 0.400f), new(0.012f, 0.018f, 0.014f));
            Part(rig.Head, "Brow Ridge", skin, new(side * 0.257f, 0.249f, 0.386f),
                new(0.104f, 0.060f, 0.16f), new(9f, side * 15f, side * 19f));
            Part(rig.Head, "Nostril", dark, new(side * 0.177f, 0.119f, 0.727f),
                new(0.035f, 0.020f, 0.054f), new(0f, side * 32f, side * -18f));

            for (int tooth = 0; tooth < 9; tooth++)
            {
                float z = 0.34f + tooth * 0.054f;
                float x = side * (0.229f - tooth * 0.0087f);
                float length = 0.040f + 0.019f * Mathf.Sin((tooth + 1) * 0.59f);
                Part(rig.Head, "Upper Tooth", teeth, new(x, 0.012f, z),
                    new(0.020f, length, 0.021f), new(6f, 0f, 177f - side * 9f), shape: fang);
                if (tooth < 8)
                    Part(rig.Jaw, "Lower Tooth", teeth, new(x * 0.93f, -0.020f, z - 0.08f),
                        new(0.017f, length * 0.76f, 0.022f), new(-13f, 0f, side * 12f), shape: fang);
            }

            for (int gill = 0; gill < 3; gill++)
                Part(rig.Head, "Gill Fold", dark, new(side * (0.281f - gill * 0.026f), 0.072f - gill * 0.039f, 0.035f),
                    new(0.036f, 0.022f, 0.131f), new(-16f, 0f, side * 32f));

            Transform arm = Node(rig.Torso, "Shoulder", new(side * 0.67f, 1.53f, 0.23f));
            Transform leg = Node(root, "Hip", new(side * 0.54f, 1.03f, -0.10f));
            Part(arm, "Forelimb Sculpt", skin, new(side * 0.077f, 0f, 0f), Vector3.one,
                new(-5f, 0f, side * 8f), shape: forelimb);
            Part(leg, "Hindlimb Sculpt", skin, new(side * 0.045f, 0f, 0f), Vector3.one,
                new(4f, 0f, side * 4f), shape: hindlimb);
            Part(leg, "Foot Pad", dark, new(side * 0.06f, -0.90f, 0.28f), new(0.346f, 0.143f, 0.43f));
            for (int digit = 0; digit < 4; digit++)
            {
                float spread = digit - 1.5f;
                Part(arm, "Finger", skin, new(spread * 0.069f + side * 0.085f, -0.662f, 0.341f),
                    new(0.053f, 0.111f - Mathf.Abs(spread) * 0.019f, 0.102f), new(-39f, spread * 10f, 0f));
                Part(arm, "Hand Claw", teeth, new(spread * 0.077f + side * 0.085f, -0.738f, 0.427f),
                    new(0.031f, 0.064f, 0.035f), new(128f, 0f, spread * 4f), shape: fang);
                Part(leg, "Toe", skin, new(spread * 0.139f + side * 0.06f, -0.904f, 0.56f),
                    new(0.097f, 0.107f, 0.192f - Mathf.Abs(spread) * 0.026f), new(3f, spread * 8f, 0f));
                Part(leg, "Toe Claw", teeth, new(spread * 0.154f + side * 0.06f, -0.912f, 0.687f),
                    new(0.055f, 0.096f, 0.043f), new(82f, 0f, spread * 3f), shape: fang);
            }
            if (side < 0) { rig.LeftArm = arm; rig.LeftLeg = leg; }
            else { rig.RightArm = arm; rig.RightLeg = leg; }
        }

        rig.Tail = Node(rig.Torso, "Tail Pivot", new(0f, 0.95f, -0.47f));
        Part(rig.Tail, "Continuous Tail", skin, Vector3.zero, Vector3.one, shape: tail);
        for (int i = 0; i < 12; i++)
        {
            float fraction = i / 11f;
            Vector3 position = new(0.90f * fraction * fraction,
                0.46f - 0.54f * fraction - 0.21f * Mathf.Sin(fraction * 2.6f), -3.39f * fraction);
            Part(rig.Tail, "Tail Ridge", shell, position,
                new(0.097f - 0.066f * fraction, 0.245f - 0.17f * fraction, 0.21f - 0.10f * fraction),
                new(-31f - 16f * fraction, 0f, 0f), shape: spine);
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

    private static void BuildSculpt()
    {
        if (torso)
            return;

        var hideSurface = RiftmawSculpt.Surface("Riftmaw pebbled hide", 48, 0.44f, false);
        var bellySurface = RiftmawSculpt.Surface("Riftmaw scutes", 34, 0.39f, true);
        skin = Material("Black volcanic hide", new Color(0.40f, 0.42f, 0.40f));
        dark = Material("Charcoal folds", new Color(0.27f, 0.29f, 0.275f));
        shell = Material("Weathered dorsal plates", new Color(0.46f, 0.44f, 0.40f));
        belly = Material("Ash gray scutes", new Color(0.51f, 0.49f, 0.43f));
        vent = Material("Reactor fractures", new Color(0.25f, 0.38f, 0.47f), Ice * 0.11f);
        teeth = Material("Ivory", new Color(0.77f, 0.73f, 0.61f));
        eye = Material("Bronze iris", new Color(0.76f, 0.44f, 0.17f), new Color(0.36f, 0.17f, 0.035f));
        oral = Material("Mouth tissue", new Color(0.30f, 0.09f, 0.10f));
        ApplySurface(skin, hideSurface, 0.63f);
        ApplySurface(dark, hideSurface, 0.56f);
        ApplySurface(shell, hideSurface, 0.7f);
        ApplySurface(belly, bellySurface, 0.54f);
        facets = RiftmawSculpt.Loft("Riftmaw rounded detail", true, 20, 4, 0.013f,
            new(0f, -0.99f, 0f, 0.005f, 0.005f), new(0f, -0.76f, 0f, 0.64f, 0.64f),
            new(0f, -0.39f, 0f, 0.92f, 0.92f), new(0f, 0f, 0f, 1f, 1f),
            new(0f, 0.39f, 0f, 0.92f, 0.92f), new(0f, 0.76f, 0f, 0.64f, 0.64f), new(0f, 0.99f, 0f, 0.005f, 0.005f));
        spine = BuildSpine();
        crystal = BuildCrystal();
        torso = RiftmawSculpt.Loft("Riftmaw body sculpt", true, 64, 7, 0.026f,
            new(0f, 0.48f, -0.09f, 0.002f, 0.002f), new(0f, 0.63f, -0.17f, 0.63f, 0.55f),
            new(0f, 0.86f, -0.16f, 0.83f, 0.68f), new(0f, 1.12f, -0.08f, 0.83f, 0.70f),
            new(0f, 1.39f, 0.00f, 0.80f, 0.70f), new(0f, 1.64f, 0.06f, 0.78f, 0.63f),
            new(0f, 1.83f, 0.12f, 0.62f, 0.57f), new(0f, 2.03f, 0.23f, 0.46f, 0.46f),
            new(0f, 2.20f, 0.36f, 0.34f, 0.33f), new(0f, 2.37f, 0.49f, 0.24f, 0.23f),
            new(0f, 2.43f, 0.50f, 0.005f, 0.005f));
        skull = RiftmawSculpt.Loft("Riftmaw skull sculpt", false, 48, 8, 0.018f,
            new(0f, 0.17f, -0.29f, 0.006f, 0.006f), new(0f, 0.17f, -0.18f, 0.22f, 0.23f),
            new(0f, 0.164f, 0f, 0.31f, 0.255f), new(0f, 0.161f, 0.20f, 0.338f, 0.217f),
            new(0f, 0.149f, 0.36f, 0.302f, 0.155f), new(0f, 0.120f, 0.49f, 0.245f, 0.125f),
            new(0f, 0.099f, 0.66f, 0.23f, 0.093f), new(0f, 0.078f, 0.80f, 0.187f, 0.066f),
            new(0f, 0.075f, 0.855f, 0.004f, 0.004f));
        mandible = RiftmawSculpt.Loft("Riftmaw jaw sculpt", false, 40, 6, 0.011f,
            new(0f, -0.06f, -0.18f, 0.006f, 0.006f), new(0f, -0.07f, -0.07f, 0.25f, 0.119f),
            new(0f, -0.09f, 0.12f, 0.26f, 0.100f), new(0f, -0.09f, 0.31f, 0.223f, 0.077f),
            new(0f, -0.073f, 0.53f, 0.194f, 0.059f), new(0f, -0.060f, 0.68f, 0.15f, 0.047f),
            new(0f, -0.058f, 0.746f, 0.005f, 0.005f));
        forelimb = RiftmawSculpt.Loft("Riftmaw forelimb sculpt", true, 36, 6, 0.022f,
            new(0f, -0.73f, 0.25f, 0.006f, 0.006f), new(0f, -0.64f, 0.26f, 0.17f, 0.155f),
            new(0f, -0.49f, 0.22f, 0.16f, 0.152f), new(0f, -0.33f, 0.12f, 0.22f, 0.18f),
            new(0f, -0.16f, 0.04f, 0.26f, 0.254f), new(0f, 0.05f, -0.01f, 0.30f, 0.277f),
            new(0f, 0.20f, -0.04f, 0.18f, 0.16f), new(0f, 0.25f, -0.02f, 0.004f, 0.004f));
        hindlimb = RiftmawSculpt.Loft("Riftmaw hindlimb sculpt", true, 44, 7, 0.023f,
            new(0f, -1.03f, 0.22f, 0.004f, 0.004f), new(0f, -0.93f, 0.18f, 0.29f, 0.248f),
            new(0f, -0.70f, 0.073f, 0.26f, 0.24f), new(0f, -0.49f, 0f, 0.31f, 0.30f),
            new(0f, -0.30f, 0.05f, 0.43f, 0.40f), new(0f, -0.095f, -0.015f, 0.47f, 0.45f),
            new(0f, 0.14f, -0.07f, 0.40f, 0.40f), new(0f, 0.29f, -0.135f, 0.23f, 0.26f),
            new(0f, 0.36f, -0.15f, 0.008f, 0.008f));
        tail = RiftmawSculpt.Loft("Riftmaw tail sculpt", false, 40, 8, 0.025f,
            new(0f, 0f, 0.27f, 0.004f, 0.004f), new(0f, 0f, 0.095f, 0.46f, 0.44f),
            new(0f, -0.02f, -0.32f, 0.51f, 0.45f), new(0.031f, -0.099f, -0.74f, 0.43f, 0.38f),
            new(0.10f, -0.175f, -1.13f, 0.35f, 0.30f), new(0.21f, -0.242f, -1.62f, 0.28f, 0.245f),
            new(0.34f, -0.278f, -2.08f, 0.22f, 0.19f), new(0.45f, -0.282f, -2.55f, 0.161f, 0.137f),
            new(0.57f, -0.277f, -3.01f, 0.117f, 0.101f), new(0.75f, -0.264f, -3.46f, 0.072f, 0.068f),
            new(0.96f, -0.185f, -3.85f, 0.033f, 0.039f), new(1.05f, -0.16f, -4.01f, 0.003f, 0.003f));
        fang = RiftmawSculpt.Loft("Riftmaw curved fang", true, 14, 4, 0f,
            new(0f, -0.42f, 0f, 0.18f, 0.18f), new(0f, -0.25f, 0f, 0.76f, 0.77f),
            new(0f, 0f, 0f, 0.65f, 0.66f), new(0f, 0.48f, 0.12f, 0.38f, 0.39f),
            new(0f, 0.93f, 0.36f, 0.015f, 0.015f));
    }

    private static void ApplySurface(Material material, (Texture2D color, Texture2D normal) surface, float strength)
    {
        material.SetTexture("_MainTex", surface.color);
        if (material.HasProperty("_NormalTex"))
            material.SetTexture("_NormalTex", surface.normal);
        else if (material.HasProperty("_NormalMap"))
            material.SetTexture("_NormalMap", surface.normal);
        material.SetFloat("_NormalStrength", strength);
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
        var uv = new Vector2[vertices.Count];
        for (int i = 0; i < vertices.Count; i++)
            uv[i] = new Vector2(0.5f + vertices[i].z * 0.48f, 0.5f + vertices[i].y * 0.48f);
        mesh.uv = uv;
        mesh.SetTriangles(indices, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateTangents();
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

    private static Mesh BuildCrystal()
    {
        const int sides = 5;
        const int latitude = 2;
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
        var mesh = new Mesh { name = "Riftmaw crystal" };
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







