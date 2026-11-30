using RoR2;
using UnityEngine;
using UnityEngine.Rendering;

namespace Riftmaw;

internal enum KaijuAction { Idle, Claw, Bite, Tail, Stomp, Charge, Beam }

public sealed class RiftmawRig : MonoBehaviour
{
    public CharacterBody Body;
    public Transform Torso, Chest, Head, Jaw, LeftArm, RightArm, LeftElbow, RightElbow, Mouth;
    public Transform[] Tail;
    public Transform LeftHip, LeftKnee, LeftAnkle, RightHip, RightKnee, RightAnkle;
    public Renderer DorsalRenderer;
    public Vector3 TorsoRestPosition;
    public LineRenderer Beam, BeamCore;
    private KaijuAction action;
    private bool mirrored;
    private float progress;
    private float progressRate;
    private float gait;
    private float stride;
    private float air;
    private float turn;
    private float landing;
    private float footImpact;
    private float lastFootfall = -1f;
    private float previousVerticalSpeed;
    private bool previouslyGrounded = true;
    private Vector3 previousPosition;
    private Vector3 previousForward;
    private Reactor reactor;
    private RiftmawLeg leftLeg, rightLeg;
    private MaterialPropertyBlock glow;
    private Vector3 previousMove, tailAcceleration;
    private Vector3[] tailAngles, tailMomentum;
    private float[] tailArc;
    private float sweepPhase = 2f;
    private float sweepRate;

    internal void Pose(KaijuAction pose, float amount, float rate = 0f, bool flip = false)
    {
        action = pose;
        progress = amount;
        progressRate = rate;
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
        ShakeEmitter.CreateSimpleShakeEmitter(position, new Wave { amplitude = 0.17f, frequency = 6f },
            0.31f, 32f, true);
    }

    private void Start()
    {
        leftLeg = new RiftmawLeg(transform, LeftHip, LeftKnee, LeftAnkle);
        rightLeg = new RiftmawLeg(transform, RightHip, RightKnee, RightAnkle);
        previousPosition = transform.position;
        previousForward = transform.forward;
        tailAngles = new Vector3[Tail.Length];
        tailMomentum = new Vector3[Tail.Length];
        tailArc = new float[Tail.Length];
        for (int i = 1; i < Tail.Length; i++)
            tailArc[i] = tailArc[i - 1] + Tail[i].localPosition.magnitude;
        float tailLength = tailArc[Tail.Length - 1];
        for (int i = 1; i < Tail.Length; i++)
            tailArc[i] /= tailLength;
        if (Body)
            reactor = Body.GetComponent<Reactor>();
    }

    private void LateUpdate()
    {
        var motor = Body ? Body.characterMotor : null;
        Vector3 velocity = motor ? motor.velocity : Vector3.zero;
        Vector3 move = Vector3.ProjectOnPlane(velocity, Vector3.up);
        float speed = move.magnitude;
        bool grounded = !motor || motor.isGrounded;
        float dt = Time.deltaTime;
        if (dt <= 0f)
            return;
        float motion = 1f - Mathf.Exp(-dt * 11f);
        float response = 1f - Mathf.Exp(-dt * 32f);
        Vector3 position = transform.position;
        Vector3 delta = Vector3.ProjectOnPlane(position - previousPosition, Vector3.up);
        float yaw = Vector3.SignedAngle(previousForward, transform.forward, Vector3.up);
        previousPosition = position;
        previousForward = transform.forward;
        turn = Mathf.Lerp(turn, Mathf.Clamp(yaw / dt / 220f, -1f, 1f), 1f - Mathf.Exp(-dt * 6.5f));
        bool teleported = delta.sqrMagnitude > 4f;
        Vector3 acceleration = teleported ? Vector3.zero : Vector3.ClampMagnitude((move - previousMove) / dt, 22f);
        tailAcceleration = Vector3.Lerp(tailAcceleration, acceleration, 1f - Mathf.Exp(-dt * 8f));
        previousMove = move;
        if (grounded && !previouslyGrounded && !teleported)
        {
            landing = Mathf.InverseLerp(3f, 18f, -previousVerticalSpeed);
            if (Body && landing > 0.32f && action != KaijuAction.Stomp)
                Footfall(Body.footPosition, landing * 1.25f);
        }
        landing *= Mathf.Exp(-dt * 5.8f);
        footImpact *= Mathf.Exp(-dt * 9f);
        previouslyGrounded = grounded;
        previousVerticalSpeed = velocity.y;
        float turningStride = Mathf.Abs(turn) * 0.42f;
        stride = Mathf.Lerp(stride, grounded ? Mathf.Clamp01(speed / 5.25f + turningStride) : 0f, motion);
        air = Mathf.Lerp(air, grounded ? 0f : 1f, motion);
        bool walking = grounded && Body && (speed > 0.28f || Mathf.Abs(yaw) > 25f * dt);
        bool stepping = walking || (grounded && stride > 0.08f);
        if (stepping && !teleported)
        {
            float stepDistance = Mathf.Max(delta.magnitude, Mathf.Abs(yaw) * 0.013f);
            gait = Mathf.Repeat(gait + Mathf.Max(stepDistance / Mathf.Lerp(1.3f, 3.72f, stride),
                !walking ? dt * 0.8f : 0f), 1f);
        }

        float phase = Mathf.Clamp01(progress + Mathf.Max(0f, Time.time - Time.fixedTime) * progressRate);
        float cycle = gait * Mathf.PI * 2f;
        float step = Mathf.Sin(cycle - 0.2f) * stride;
        float shoulder = Mathf.Sin(cycle - 1.12f) * stride;
        float idle = Time.time * 1.18f;
        float breath = Mathf.Sin(idle);
        float height = stride * (-0.142f - 0.037f * Mathf.Cos(cycle * 2f - 0.46f)) +
            breath * 0.017f - 0.075f * footImpact;
        float travel = (0.10f + 0.036f * Mathf.Sin(cycle * 2f - 0.7f)) * stride;
        float lateral = -step * 0.15f;
        var torso = new Vector3(8f * stride + shoulder * 2.5f, shoulder * 9f - turn * 9f, -step * 5f - turn * 6f);
        var head = new Vector3(-5f * stride + breath * 1.4f + 2f * footImpact, -shoulder * 6f + turn * 10f, step * 3.5f);
        var leftArm = new Vector3(-shoulder * 12f + 8f * stride, -step * 5f, -6f * stride);
        var rightArm = new Vector3(shoulder * 12f + 8f * stride, -step * 5f, 6f * stride);
        float leftElbow = -8f - 13f * Mathf.Max(0f, shoulder);
        float rightElbow = -8f + 13f * Mathf.Min(0f, shoulder);
        torso.x += -8f * air + 13f * landing;
        head.x += 5f * air - 9f * landing;
        height += 0.08f * air - 0.22f * landing;
        leftArm.x -= 11f * air;
        rightArm.x -= 11f * air;
        float jaw = Body ? -18f + breath * 1.3f : 0f;
        float tailStrike = 0f;
        float footTravel = 0f;
        float heat = reactor ? reactor.Heat / 100f : 0f;
        float ignition = 0f;

        switch (action)
        {
            case KaijuAction.Claw:
            {
                StrikePhases(phase, 0.24f, 0.42f, 0.62f, out float wind, out float strike);
                float side = mirrored ? -1f : 1f;
                torso.y += side * (24f * wind - 39f * strike);
                torso.x += -7f * wind + 14f * strike;
                head.y -= torso.y * 0.68f;
                travel += -0.08f * wind + 0.18f * strike;
                height -= 0.065f * wind + 0.15f * strike;
                lateral -= side * (0.09f * wind - 0.16f * strike);
                var swipe = new Vector3(-30f * wind - 63f * strike, side * (24f * wind - 36f * strike),
                    side * (-26f * wind + 38f * strike));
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
                StrikePhases(phase, 0.30f, 0.42f, 0.52f, out float open, out float snap);
                torso.x += -11f * open + 17f * snap;
                head.x += -16f * open + 13f * snap;
                jaw += 28f * open - 3f * snap;
                travel += -0.09f * open + 0.19f * snap;
                leftArm.x += 18f * snap;
                rightArm.x += 18f * snap;
                break;
            }
            case KaijuAction.Tail:
            {
                StrikePhases(phase, 0.31f, 0.47f, 0.74f, out float wind, out tailStrike);
                torso.y += 28f * wind - 43f * tailStrike;
                torso.z += -8f * wind + 10f * tailStrike;
                head.y -= torso.y * 0.58f;
                height -= 0.15f * wind + 0.22f * tailStrike;
                lateral += 0.14f * wind - 0.19f * tailStrike;
                leftArm.z -= 19f * tailStrike;
                rightArm.z += 19f * tailStrike;
                break;
            }
            case KaijuAction.Stomp:
            {
                StrikePhases(phase, 0.38f, 0.54f, 0.65f, out float approach, out float impact);
                height += (grounded ? 0.01f : 0.12f) * approach - 0.34f * impact;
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
                float brace = charging ? Ease(0f, 0.65f, phase) : 1f - 0.34f * Ease(0.80f, 1f, phase);
                float kick = charging ? 0f : Pulse(phase, 0.065f, 0.38f);
                float aimUp = Body ? Mathf.Asin(Mathf.Clamp(Body.inputBank.aimDirection.y, -0.72f, 0.8f)) * Mathf.Rad2Deg : 0f;
                torso.x += -7f * brace - 12f * kick;
                head.x += (-aimUp - torso.x) * brace - (charging ? 11f * Pulse(phase, 0.57f, 1f) : 0f);
                jaw = Mathf.Lerp(jaw, 9f, charging ? Ease(0.35f, 1f, phase) : brace);
                height -= 0.105f * brace + 0.065f * kick;
                travel -= 0.10f * brace + 0.10f * kick;
                leftArm.x += 15f * brace;
                rightArm.x += 15f * brace;
                leftElbow -= 12f * brace;
                rightElbow -= 12f * brace;
                ignition = charging ? Ease(0.05f, 1f, phase) : 1f - Ease(0.91f, 1f, phase) * 0.36f;
                break;
            }
        }

        Torso.localPosition = Vector3.Lerp(Torso.localPosition, TorsoRestPosition + new Vector3(lateral, height, travel), response);
        float twistAtHips = action == KaijuAction.Tail ? 0.64f : 0.22f;
        var pelvis = new Vector3(torso.x * 0.36f, torso.y * twistAtHips - step * 4f, torso.z * 0.42f);
        Rotate(Torso, pelvis, 1f - Mathf.Exp(-dt * 24f));
        Quaternion chestPose = Quaternion.Inverse(Torso.localRotation) * Quaternion.Euler(torso);
        Chest.localRotation = Quaternion.Slerp(Chest.localRotation, chestPose, response);
        Rotate(Head, head, response);
        Rotate(Jaw, new Vector3(jaw, 0f, 0f), response);
        Rotate(LeftArm, leftArm, response);
        Rotate(RightArm, rightArm, response);
        Rotate(LeftElbow, new Vector3(leftElbow, 0f, 0f), response);
        Rotate(RightElbow, new Vector3(rightElbow, 0f, 0f), response);

        float tuck = Mathf.Lerp(0.13f, 0.28f, Mathf.InverseLerp(-12f, 9f, velocity.y));
        Vector3 lead = Vector3.ClampMagnitude(move * 0.19f, 0.96f);
        bool leftContact = leftLeg.Plant(gait, stepping, teleported, grounded, lead, yaw, stride, air,
            tuck, footTravel, motion, Body);
        bool rightContact = rightLeg.Plant(Mathf.Repeat(gait + 0.5f, 1f), stepping, teleported, grounded, lead, yaw,
            stride, air, tuck * 0.8f, footTravel, motion, Body);
        if (Body && stride > 0.28f && (leftContact || rightContact))
            Footfall(leftContact ? LeftAnkle.position : RightAnkle.position, stride);

        AnimateTail(dt, phase, cycle, idle, ignition);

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

    private void AnimateTail(float dt, float phase, float cycle, float idle, float ignition)
    {
        if (action == KaijuAction.Tail)
        {
            sweepPhase = phase;
            sweepRate = progressRate;
        }
        else
            sweepPhase = Mathf.Min(2f, sweepPhase + dt * sweepRate);

        Vector3 inertia = transform.InverseTransformDirection(tailAcceleration) / 22f;
        float travelTime = Mathf.Min(dt, 0.06f);
        int steps = Mathf.CeilToInt(travelTime * 120f);
        float stepTime = travelTime / steps;
        for (int i = 0; i < Tail.Length; i++)
        {
            float distance = tailArc[i];
            float wave = Mathf.Sin(cycle - distance * 5f) * stride;
            float breathing = Mathf.Sin(idle - distance * 3.2f);
            float yaw = breathing * 0.75f + wave * Mathf.Lerp(1.2f, 3.6f, distance)
                - turn * Mathf.Lerp(5.3f, 1.35f, distance) + inertia.x * Mathf.Lerp(2.8f, 0.65f, distance);
            float pitch = breathing * 0.36f + wave * 0.8f + air * Mathf.Lerp(2.7f, 0.65f, distance)
                + inertia.z * 1.1f - ignition * 0.8f - landing * 1.8f * Mathf.Sin(distance * 3.8f);
            float roll = -turn * Mathf.Lerp(1.5f, 0.3f, distance);

            float localPhase = sweepPhase - distance * 0.18f;
            StrikePhases(localPhase, 0.28f, 0.46f, 0.66f, out float coil, out float whip);
            float rebound = Pulse(localPhase - 0.66f, 0.13f, 0.37f) * distance;
            // Lead with the hips, then open the hooked end and let it snap back during recovery.
            float baseWeight = 1f - Ease(0f, 0.32f, distance);
            yaw += (24f * baseWeight - 3.8f * distance) * coil
                + (-32f * baseWeight + 11f * Ease(0.08f, 0.82f, distance)) * whip - rebound * 6.3f;
            pitch += 2.3f * coil + (3.1f - distance * 1.65f) * whip - rebound * 1.2f;
            roll += 2.4f * (coil - whip) * (1f - distance);

            Vector3 target = new Vector3(pitch, yaw, roll);
            float frequency = Mathf.Lerp(20f, 10f, distance) + 8f * Mathf.Max(coil, whip);
            float stiffness = frequency * frequency;
            float damping = 2f * frequency * Mathf.Lerp(0.83f, 0.62f, distance);
            for (int stepIndex = 0; stepIndex < steps; stepIndex++)
            {
                tailMomentum[i] += ((target - tailAngles[i]) * stiffness - tailMomentum[i] * damping) * stepTime;
                tailAngles[i] += tailMomentum[i] * stepTime;
            }
            Tail[i].localRotation = Quaternion.Euler(tailAngles[i]);
        }
    }

    private void Footfall(Vector3 position, float strength)
    {
        footImpact = Mathf.Max(footImpact, strength);
        if (Time.time - lastFootfall < 0.20f)
            return;
        lastFootfall = Time.time;
        ShakeEmitter.CreateSimpleShakeEmitter(position, new Wave { amplitude = 0.042f * strength, frequency = 8f },
            0.14f, 18f, true);
    }

    private static float Ease(float from, float to, float value) =>
        Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, value));

    private static float Pulse(float value, float peak, float end) =>
        Ease(0f, peak, value) * (1f - Ease(peak, end, value));

    private static void StrikePhases(float phase, float loaded, float hit, float followThrough,
        out float wind, out float strike)
    {
        float release = Ease(loaded, hit, phase);
        wind = Ease(0f, loaded, phase) * (1f - release);
        strike = release * (1f - 0.27f * Ease(hit, followThrough, phase)) * (1f - Ease(followThrough, 1f, phase));
    }

    private static void Rotate(Transform joint, Vector3 angles, float weight) =>
        joint.localRotation = Quaternion.Slerp(joint.localRotation, Quaternion.Euler(angles), weight);
}

internal sealed class RiftmawLeg
{
    private const float Contact = 0.64f;
    private readonly Transform root, hip, knee, ankle;
    private readonly Vector3 restFoot, restUpper, restLower, kneeBend;
    private readonly float thigh, shin;
    private Vector3 anchor, target, swingStart, touchdown;
    private Quaternion anchorRotation, footRotation, swingRotation, touchdownRotation;
    private bool wasGrounded, wasSwinging;

    internal RiftmawLeg(Transform root, Transform hip, Transform knee, Transform ankle)
    {
        this.root = root;
        this.hip = hip;
        this.knee = knee;
        this.ankle = ankle;
        restFoot = root.InverseTransformPoint(ankle.position);
        restUpper = knee.localPosition;
        restLower = ankle.localPosition;
        thigh = restUpper.magnitude;
        shin = restLower.magnitude;
        Vector3 chain = (restUpper + restLower).normalized;
        kneeBend = Vector3.ProjectOnPlane(restUpper, chain).normalized;
        anchor = target = ankle.position;
        anchorRotation = footRotation = root.rotation;
    }

    internal bool Plant(float phase, bool stepping, bool reset, bool grounded, Vector3 lead, float yaw, float stride,
        float air, float tuck, float lunge, float settle, CharacterBody body)
    {
        Vector3 neutral = root.TransformPoint(restFoot);
        bool swing = grounded && stepping && phase >= Contact;
        bool planted = grounded && wasGrounded && wasSwinging && !swing && stepping && !reset;
        if (!grounded)
        {
            target = root.TransformPoint(restFoot + new Vector3(0f, tuck * air, lunge - 0.14f * air));
            footRotation = root.rotation * Quaternion.Euler(24f * air, 0f, 0f);
        }
        else
        {
            if (!wasGrounded || reset)
            {
                anchor = FindGround(neutral, root.rotation, body, out anchorRotation);
                wasSwinging = false;
            }
            if (swing)
            {
                if (!wasSwinging)
                {
                    swingStart = reset || !wasGrounded ? anchor : target;
                    swingRotation = reset || !wasGrounded ? anchorRotation : footRotation;
                }
                float time = Mathf.InverseLerp(Contact, 1f, phase);
                if (!wasSwinging || time < 0.68f)
                {
                    float anticipatedTurn = Mathf.Clamp(yaw * 6f, -24f, 24f);
                    Quaternion rotation = Quaternion.AngleAxis(anticipatedTurn, Vector3.up) * root.rotation;
                    Vector3 turnLead = Vector3.ProjectOnPlane(rotation * restFoot - root.rotation * restFoot, Vector3.up);
                    touchdown = FindGround(neutral + turnLead * root.lossyScale.x + lead, rotation, body, out touchdownRotation);
                }

                float sweep = Mathf.SmoothStep(0f, 1f, time);
                float lift = Mathf.Sin(time * Mathf.PI) * Mathf.Lerp(0.08f, 0.21f, stride);
                target = Vector3.Lerp(swingStart, touchdown, sweep) + Vector3.up * lift;
                footRotation = Quaternion.Slerp(swingRotation, touchdownRotation, sweep);
                footRotation *= Quaternion.Euler(Mathf.Sin(time * Mathf.PI * 2f) * -17f * stride, 0f, 0f);
            }
            else
            {
                if (wasSwinging && stepping)
                {
                    anchor = touchdown;
                    anchorRotation = touchdownRotation;
                }
                else if (wasSwinging)
                    anchor = FindGround(target, footRotation, body, out anchorRotation);
                if (!stepping)
                {
                    Vector3 restingFoot = FindGround(neutral, root.rotation, body, out Quaternion rotation);
                    anchor = Vector3.Lerp(anchor, restingFoot, settle);
                    anchorRotation = Quaternion.Slerp(anchorRotation, rotation, settle);
                }
                target = anchor;
                footRotation = anchorRotation;
            }
        }

        wasSwinging = swing;
        wasGrounded = grounded;
        Solve(target, footRotation);
        return planted;
    }

    private Vector3 FindGround(Vector3 position, Quaternion rotation, CharacterBody body, out Quaternion foot)
    {
        foot = rotation;
        if (!body)
            return position;

        float ankleHeight = restFoot.y * root.lossyScale.y;
        Vector3 origin = new(position.x, body.footPosition.y + 0.55f, position.z);
        if (!Physics.Raycast(origin, Vector3.down, out var hit, 1.20f, LayerIndex.world.mask, QueryTriggerInteraction.Ignore)
            || hit.normal.y < 0.54f)
            return position;

        Vector3 up = Vector3.RotateTowards(Vector3.up, hit.normal, 0.35f, 0f);
        foot = Quaternion.LookRotation(Vector3.ProjectOnPlane(rotation * Vector3.forward, up), up);
        position.y = hit.point.y + ankleHeight;
        return position;
    }

    private void Solve(Vector3 foot, Quaternion rotation)
    {
        Vector3 reach = hip.parent.InverseTransformPoint(foot) - hip.localPosition;
        Vector3 axis = reach.normalized;
        if (axis.sqrMagnitude < 0.5f)
            axis = Vector3.down;
        float distance = Mathf.Clamp(reach.magnitude, Mathf.Abs(thigh - shin) + 0.002f, thigh + shin - 0.004f);
        float along = (thigh * thigh + distance * distance - shin * shin) / (2f * distance);
        float bend = Mathf.Sqrt(Mathf.Max(0f, thigh * thigh - along * along));
        Vector3 pole = Vector3.ProjectOnPlane(kneeBend, axis).normalized;
        Vector3 upper = axis * along + pole * bend;
        Vector3 lower = axis * distance - upper;
        hip.localRotation = Quaternion.FromToRotation(restUpper, upper);
        knee.localRotation = Quaternion.FromToRotation(restLower, Quaternion.Inverse(hip.localRotation) * lower);
        ankle.localRotation = Quaternion.Inverse(knee.rotation) * rotation;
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

    internal static RiftmawRig Create(Transform parent) => RiftmawModel.Create(parent);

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

