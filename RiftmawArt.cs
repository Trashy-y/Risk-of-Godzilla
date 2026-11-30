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
    public Renderer DorsalRenderer;
    public Vector3 TorsoRestPosition;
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

        Torso.localPosition = TorsoRestPosition + new Vector3(0f, height, 0f);
        Torso.localRotation = Quaternion.Euler(torsoPitch, torsoYaw, 0f);
        Head.localRotation = Quaternion.Euler(headPitch, 0f, sway * 2f);
        Jaw.localRotation = Quaternion.Euler(jaw, 0f, 0f);
        Tail.localRotation = Quaternion.Euler(3f * sway, tailYaw * 0.72f, 0f);
        LeftArm.localRotation = Quaternion.Euler(leftArm, 0f, 0f);
        RightArm.localRotation = Quaternion.Euler(rightArm, 0f, 0f);
        LeftLeg.localRotation = Quaternion.Euler(24f * step, 0f, 0f);
        RightLeg.localRotation = Quaternion.Euler(-24f * step, 0f, 0f);

        glow ??= new MaterialPropertyBlock();
        var emission = new Color(0.17f, 0.78f, 1f) * Mathf.Lerp(0.10f, 3.3f, heat * heat);
        DorsalRenderer.GetPropertyBlock(glow);
        glow.SetColor("_EmColor", emission);
        DorsalRenderer.SetPropertyBlock(glow);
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

    internal static RiftmawRig Create(Transform parent) => RiftmawImported.Create(parent);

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

    internal static void ApplySurface(Material material, (Texture2D color, Texture2D normal) surface, float strength)
    {
        material.SetTexture("_MainTex", surface.color);
        if (material.HasProperty("_NormalTex"))
            material.SetTexture("_NormalTex", surface.normal);
        else if (material.HasProperty("_NormalMap"))
            material.SetTexture("_NormalMap", surface.normal);
        material.SetFloat("_NormalStrength", strength);
    }

    internal static Material Material(string name, Color color, Color emission = default)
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

    internal static Transform Node(Transform parent, string name, Vector3 position)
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









