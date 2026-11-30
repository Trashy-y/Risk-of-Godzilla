using RoR2;
using UnityEngine;
using UnityEngine.Rendering;

namespace Riftmaw;

internal enum KaijuAction { Idle, Claw, Bite, Tail, Stomp, Charge, Beam }

public sealed class RiftmawRig : MonoBehaviour
{
    public CharacterBody Body;
    public Transform Torso, Head, Jaw, LeftArm, RightArm, LeftElbow, RightElbow, Mouth;
    public Transform[] Tail;
    public Transform LeftHip, LeftKnee, LeftAnkle, RightHip, RightKnee, RightAnkle;
    public Renderer DorsalRenderer;
    public Vector3 TorsoRestPosition;
    public LineRenderer Beam, BeamCore;
    private KaijuAction action;
    private bool mirrored;
    private float progress;
    private float gait;
    private float stride;
    private float air;
    private Reactor reactor;
    private RiftmawLeg leftLeg, rightLeg;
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

    private void Start()
    {
        leftLeg = new RiftmawLeg(transform, LeftHip, LeftKnee, LeftAnkle);
        rightLeg = new RiftmawLeg(transform, RightHip, RightKnee, RightAnkle);
        if (Body)
            reactor = Body.GetComponent<Reactor>();
    }

    private void LateUpdate()
    {
        var motor = Body ? Body.characterMotor : null;
        Vector3 velocity = motor ? transform.InverseTransformDirection(motor.velocity) : Vector3.zero;
        float speed = new Vector2(velocity.x, velocity.z).magnitude;
        bool grounded = !motor || motor.isGrounded;
        float motion = 1f - Mathf.Exp(-Time.deltaTime * 10f);
        float response = 1f - Mathf.Exp(-Time.deltaTime * 39f);
        stride = Mathf.Lerp(stride, grounded ? Mathf.Clamp01(speed / 5.25f) : 0f, motion);
        air = Mathf.Lerp(air, grounded ? 0f : 1f, motion);
        float cycleDistance = Mathf.Lerp(1.05f, 3.1f, stride);
        gait = Mathf.Repeat(gait + Time.deltaTime * Mathf.Min(2.35f, speed / cycleDistance), 1f);
        float cycle = gait * Mathf.PI * 2f;
        float step = Mathf.Sin(cycle) * stride;
        float idle = Time.time * 1.45f;
        float breath = Mathf.Sin(idle);
        float height = stride * (-0.065f - 0.035f * Mathf.Cos(cycle * 2f)) + breath * 0.018f;
        float travel = -0.045f * stride;
        var torso = new Vector3(6f * stride, step * 4.8f, step * 3.5f);
        var head = new Vector3(-2f * stride + breath * 1.4f, -step * 3.2f, -step * 2.8f);
        var leftArm = new Vector3(-step * 11f, 0f, -stride * 3f);
        var rightArm = new Vector3(step * 11f, 0f, stride * 3f);
        float leftElbow = -4f - 7f * Mathf.Max(0f, step);
        float rightElbow = -4f + 7f * Mathf.Min(0f, step);
        float jaw = 1.5f + breath;
        float tailStrike = 0f;
        float footTravel = 0f;
        float heat = reactor ? reactor.Heat / 100f : 0f;
        float ignition = 0f;

        switch (action)
        {
            case KaijuAction.Claw:
            {
                float wind = Pulse(progress, 0.19f, 0.42f);
                float strike = Pulse(progress, 0.42f, 0.95f);
                float side = mirrored ? -1f : 1f;
                torso.y += side * (24f * wind - 39f * strike);
                torso.x += -7f * wind + 14f * strike;
                head.y -= torso.y * 0.68f;
                travel += -0.08f * wind + 0.18f * strike;
                height += 0.04f * wind - 0.08f * strike;
                var swipe = new Vector3(-48f * wind - 36f * strike, side * (14f * wind - 26f * strike),
                    side * (-29f * wind + 42f * strike));
                if (mirrored)
                {
                    rightArm += swipe;
                    rightElbow -= 43f * wind + 10f * strike;
                    leftArm.x += 15f * strike;
                }
                else
                {
                    leftArm += swipe;
                    leftElbow -= 43f * wind + 10f * strike;
                    rightArm.x += 15f * strike;
                }
                break;
            }
            case KaijuAction.Bite:
            {
                float open = Pulse(progress, 0.27f, 0.43f);
                float snap = Pulse(progress, 0.42f, 0.96f);
                torso.x += -11f * open + 17f * snap;
                head.x += -16f * open + 13f * snap;
                jaw += 28f * open;
                travel += -0.09f * open + 0.19f * snap;
                leftArm.x += 18f * snap;
                rightArm.x += 18f * snap;
                break;
            }
            case KaijuAction.Tail:
            {
                float wind = Pulse(progress, 0.23f, 0.47f);
                tailStrike = Pulse(progress, 0.47f, 1f);
                torso.y += 28f * wind - 43f * tailStrike;
                torso.z += -8f * wind + 10f * tailStrike;
                head.y -= torso.y * 0.58f;
                height -= 0.12f * Mathf.Max(wind, tailStrike);
                leftArm.z -= 19f * tailStrike;
                rightArm.z += 19f * tailStrike;
                break;
            }
            case KaijuAction.Stomp:
            {
                float approach = Ease(0f, 0.37f, progress) * (1f - Ease(0.39f, 0.50f, progress));
                float impact = Pulse(progress, 0.53f, 1f);
                height += (grounded ? 0.04f : 0.14f) * approach - 0.27f * impact;
                torso.x += -10f * approach + 24f * impact;
                head.x -= 16f * impact;
                leftArm.x += 31f * approach - 15f * impact;
                rightArm.x += 31f * approach - 15f * impact;
                footTravel = 0.15f * approach;
                break;
            }
            case KaijuAction.Charge:
            case KaijuAction.Beam:
            {
                bool charging = action == KaijuAction.Charge;
                float brace = charging ? Ease(0f, 0.65f, progress) : 1f;
                float kick = charging ? 0f : 1f - Ease(0f, 0.23f, progress);
                float aimUp = Body ? Mathf.Asin(Mathf.Clamp(Body.inputBank.aimDirection.y, -0.72f, 0.8f)) * Mathf.Rad2Deg : 0f;
                torso.x += -7f * brace - 12f * kick;
                head.x += (-aimUp - torso.x) * brace - (charging ? 11f * Pulse(progress, 0.57f, 1f) : 0f);
                jaw = Mathf.Lerp(jaw, 32f, charging ? Ease(0.35f, 1f, progress) : 1f);
                height -= 0.105f * brace + 0.065f * kick;
                travel -= 0.10f * brace + 0.10f * kick;
                leftArm.x += 15f * brace;
                rightArm.x += 15f * brace;
                leftElbow -= 12f * brace;
                rightElbow -= 12f * brace;
                ignition = charging ? Ease(0.05f, 1f, progress) : 1f;
                break;
            }
        }

        Torso.localPosition = Vector3.Lerp(Torso.localPosition, TorsoRestPosition + new Vector3(0f, height, travel), response);
        Rotate(Torso, torso, response);
        Rotate(Head, head, response);
        Rotate(Jaw, new Vector3(jaw, 0f, 0f), response);
        Rotate(LeftArm, leftArm, response);
        Rotate(RightArm, rightArm, response);
        Rotate(LeftElbow, new Vector3(leftElbow, 0f, 0f), response);
        Rotate(RightElbow, new Vector3(rightElbow, 0f, 0f), response);

        float direction = velocity.z < -0.45f ? -1f : 1f;
        float tuck = Mathf.Lerp(0.13f, 0.28f, Mathf.InverseLerp(-12f, 9f, velocity.y));
        leftLeg.Plant(gait, stride, direction, air, tuck, footTravel, response);
        rightLeg.Plant(Mathf.Repeat(gait + 0.5f, 1f), stride, direction, air, tuck * 0.8f, footTravel, response);

        for (int i = 0; i < Tail.Length; i++)
        {
            float wave = Mathf.Sin(idle + cycle * 0.18f - i * 0.79f);
            float tailYaw = wave * (1.5f + 2.1f * stride);
            if (action == KaijuAction.Tail)
            {
                float phase = progress - i * 0.033f;
                tailYaw += (i == 0 ? 17f : 9f) * Pulse(phase, 0.25f, 0.48f);
                tailYaw -= (i == 0 ? 26f : 15f) * Pulse(phase, 0.49f, 0.88f);
            }
            Rotate(Tail[i], new Vector3(wave * 1.2f - 3f * ignition + 2f * tailStrike, tailYaw, 0f), response);
        }

        glow ??= new MaterialPropertyBlock();
        float brightness = Mathf.Lerp(0.025f, 2.9f, Mathf.Max(heat * heat, ignition));
        DorsalRenderer.GetPropertyBlock(glow);
        glow.SetColor("_EmColor", new Color(0.12f, 0.64f, 1f) * brightness);
        DorsalRenderer.SetPropertyBlock(glow);
        if (Beam.enabled)
        {
            Beam.SetPosition(0, Mouth.position);
            BeamCore.SetPosition(0, Mouth.position);
        }
    }

    private static float Ease(float from, float to, float value) =>
        Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, value));

    private static float Pulse(float value, float peak, float end) =>
        Ease(0f, peak, value) * (1f - Ease(peak, end, value));

    private static void Rotate(Transform joint, Vector3 angles, float weight) =>
        joint.localRotation = Quaternion.Slerp(joint.localRotation, Quaternion.Euler(angles), weight);
}

internal sealed class RiftmawLeg
{
    private readonly Transform root, hip, knee, ankle;
    private readonly Vector3 restFoot;
    private readonly float thigh, shin, thighAngle, shinAngle;

    internal RiftmawLeg(Transform root, Transform hip, Transform knee, Transform ankle)
    {
        this.root = root;
        this.hip = hip;
        this.knee = knee;
        this.ankle = ankle;
        restFoot = root.InverseTransformPoint(ankle.position);
        Vector2 upper = Plane(knee.localPosition);
        Vector2 lower = Plane(ankle.localPosition);
        thigh = upper.magnitude;
        shin = lower.magnitude;
        thighAngle = Angle(upper);
        shinAngle = Angle(lower);
    }

    internal void Plant(float phase, float stride, float direction, float air, float tuck, float lunge, float response)
    {
        const float contact = 0.60f;
        const float reach = 0.57f;
        float swing = Mathf.InverseLerp(contact, 1f, phase);
        float foreAft = phase < contact ? Mathf.Lerp(reach, -reach, phase / contact) :
            Mathf.SmoothStep(-reach, reach, swing);
        float lift = Mathf.Sin(swing * Mathf.PI);
        Vector3 target = restFoot + new Vector3(0f, lift * 0.20f * stride + tuck * air,
            foreAft * stride * direction + lunge - air * 0.12f);
        Vector3 local = hip.parent.InverseTransformPoint(root.TransformPoint(target)) - hip.localPosition;
        Vector2 aim = Plane(local);
        float distance = Mathf.Clamp(aim.magnitude, Mathf.Abs(thigh - shin) + 0.001f, thigh + shin - 0.001f);
        float line = Angle(aim);
        float offset = Mathf.Acos(Mathf.Clamp((thigh * thigh + distance * distance - shin * shin) /
            (2f * thigh * distance), -1f, 1f)) * Mathf.Rad2Deg;
        float upper = line - offset;
        Vector2 kneePoint = new Vector2(-Mathf.Cos(upper * Mathf.Deg2Rad), -Mathf.Sin(upper * Mathf.Deg2Rad)) * thigh;
        float lower = Angle(aim.normalized * distance - kneePoint);
        float hipPitch = upper - thighAngle;
        float kneePitch = lower - shinAngle - hipPitch;
        hip.localRotation = Rotate(hip.localRotation, hipPitch, response);
        knee.localRotation = Rotate(knee.localRotation, kneePitch, response);
        Quaternion foot = Quaternion.Euler(12f * lift * stride + 18f * air, 0f, 0f);
        Quaternion parent = Quaternion.Inverse(root.rotation) * knee.rotation;
        ankle.localRotation = Quaternion.Slerp(ankle.localRotation, Quaternion.Inverse(parent) * foot, response);
    }

    private static Vector2 Plane(Vector3 v) => new(v.y, v.z);
    private static float Angle(Vector2 v) => Mathf.Atan2(-v.y, -v.x) * Mathf.Rad2Deg;
    private static Quaternion Rotate(Quaternion previous, float pitch, float response) =>
        Quaternion.Slerp(previous, Quaternion.Euler(pitch, 0f, 0f), response);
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
