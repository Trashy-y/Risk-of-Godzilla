using RoR2;
using UnityEngine;
using UnityEngine.Rendering;

namespace Riftmaw;

internal enum KaijuAction { Idle, Claw, Bite, Tail, Stomp, Charge, Beam, Blast, Dropkick }

public sealed class RiftmawRig : MonoBehaviour
{
    internal const float ClosedJaw = -15.75f;
    public CharacterBody Body;
    public Transform Torso, Chest, Head, Jaw, LeftArm, RightArm, LeftElbow, RightElbow, Mouth;
    public Transform[] Tail;
    public Vector3 TailTipOffset;
    public Transform LeftHip, LeftKnee, LeftAnkle, RightHip, RightKnee, RightAnkle;
    public Renderer[] DorsalRenderers;
    [SerializeField] internal SkinnedMeshRenderer FaceRenderer;
    public Vector3 TorsoRestPosition;
    private Vector3 headRestPosition;
    private KaijuAction action;
    private bool mirrored;
    private float biteLift;
    private float progress;
    private float progressRate;
    private float gait;
    private float stride;
    private float run;
    private float reachDrop, reachDropSpeed, dropTarget;
    private Vector3 strideVector;
    private float sidestep, incline;
    private Vector3 torsoOffset;
    private float air;
    private float turn;
    private float landing;
    private float launch, landSink, landHead;
    internal const float WalkLead = 0.03f;
    private float contactAge = 1f, contactForce;
    private float hurt, hurtSnap, hurtLag, hurtFront, hurtSide, lastVitality = -1f;
    private const float RoarLength = 3f, FirstRoar = 7.5f;
    private float stillTime, rest, roarTime = -1f, nextRoar = FirstRoar, nextLook;
    private bool roarVoiced;
    private Vector2 look, lookTarget;
    private bool dying, deathCried, deathLanded;
    private float deathTime, deathSide = 1f;
    private Quaternion rootRest = Quaternion.identity;
    private const float FallStart = 1.0f, FallLength = 0.85f;
    private bool entranceSeen;
    private float entranceTime = -1f;
    private EntityStateMachine bodyMachine;
    private const float EntranceRoar = 1.25f;
    private float footImpact, impactDip;
    private float neckSettle;
    private float lastFootfall = -1f;
    private float previousVerticalSpeed;
    // The fastest fall since leaving the ground: the motor zeroes the vertical speed a frame before it reports
    // grounded, so the last frame's speed alone would read every landing as soft.
    private float fallSpeed;
    private bool previouslyGrounded = true;
    private Vector3 previousPosition;
    private Vector3 previousForward;
    private Reactor reactor;
    private RiftmawLeg leftLeg, rightLeg;
    private MaterialPropertyBlock glow;
    private static readonly int EmissionColor = Shader.PropertyToID("_EmColor");
    private static readonly Color ReactorBlue = new(0.045f, 0.36f, 1f);
    private static readonly Color ChargedCyan = new(0.33f, 0.86f, 1f);
    private static readonly Color BreathWhite = new(0.90f, 0.95f, 1f);
    private static readonly Color KingBlue = new(0.08f, 0.34f, 1f);
    private static readonly Color KingCyan = new(0.23f, 0.71f, 1f);
    private static readonly Color EvolvedMagenta = new(1f, 0.07f, 0.43f);
    private static readonly Color EvolvedPink = new(1f, 0.38f, 0.73f);
    private Light dorsalLight;
    private float dorsalAfterglow;
    private bool whiteDorsalCharge;
    private Vector3 previousMove, tailAcceleration;
    private Quaternion[] tailRestFrames;
    private Vector3[] tailPivots, tailDirections, tailEndpoints;
    private float[] tailLengths, tailYaw, tailYawVelocity, tailPitch;
    private float[] tailArc;
    private float[] tailSway, tailSwayVelocity, tailPitchVelocity;
    private float tailKick;
    private float sweepPhase = 2f;
    private float sweepRate;
    private float lastTailDust = -1f;
    private bool tailInPosition;
    private RiftmawBreathFx breathFx;
    private RiftmawFlameBreath flameBreath;
    private SkywardBreathEffect skywardFx;
    private Vector3 beamTarget, beamNormal;
    private float beamHeat;
    private bool beamReady;
    private bool skywardBreath;
    private bool aimedBreath;
    private bool blastPose;
    private float blastPower = 1f;
    internal SkinnedMeshRenderer HideRenderer;
    private GodzillaSkin Skin => RiftmawModel.SkinFor(DorsalRenderers[0]);

    internal void Pose(KaijuAction pose, float amount, float rate = 0f, bool flip = false, float lift = 0f)
    {
        action = pose;
        progress = amount;
        progressRate = rate;
        mirrored = flip;
        biteLift = lift;
    }

    internal void ClearAction()
    {
        action = KaijuAction.Idle;
        beamReady = false;
        skywardBreath = false;
        aimedBreath = false;
        blastPose = false;
        breathFx?.Hide();
        flameBreath?.Hide();
        skywardFx?.Hide();
    }

    internal void SetBreathMode(bool skyward)
    {
        skywardBreath = skyward;
        aimedBreath = !skyward;
        if (skyward)
            flameBreath?.Hide();
        else
            breathFx?.Hide();
    }

    // The Atomic Blast has its own wind-up and recoil instead of the breath's aimed stance.
    internal void SetBlastMode(bool full, float heat)
    {
        blastPose = true;
        // A fuller Reactor gives a bigger wind-up and a harder recoil; 100% Heat goes furthest.
        blastPower = full ? 1.35f : Mathf.Lerp(0.75f, 1.15f, heat);
    }

    internal void PoseJaw(float angle, float response)
    {
        Rotate(Jaw, new Vector3(angle, 0f, 0f), response);
        float closed = 1f - Ease(ClosedJaw, -5f, Mathf.DeltaAngle(0f, Jaw.localEulerAngles.x));
        if (FaceRenderer)
            FaceRenderer.SetBlendShapeWeight(0, 100f * closed);
    }

    internal void DrawBeam(Vector3 target, Vector3 hitNormal, float heat)
    {
        beamTarget = target;
        beamNormal = hitNormal;
        beamHeat = heat;
        beamReady = true;
    }

    // Driven by combat events, separate from camera shake and incoming damage.
    internal void BraceOnContact(float force)
    {
        contactAge = 0f;
        contactForce = force;
    }

    internal void AttackImpact(float strength)
    {
        ShakeEmitter.CreateSimpleShakeEmitter(transform.position + Vector3.up,
            new Wave { amplitude = strength, frequency = Mathf.Lerp(7.5f, 4.8f, strength / 0.22f) },
            Mathf.Lerp(0.14f, 0.25f, strength / 0.22f), 24f, true);
    }

    internal void Shockwave(Vector3 position, float radius, float rise = 0f)
    {
        BraceOnContact(1f);
        var impact = new GameObject("Riftmaw Stomp");
        Quaternion orientation = RiftmawArt.DustAt(position, RiftmawArt.SlamDust, 1.28f, out Vector3 surface);
        impact.transform.SetPositionAndRotation(surface, orientation);
        var wave = impact.AddComponent<StompRing>();
        wave.Main = MakeRing("Pressure front", new Color(0.87f, 0.95f, 0.77f), 0.29f);
        wave.Echo = MakeRing("Ground tremor", new Color(0.67f, 0.69f, 0.47f), 0.17f);
        wave.Radius = radius;
        if (rise > 0f)
        {
            // Pressure rings climb off the ground and narrow as they rise: the blow travelling up as well as out.
            wave.Rise = MakeRing("Rising front", new Color(0.92f, 1f, 0.82f), 0.26f);
            wave.RiseEcho = MakeRing("Rising echo", new Color(0.72f, 0.8f, 0.55f), 0.18f);
            wave.Height = rise;
        }
        Util.PlaySound("Play_parent_attack1_slam", gameObject);
        Util.PlaySound("Play_grandParent_attack1_boulderLarge_impact", gameObject);
        // A hard jolt on contact, then a long low rumble rolling out with the ring.
        ShakeEmitter.CreateSimpleShakeEmitter(surface, new Wave { amplitude = 0.55f, frequency = 9f },
            0.22f, 42f, true);
        ShakeEmitter.CreateSimpleShakeEmitter(surface, new Wave { amplitude = 0.26f, frequency = 3.6f },
            0.75f, 52f, true);
        // Dust kicks up around both feet and the tail slaps down with the blow.
        BraceDust(false, 1.05f);
        BraceDust(true, 1.25f);
        tailKick = Mathf.Max(tailKick, 1.5f);

        LineRenderer MakeRing(string name, Color color, float width)
        {
            var ring = RiftmawArt.Line(impact.transform, name, color, width);
            ring.loop = true;
            ring.useWorldSpace = false;
            ring.positionCount = 52;
            return ring;
        }
    }

    private RiftmawTrails trails;
    private float nextTailDust;

    // A burst of the game's own impact flash where a blow lands, sized to the hit.
    internal static void ImpactFlash(GameObject effect, Vector3 position, Vector3 facing, float scale)
    {
        if (effect)
            EffectManager.SpawnEffect(effect, new EffectData
            {
                origin = position,
                rotation = Util.QuaternionSafeLookRotation(facing),
                scale = scale
            }, false);
    }

    internal void BraceDust(bool right, float scale)
    {
        if (Body && Body.characterMotor && Body.characterMotor.isGrounded)
            RiftmawArt.DustAt(right ? RightAnkle.position : LeftAnkle.position, RiftmawArt.FootDust, scale, out _);
    }

    internal void AtomicDetonation(Vector3 point, Vector3 normal, float radius, float heat, bool fullHeat, TeamIndex team)
    {
        var burst = new GameObject("Godzilla Atomic Blast");
        burst.transform.position = point + normal * 0.22f;
        Vector3 waveOrigin = burst.transform.position;
        if (Physics.Raycast(point + Vector3.up * 1.1f, Vector3.down, out var ground, 7f,
            LayerIndex.world.mask, QueryTriggerInteraction.Ignore))
        {
            waveOrigin = ground.point;
            RiftmawArt.DustAt(ground.point, RiftmawArt.SlamDust, fullHeat ? 4.8f : Mathf.Lerp(1.6f, 2.7f, heat), out _);
        }
        burst.AddComponent<AtomicBlastEffect>().Begin(radius, heat, fullHeat, waveOrigin, team, Skin);
        Util.PlaySound("Play_grandParent_attack1_boulderLarge_impact", burst);
        Util.PlaySound("Play_titanboss_R_laser_shoot", gameObject);
        BraceOnContact(fullHeat ? 1f : 0.7f);
        AttackImpact(fullHeat ? 0.27f : Mathf.Lerp(0.12f, 0.24f, heat));
        ShakeEmitter.CreateSimpleShakeEmitter(point, new Wave { amplitude = fullHeat ? 0.52f : Mathf.Lerp(0.14f, 0.36f, heat), frequency = 3.9f },
            fullHeat ? 0.78f : Mathf.Lerp(0.3f, 0.55f, heat), radius * 2.8f, true);
    }

    // The character select display has no body: he makes his entrance, crouch to roar, every time he is picked.
    private void OnEnable()
    {
        if (Body)
            return;
        entranceSeen = true;
        entranceTime = 0f;
        roarTime = -1f;
    }

    private void Start()
    {
        headRestPosition = Head.localPosition;
        rootRest = transform.localRotation;
        leftLeg = new RiftmawLeg(transform, LeftHip, LeftKnee, LeftAnkle, RightAnkle);
        rightLeg = new RiftmawLeg(transform, RightHip, RightKnee, RightAnkle, LeftAnkle);
        previousPosition = transform.position;
        previousForward = transform.forward;
        tailRestFrames = new Quaternion[Tail.Length];
        tailPivots = new Vector3[Tail.Length];
        tailDirections = new Vector3[Tail.Length];
        tailEndpoints = new Vector3[Tail.Length];
        tailLengths = new float[Tail.Length];
        tailYaw = new float[Tail.Length];
        tailYawVelocity = new float[Tail.Length];
        tailPitch = new float[Tail.Length];
        tailArc = new float[Tail.Length];
        tailSway = new float[Tail.Length];
        tailSwayVelocity = new float[Tail.Length];
        tailPitchVelocity = new float[Tail.Length];
        float tailLength = 0f;
        Vector3 previousDirection = Vector3.zero;
        for (int i = 0; i < Tail.Length; i++)
        {
            Vector3 segment = i + 1 < Tail.Length ? Tail[i + 1].localPosition : TailTipOffset;
            tailArc[i] = tailLength;
            tailLengths[i] = segment.magnitude;
            Vector3 direction = segment / tailLengths[i];
            tailRestFrames[i] = Quaternion.Inverse(Quaternion.LookRotation(previousDirection + direction, Vector3.up));
            previousDirection = direction;
            tailLength += tailLengths[i];
        }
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
        if (!dying && Body && Body.healthComponent && !Body.healthComponent.alive)
        {
            dying = true;
            deathTime = 0f;
            deathSide = UnityEngine.Random.value < 0.5f ? -1f : 1f;
            ClearAction();
        }
        if (dying)
            deathTime += dt;
        // The first time he stands on his own (out of the drop pod or the teleporter), he makes an entrance.
        if (!entranceSeen && Body && !dying)
        {
            bodyMachine ??= EntityStateMachine.FindByCustomName(Body.gameObject, "Body");
            if (bodyMachine && bodyMachine.state is EntityStates.GenericCharacterMain && grounded)
            {
                entranceSeen = true;
                entranceTime = 0f;
            }
        }
        float motion = 1f - Mathf.Exp(-dt * 11f);
        float response = 1f - Mathf.Exp(-dt * 32f);
        Vector3 position = transform.position;
        Vector3 delta = Vector3.ProjectOnPlane(position - previousPosition, Vector3.up);
        float yaw = Vector3.SignedAngle(previousForward, transform.forward, Vector3.up);
        previousPosition = position;
        previousForward = transform.forward;
        turn = Mathf.Lerp(turn, Mathf.Clamp(yaw / dt / 220f, -1f, 1f), 1f - Mathf.Exp(-dt * 5.5f));
        bool teleported = delta.sqrMagnitude > 4f;
        Vector3 acceleration = teleported ? Vector3.zero : Vector3.ClampMagnitude((move - previousMove) / dt, 22f);
        tailAcceleration = Vector3.Lerp(tailAcceleration, acceleration, 1f - Mathf.Exp(-dt * 8f));
        previousMove = move;
        if (grounded && !previouslyGrounded && !teleported)
        {
            landing = Mathf.InverseLerp(3f, 18f, fallSpeed);
            tailKick = Mathf.Max(tailKick, 0.4f + landing);
            if (Body && landing > 0.32f && action != KaijuAction.Stomp)
            {
                Footfall(Body.footPosition, landing * 1.25f);
                // Both feet blast dust out on a real drop, and a long fall flattens a ring of it.
                RiftmawArt.DustAt(LeftAnkle.position, RiftmawArt.FootDust, Mathf.Lerp(0.8f, 1.5f, landing), out _);
                RiftmawArt.DustAt(RightAnkle.position, RiftmawArt.FootDust, Mathf.Lerp(0.8f, 1.5f, landing), out _);
                if (landing > 0.85f)
                {
                    RiftmawArt.DustAt(Body.footPosition, RiftmawArt.SlamDust, Mathf.Lerp(0.9f, 1.8f, landing), out _);
                    Util.PlaySound("Play_parent_attack1_slam", gameObject);
                    ShakeEmitter.CreateSimpleShakeEmitter(Body.footPosition,
                        new Wave { amplitude = 0.22f * landing, frequency = 3.2f }, 0.55f, 40f, true);
                }
            }
        }
        // Leaving the ground going up (or a mid-air jump) pushes off; it fades over the first part of the leap.
        bool jumped = !teleported && velocity.y > 4f
            && ((!grounded && previouslyGrounded) || (!grounded && velocity.y - previousVerticalSpeed > 6f));
        if (jumped)
            launch = 1f;
        launch *= Mathf.Exp(-dt * 4.2f);
        if (grounded && !previouslyGrounded && !teleported && landing > 0.45f && Body && action != KaijuAction.Stomp)
            AttackImpact(0.06f + 0.12f * landing);
        landing *= Mathf.Exp(-dt * 4.4f);
        // The body sinks into a landing over a few frames, and the head dips a beat after it.
        landSink = Mathf.Lerp(landSink, landing, 1f - Mathf.Exp(-dt * 26f));
        landHead = Mathf.Lerp(landHead, landSink, 1f - Mathf.Exp(-dt * 8f));
        // Health and shield lost since last frame (barrier decays on its own, so it is left out).
        var healthComponent = Body ? Body.healthComponent : null;
        float vitality = healthComponent ? healthComponent.health + healthComponent.shield : 0f;
        if (healthComponent && healthComponent.alive && lastVitality > 0f && !teleported)
        {
            float lost = (lastVitality - vitality) / Mathf.Max(1f, healthComponent.fullCombinedHealth);
            // Chip damage and damage over time barely register; a tenth of the health bar is a full flinch.
            float strength = lost > 0.004f ? Mathf.Clamp01(0.2f + lost * 8f) : 0f;
            if (strength > 0f && strength > hurt * 0.6f)
            {
                GameObject attacker = healthComponent.lastHitAttacker;
                Vector3 from = attacker && attacker != Body.gameObject
                    ? Vector3.ProjectOnPlane(attacker.transform.position - position, Vector3.up) : Vector3.zero;
                Vector3 local = from.sqrMagnitude > 0.01f ? transform.InverseTransformDirection(from.normalized) : Vector3.forward;
                hurtFront = local.z;
                hurtSide = local.x;
                hurt = Mathf.Max(hurt, strength);
                tailKick = Mathf.Max(tailKick, 0.6f * strength);
                if (lost > 0.06f)
                    AttackImpact(Mathf.Min(0.2f, 0.05f + 0.6f * lost));
            }
        }
        lastVitality = vitality;
        hurt *= Mathf.Exp(-dt * 5.5f);
        hurtSnap = Mathf.Lerp(hurtSnap, hurt, 1f - Mathf.Exp(-dt * 34f));
        hurtLag = Mathf.Lerp(hurtLag, hurtSnap, 1f - Mathf.Exp(-dt * 10f));
        footImpact *= Mathf.Exp(-dt * 10f);
        // The body sinks into each footfall over a few frames instead of snapping down in one.
        impactDip = Mathf.Lerp(impactDip, footImpact, 1f - Mathf.Exp(-dt * 16f));
        neckSettle = Mathf.Lerp(neckSettle, impactDip, 1f - Mathf.Exp(-dt * 7f));
        previouslyGrounded = grounded;
        previousVerticalSpeed = velocity.y;
        fallSpeed = grounded ? 0f : Mathf.Max(fallSpeed, -velocity.y);
        float pace = grounded ? speed / RiftmawContent.BaseMoveSpeed : 0f;
        float turningStride = Mathf.Abs(turn) * 0.32f;
        stride = Mathf.Lerp(stride, grounded ? Mathf.Clamp01(pace + turningStride) : 0f, motion);
        run = Mathf.Lerp(run, Mathf.InverseLerp(1.08f, 1.5f, pace), motion);
        air = Mathf.Lerp(air, grounded ? 0f : 1f, motion);
        bool walking = grounded && Body && (speed > 0.28f || Mathf.Abs(yaw) > 25f * dt);
        bool stepping = walking || (grounded && stride > 0.08f);

        // Step length comes from the real leg length so every planted foot stays within reach of its hip.
        // Each foot stays down for `duty` of the cycle and sweeps about one leg length under the body at full pace.
        // A longer sweep pulls the hips down to keep the planted foot in reach, which folds the swinging leg
        // up to belly height.
        float legLength = Mathf.Min(leftLeg.Length, rightLeg.Length) * transform.lossyScale.y;
        // Sidesteps are short shuffles: a full stride across the body would carry each planted foot over to
        // the other side and tangle the legs.
        float sideways = speed > 0.05f ? Mathf.Abs(Vector3.Dot(move / speed, transform.right)) : 0f;
        sidestep = Mathf.Lerp(sidestep, sideways, motion);
        // Limit the stance sweep to the leg's reach. At walk speed the feet
        // share the load for 6% of the cycle, split between the two landings.
        float duty = Mathf.Lerp(0.53f, 0.46f, run);
        float sweepLength = Mathf.Lerp(0.48f, 1.30f, stride) * Mathf.Lerp(1f, 1.05f, run);
        // The slope along travel determines how much height a stride must cover.
        // Traversing across a hillside should keep the ordinary walking cadence.
        float grade = 0f;
        if (walking && speed > 0.28f && Physics.Raycast(Body.footPosition + Vector3.up * legLength,
            Vector3.down, out var surface, 2f * legLength, LayerIndex.world.mask, QueryTriggerInteraction.Ignore))
            grade = -Vector3.Dot(surface.normal, move / speed) / Mathf.Max(0.5f, surface.normal.y);
        incline = Mathf.Lerp(incline, grade, 1f - Mathf.Exp(-dt * 16f));
        float hill = Ease(0.12f, 0.62f, Mathf.Abs(incline));
        float strideDistance = legLength * sweepLength / duty * Mathf.Lerp(1f, 0.45f, sidestep)
            * (1f - 0.24f * hill);
        if (stepping && !teleported)
        {
            float stepDistance = Mathf.Max(delta.magnitude, Mathf.Abs(yaw) * 0.010f);
            gait = Mathf.Repeat(gait + Mathf.Max(stepDistance / strideDistance,
                !walking ? dt * 0.95f : 0f), 1f);
        }

        float phase = Mathf.Clamp01(progress + Mathf.Max(0f, Time.time - Time.fixedTime) * progressRate);
        float cycle = gait * Mathf.PI * 2f;
        float attackBlend = action switch
        {
            KaijuAction.Idle => 0f,
            KaijuAction.Charge => Ease(0f, 0.28f, phase),
            KaijuAction.Beam or KaijuAction.Blast => 1f,
            _ => Ease(0f, 0.18f, phase) * (1f - Ease(0.80f, 1f, phase))
        };
        float gaitWeight = stride * (1f - 0.82f * attackBlend);
        float idle = Time.time * 1.18f;
        float breath = Mathf.Sin(idle);

        // Blender supplies the weight transfer. Distance advances the curves
        // so the shoulders keep their timing relative to the planted foot.
        var pose = WalkPose.Sample(gait);
        float support = pose.Shift * gaitWeight;
        float loadStep = Mathf.Repeat(gait * 2f, 1f);
        float compression = Pulse(loadStep, 0.21f, 0.83f) * gaitWeight;
        float legScale = leftLeg.Length;
        // The keyed sink already includes the footfall. Keep the extra dip for landings.
        float height = -legScale * (pose.Sink + 0.035f * run) * gaitWeight
            + breath * 0.014f - 0.045f * impactDip * (1f - gaitWeight);
        float travel = (WalkLead + 0.03f * run) * gaitWeight;
        float lateral = -0.09f * support * (1f - 0.35f * run);
        float body = 1f - 0.8f * attackBlend;
        float forwardTravel = speed > 0.05f ? Vector3.Dot(move / speed, transform.forward) : 0f;
        float pelvisYaw = pose.Yaw * gaitWeight * body * forwardTravel;
        float pelvisRoll = -0.6f * support;
        float chestYaw = pose.Chest * gaitWeight * body;
        // Let the shoulders carry through contact while the head steadies the gaze.
        float shoulderRoll = Mathf.Sin(cycle - 0.42f) * gaitWeight * body;
        var torso = new Vector3((4f + 13f * run) * stride + pose.Pitch * gaitWeight + 2f * impactDip,
            chestYaw - turn * 9f, -5f * shoulderRoll - turn * 6f);
        var head = new Vector3(-(4f + 8f * run) * stride + breath * 1.2f
                + (pose.Neck - 0.78f * pose.Pitch) * gaitWeight - 2f * impactDip + 3f * neckSettle,
            -0.8f * chestYaw + turn * 8f, 3.6f * shoulderRoll);

        // The small arms swing against the legs and trail the shoulders, with the elbows trailing further
        // and the forearms bouncing a beat after each footfall.
        float armSwing = Mathf.Cos(cycle - 0.94f) * gaitWeight * body;
        float elbowSwing = Mathf.Cos(cycle - 1.42f) * gaitWeight * body;
        float armBounce = Pulse(loadStep - 0.1f, 0.25f, 0.6f) * gaitWeight * body;
        var leftArm = new Vector3(7f * stride + 6f * armSwing + 4f * armBounce, 3f * armSwing,
            -4f * stride - 3f * compression + 5f * support * body);
        var rightArm = new Vector3(7f * stride - 6f * armSwing + 4f * armBounce, 3f * armSwing,
            4f * stride + 3f * compression + 5f * support * body);
        Vector3 load = transform.InverseTransformDirection(tailAcceleration) * ((1f - attackBlend) / 22f);
        torso.x += load.z * 7f;
        torso.z -= load.x * 5f;
        head.x -= load.z * 3.1f;
        float leftElbow = -11f - 3f * stride + 7f * elbowSwing - 6f * armBounce;
        float rightElbow = -11f - 3f * stride - 7f * elbowSwing - 6f * armBounce;
        float leftForearmTurn = 0f, rightForearmTurn = 0f;
        // In the air: arms fling up and legs trail on the push-off, the body rides upright on the way up,
        // and on the way down it pitches forward with arms out and legs reaching to brace for the ground.
        float rising = air * Mathf.InverseLerp(0f, 12f, velocity.y);
        float falling = air * Mathf.InverseLerp(0f, -16f, velocity.y);
        float push = launch * air;
        float airMove = air * Mathf.Clamp01(speed / RiftmawContent.BaseMoveSpeed);
        torso.x += -10f * rising + 9f * falling - 6f * push - 4f * air;
        head.x += -6f * rising + 9f * falling + 4f * push;
        height += 0.06f * air + 0.05f * push;
        leftArm += new Vector3(-12f * air - 30f * push + 14f * falling, -6f * push, -22f * push - 20f * falling);
        rightArm += new Vector3(-12f * air - 30f * push + 14f * falling, 6f * push, 22f * push + 20f * falling);
        leftElbow -= 14f * air + 12f * push - 10f * falling;
        rightElbow -= 14f * air + 12f * push - 10f * falling;
        // A running leap splits the legs, one reaching ahead and one trailing behind.
        // Standing jumps tuck both knees up on the rise; on the way down the feet drop and reach to meet the ground.
        Vector3 leftAirFoot = new(0f, 0.20f * rising - 0.10f * push - 0.12f * falling,
            0.22f * airMove - 0.18f * push + 0.08f * falling);
        Vector3 rightAirFoot = new(0f, 0.13f * rising - 0.10f * push - 0.12f * falling,
            -0.16f * airMove - 0.20f * push + 0.05f * falling);
        // Landing: drop the hips into bent knees, pitch forward and throw the arms down, then haul back up.
        float landResponse = action == KaijuAction.Stomp ? 0.3f * landSink : landSink;
        float headLag = action == KaijuAction.Stomp ? 0.3f * landHead : landHead;
        torso.x += 17f * landResponse;
        head.x += -10f * landResponse + 12f * headLag;
        height -= 0.34f * landResponse;
        travel -= 0.06f * landResponse;
        leftArm += new Vector3(26f * landResponse, 0f, -12f * landResponse);
        rightArm += new Vector3(26f * landResponse, 0f, 12f * landResponse);
        leftElbow -= 18f * landResponse;
        rightElbow -= 18f * landResponse;
        float jaw = ClosedJaw;
        float headReach = 0f;
        Vector3 leftFoot = leftAirFoot, rightFoot = rightAirFoot;
        float leftToe = 0f, rightToe = 0f;
        float kickSoles = 0f;
        float hipTwist = 0.22f;
        float pelvisPitch = 0.36f;
        float planted = 1f - Ease(0.55f, 3.2f, speed);
        float tailCounter = 0f, tailLift = 8f * run * stride;
        float heat = reactor ? reactor.Heat / 100f : 0f;
        float ignition = 0f;

        switch (action)
        {
            case KaijuAction.Claw:
            {
                // A raking slash: the striking arm cocks high and wide behind the shoulder while the chest
                // twists away, then the whole upper body whips round as the claws rake down and across.
                const float contact = RendingClaws.Contact;
                float side = mirrored ? -1f : 1f;
                float slash = Ease(0.30f, contact, phase);
                float through = Ease(contact, 0.66f, phase);
                float recover = Ease(0.68f, 1f, phase);
                float weight = Ease(0.02f, 0.26f, phase) * (1f - recover);
                float raked = slash * (1f - recover);
                hipTwist = 0.42f + 0.16f * raked;
                float twist = side * Mathf.Lerp(Mathf.Lerp(-27f, 31f, slash), 38f, through) * weight;
                torso += new Vector3(Mathf.Lerp(Mathf.Lerp(-7f, 17f, slash), 21f, through) * weight, twist,
                    side * Mathf.Lerp(Mathf.Lerp(-9f, 12f, slash), 14f, through) * weight);
                head += new Vector3(Mathf.Lerp(Mathf.Lerp(-7f, 6f, slash), 3f, through) * weight,
                    -0.72f * torso.y, -0.55f * torso.z);
                jaw = Mathf.Lerp(ClosedJaw, 7f, Pulse(phase - 0.2f, 0.25f, 0.6f));
                travel += Mathf.Lerp(Mathf.Lerp(-0.09f, 0.22f, slash), 0.27f, through) * weight;
                height -= Mathf.Lerp(Mathf.Lerp(-0.03f, 0.19f, slash), 0.21f, through) * weight;
                lateral += side * Mathf.Lerp(Mathf.Lerp(0.09f, -0.13f, slash), -0.15f, through) * weight;
                tailCounter = -0.5f * twist;

                // Cocked high and out, raked down across the chest, carried on past the target.
                var cocked = new Vector3(-108f, side * 12f, side * -36f);
                var hit = new Vector3(-42f, side * -14f, side * 40f);
                var past = new Vector3(-10f, side * -20f, side * 57f);
                Vector3 swipe = Vector3.Lerp(Vector3.Lerp(cocked, hit, slash), past, through) * weight;
                float swipeElbow = Mathf.Lerp(Mathf.Lerp(-56f, -6f, slash), -30f, through) * weight;
                float forearmTurn = side * Mathf.Lerp(18f, -22f, slash) * weight;
                // The other arm guards in front of the chest, then is thrown back by the twist.
                var brace = new Vector3(Mathf.Lerp(-34f, 24f, slash), side * -8f * slash, side * 12f * slash) * weight;
                float braceElbow = -Mathf.Lerp(46f, 24f, slash) * weight;

                float footDown = contact - 0.05f;
                float placement = Ease(0.10f, footDown, phase) * (1f - Ease(0.74f, 1f, phase));
                float lift = 0.095f * Pulse(phase - 0.08f, 0.16f, footDown - 0.08f)
                    + 0.05f * Pulse(phase - 0.74f, 0.12f, 0.26f);
                var stepIntoStrike = new Vector3(-side * 0.045f * placement, lift, 0.14f * placement) * planted;
                if (mirrored)
                {
                    rightArm += swipe;
                    rightElbow += swipeElbow;
                    rightForearmTurn = forearmTurn;
                    leftArm += brace;
                    leftElbow += braceElbow;
                    rightFoot = stepIntoStrike;
                    leftToe = -17f * raked * planted;
                }
                else
                {
                    leftArm += swipe;
                    leftElbow += swipeElbow;
                    leftForearmTurn = forearmTurn;
                    rightArm += brace;
                    rightElbow += braceElbow;
                    leftFoot = stepIntoStrike;
                    rightToe = 17f * raked * planted;
                }
                break;
            }
            case KaijuAction.Bite:
            {
                // The finisher: rear back with the jaws spreading and the claws up to seize, lunge the whole
                // body forward with the mouth gaping, snap shut on contact, then wrench the head side to side.
                const float contact = RendingClaws.BiteContact;
                float rear = Ease(0.03f, 0.30f, phase) * (1f - Ease(0.30f, contact - 0.02f, phase));
                float lunge = Ease(0.29f, contact, phase) * (1f - Ease(0.66f, 0.98f, phase));
                float tear = Pulse(phase - contact, 0.10f, 0.34f);
                float shakeWeight = Pulse(phase - contact, 0.05f, 0.26f);
                float shake = Mathf.Sin((phase - contact) * 58f) * shakeWeight;
                float mouthOpen = Ease(0.10f, 0.33f, phase) * (1f - Ease(contact - 0.04f, contact, phase));
                torso += new Vector3(-14f * rear + 27f * lunge - 9f * tear, 7f * shake, -3f * rear + 4f * shake);
                head += new Vector3(-13f * rear - 9f * lunge - 7f * tear, -0.85f * torso.y + 15f * shake,
                    -0.6f * torso.z + 7f * shake);
                head.x -= biteLift * Mathf.Max(10f * rear, 33f * lunge);
                headReach = -0.04f * rear + 0.12f * lunge - 0.05f * tear;
                jaw = Mathf.Lerp(ClosedJaw, 20f, mouthOpen);
                travel += -0.11f * rear + 0.40f * lunge - 0.09f * tear;
                height += 0.05f * rear - 0.21f * lunge;
                // Claws spread wide and high on the rear, then clutch in as the jaws strike and drag back.
                leftArm += new Vector3(-48f * rear - 62f * lunge + 24f * tear, 0f, -26f * rear + 20f * lunge);
                rightArm += new Vector3(-48f * rear - 62f * lunge + 24f * tear, 0f, 26f * rear - 20f * lunge);
                leftElbow -= 38f * rear + 50f * lunge + 10f * tear;
                rightElbow -= 38f * rear + 50f * lunge + 10f * tear;
                tailCounter = -14f * shake;
                float footDown = contact - 0.055f;
                float placement = Ease(0.14f, footDown, phase) * (1f - Ease(0.73f, 1f, phase));
                float lift = 0.10f * Pulse(phase - 0.10f, 0.20f, footDown - 0.10f)
                    + 0.055f * Pulse(phase - 0.73f, 0.13f, 0.27f);
                leftFoot = new Vector3(0f, lift, 0.19f * placement) * planted;
                rightToe = 13f * lunge * planted;
                tailLift = -3f * rear + 6f * lunge - 4f * tear;
                break;
            }
            case KaijuAction.Tail:
            {
                // A full spin: coil the shoulders back against the turn, then wrench the whole body round one
                // complete revolution with the shoulders and head leading, so the tail is flung out level and
                // sweeps a full circle. The body stops, the tail carries on past, and the weight drops to catch it.
                float coil = Pulse(phase, TailSweep.SpinStart - 0.01f, TailSweep.SpinStart + 0.14f);
                float turnPoint = Mathf.InverseLerp(TailSweep.SpinStart, TailSweep.SpinEnd, phase);
                float spin = turnPoint > 0f && turnPoint < 1f ? 4f * turnPoint * (1f - turnPoint) : 0f;
                float brake = Pulse(phase - (TailSweep.SpinEnd - 0.05f), 0.09f, 0.28f);
                float low = Ease(0.04f, 0.22f, phase) * (1f - Ease(0.76f, 0.98f, phase));
                hipTwist = 0.6f;
                torso += new Vector3(7f * low + 9f * spin + 11f * brake, -30f * coil + 24f * spin - 14f * brake,
                    -8f * spin + 6f * brake);
                head += new Vector3(-6f * spin + 5f * brake, 14f * spin - 0.5f * torso.y - 10f * coil, -0.6f * torso.z);
                jaw = Mathf.Lerp(ClosedJaw, 11f, 0.7f * spin);
                height -= 0.16f * low + 0.10f * brake;
                travel += -0.05f * coil + 0.06f * brake;
                // Arms tuck in on the coil, then fly out wide with the turn.
                leftArm += new Vector3(-22f * coil - 42f * spin + 14f * brake, 0f, 14f * coil - 46f * spin);
                rightArm += new Vector3(-22f * coil - 42f * spin + 14f * brake, 0f, -14f * coil + 46f * spin);
                leftElbow -= 34f * coil + 12f * spin;
                rightElbow -= 34f * coil + 12f * spin;
                break;
            }
            case KaijuAction.Stomp:
            {
                // A sumo stomp: the weight rocks onto the left leg as the right knee climbs high, the body rears
                // back with the arms thrown wide, hangs for a beat, then drives the foot down with everything
                // behind it. The body crashes into a deep crouch, shudders, and roars before hauling itself up.
                const float contact = SeismicStomp.Contact;
                float rise = Ease(0.03f, 0.28f, phase);
                float drive = Ease(0.37f, contact - 0.015f, phase);
                float recover = Ease(0.70f, 1f, phase);
                float raised = rise * (1f - drive);
                float impact = drive * (1f - recover);
                float jolt = Pulse(phase - (contact - 0.01f), 0.025f, 0.14f);
                float roar = Pulse(phase - (contact + 0.05f), 0.11f, 0.40f);
                float replant = Pulse(phase - 0.74f, 0.11f, 0.26f);
                height += 0.11f * raised - 0.40f * impact - 0.16f * jolt;
                travel += -0.10f * raised + 0.24f * impact;
                lateral += 0.13f * raised - 0.04f * impact;
                torso += new Vector3(-15f * raised + 30f * impact + 9f * jolt - 6f * roar, 8f * raised - 4f * impact,
                    9f * raised + 5f * impact);
                head += new Vector3(-14f * raised + 12f * jolt - 17f * roar, -torso.y * 0.75f, -torso.z * 0.62f);
                jaw = Mathf.Lerp(ClosedJaw, 18f, Mathf.Max(0.55f * raised, roar));
                // Arms flung up and wide on the rise, hurled down and back as the foot lands.
                leftArm += new Vector3(-74f * raised + 30f * impact + 10f * jolt, 0f, -30f * raised - 20f * impact);
                rightArm += new Vector3(-74f * raised + 30f * impact + 10f * jolt, 0f, 30f * raised + 20f * impact);
                leftElbow -= 44f * raised + 14f * impact;
                rightElbow -= 44f * raised + 14f * impact;
                // The stomping knee climbs to hip height, then the foot slams down well out in front.
                rightFoot = new Vector3(0.06f * raised + 0.08f * impact, 0.62f * raised + 0.06f * replant,
                    0.10f * raised + 0.30f * impact);
                leftFoot = new Vector3(-0.03f * raised, 0f, -0.06f * impact);
                leftToe = -9f * raised - 12f * impact;
                rightToe = 20f * raised + 8f * impact;
                // The tail lifts as a counterweight, then slaps the ground with the foot.
                tailLift = 10f * raised - 9f * impact;
                break;
            }
            case KaijuAction.Dropkick:
            {
                // A goofy old-school monster-movie dropkick: a stubby little skip, then the whole body tips
                // back and sails feet-first with both legs locked together, arms flapping, mouth hollering,
                // and the tail skidding along underneath. It lands flat on its rump and hauls itself back up.
                const float launch = FlyingDropkick.LaunchPose;
                const float hit = FlyingDropkick.ImpactPose;
                float crouch = Pulse(phase, launch - 0.08f, launch + 0.06f);
                float sail = Ease(launch - 0.03f, launch + 0.08f, phase) * (1f - Ease(hit, hit + 0.12f, phase));
                float flop = Ease(hit - 0.01f, hit + 0.05f, phase) * (1f - Ease(0.80f, 0.98f, phase));
                float sitUp = Pulse(phase - 0.78f, 0.10f, 0.22f);
                float wobble = Mathf.Sin(Time.time * 21f);
                float flail = wobble * sail;
                float pump = 0.5f + 0.5f * Mathf.Sin(Time.time * 11f);
                kickSoles = sail;
                pelvisPitch = 0.36f + 0.58f * sail + 0.4f * flop;
                height += -0.22f * crouch + 0.10f * sail - 0.42f * flop;
                travel += 0.10f * crouch - 0.30f * sail - 0.22f * flop + 0.12f * sitUp;
                torso += new Vector3(19f * crouch - 88f * sail - 46f * flop + 30f * sitUp + 4f * flail,
                    0f, 7f * flail + 5f * flop * wobble * (1f - Ease(hit + 0.05f, 0.82f, phase)));
                // The head stays craned forward at the target however far back the body tips.
                head += new Vector3(-12f * crouch + 50f * sail + 30f * flop - 12f * sitUp, -4f * flail, -6f * flail);
                jaw = Mathf.Lerp(ClosedJaw, 16f, Mathf.Max(0.8f * sail, 0.5f * flop));
                // Stubby arms flung out wide and windmilling out of step with each other.
                leftArm += new Vector3(28f * crouch - 52f * sail + 38f * flail - 30f * flop, 0f, -58f * sail - 24f * flop);
                rightArm += new Vector3(28f * crouch - 52f * sail - 38f * flail - 30f * flop, 0f, 58f * sail + 24f * flop);
                leftElbow -= 18f * crouch + 16f * sail + 20f * flop;
                rightElbow -= 18f * crouch + 16f * sail + 20f * flop;
                // Both feet together, locked straight out in front and pumping as if kicking the air.
                float reach = 1.02f + 0.14f * pump * sail;
                leftFoot = new Vector3(0.10f * sail, 0.92f * sail + 0.18f * crouch + 0.10f * flop, reach * sail + 0.55f * flop);
                rightFoot = new Vector3(-0.10f * sail, 0.92f * sail + 0.22f * crouch + 0.10f * flop, reach * sail + 0.55f * flop);
                leftToe = -6f * crouch;
                rightToe = 6f * crouch;
                tailLift = -14f * sail - 10f * flop + 6f * crouch;
                break;
            }
            case KaijuAction.Blast:
            {
                float elapsed = phase / progressRate;
                float power = blastPower;
                // Whips head and chest down at the target as it fires, then staggers back from the recoil.
                float strike = 1f - Ease(0.03f, 0.22f, elapsed);
                float brace = 1f - Ease(0.12f, 0.53f, elapsed);
                float kick = Pulse(elapsed, 0.06f, 0.36f) * power;
                float settle = Ease(0.30f, 0.58f, elapsed);
                torso.x += 16f * strike - 9f * brace - 24f * kick + 3f * settle * (1f - settle);
                head.x += 26f * strike + 6f * brace + 4f * kick;
                jaw = Mathf.Lerp(ClosedJaw, 16f + 8f * kick, 1f - Ease(0.12f, 0.40f, elapsed));
                height -= 0.20f * strike + 0.12f * brace + 0.22f * kick;
                travel += 0.18f * strike - 0.10f * brace - 0.34f * kick;
                leftArm += new Vector3(30f * strike + 22f * brace + 20f * kick, -8f * brace, -10f * brace - 26f * kick);
                rightArm += new Vector3(30f * strike + 22f * brace + 20f * kick, 8f * brace, 10f * brace + 26f * kick);
                leftElbow -= 12f * strike + 25f * brace + 10f * kick;
                rightElbow -= 12f * strike + 25f * brace + 10f * kick;
                leftFoot = new Vector3(-0.10f, 0f, 0.14f * (1f - settle));
                rightFoot = new Vector3(0.10f, 0f, -0.20f * (1f - settle));
                leftToe = -12f * (1f - settle);
                rightToe = 14f * (1f - settle);
                tailLift = 10f * strike - 12f * kick;
                ignition = brace;
                break;
            }
            case KaijuAction.Charge when blastPose:
            {
                float power = blastPower;
                // Rears up and back with arms flung wide, swelling with energy and shaking harder as it builds,
                // then snaps forward a beat before the release.
                float rear = Ease(0f, 0.72f, phase);
                float snap = Ease(0.80f, 1f, phase);
                float shake = Ease(0.25f, 0.95f, phase) * power;
                float tremble = Mathf.Sin(Time.time * 53f) * shake;
                float shudder = Mathf.Sin(Time.time * 37f + 1.3f) * shake;
                torso.x += -20f * rear * power + 18f * snap + 1.6f * tremble;
                torso.z += 2.2f * shudder;
                head.x += -24f * rear * power + 32f * snap + 2.4f * shudder;
                head.y += 2.0f * tremble;
                jaw = Mathf.Lerp(ClosedJaw, 7f + 9f * snap + 1.5f * tremble, Ease(0.15f, 0.7f, phase));
                height += 0.07f * rear - 0.16f * snap - 0.02f * shake;
                travel += -0.08f * rear + 0.14f * snap;
                leftArm += new Vector3(-26f * rear + 46f * snap, -10f * rear, -44f * rear * power + 34f * snap);
                rightArm += new Vector3(-26f * rear + 46f * snap, 10f * rear, 44f * rear * power - 34f * snap);
                leftElbow -= 34f * rear - 10f * snap + 3f * tremble;
                rightElbow -= 34f * rear - 10f * snap - 3f * tremble;
                leftFoot = new Vector3(-0.10f * rear, 0f, 0.14f * rear);
                rightFoot = new Vector3(0.10f * rear, 0f, -0.20f * rear);
                leftToe = -12f * rear;
                rightToe = 14f * rear;
                tailLift = 14f * rear * power - 10f * snap + 2f * shudder;
                ignition = Ease(0.05f, 1f, phase);
                break;
            }
            case KaijuAction.Charge:
            case KaijuAction.Beam:
            {
                bool charging = action == KaijuAction.Charge;
                float elapsed = progressRate > 0f ? phase / progressRate : 0f;
                float unload = charging || progressRate <= 0f ? 0f : 1f - Ease(0f, 0.24f, (1f - phase) / progressRate);
                float brace = charging ? Ease(0f, 0.69f, phase) : 1f - 0.32f * unload;
                float gather = charging ? Pulse(phase - 0.06f, 0.49f, 0.94f) : 0f;
                float kick = charging ? 0f : Pulse(elapsed, 0.047f, 0.26f);
                float aimUp = Body && Body.inputBank
                    ? Mathf.Asin(Mathf.Clamp(Body.inputBank.aimDirection.y, -0.72f, 0.985f)) * Mathf.Rad2Deg : 0f;
                if (skywardBreath)
                    aimUp = Mathf.Lerp(aimUp, 88f, charging ? Ease(0.17f, 0.92f, phase) : 1f - unload);
                torso.x += (skywardBreath ? -25f : -9f) * brace + 11f * gather - 16f * kick;
                head.x = Mathf.Lerp(head.x, -aimUp - torso.x, brace) + (skywardBreath ? 7f : 19f) * gather - 7f * kick;
                head.y -= torso.y * 0.62f * brace;
                head.z -= torso.z * 0.72f * brace;
                jaw = Mathf.Lerp(ClosedJaw, 10f + 3f * kick, charging ? Ease(0.34f, 0.95f, phase) : 1f - unload);
                height -= 0.15f * brace + 0.12f * gather + 0.12f * kick;
                travel -= 0.10f * brace + 0.13f * gather + 0.17f * kick;
                leftArm += new Vector3(22f * brace - 34f * gather + 13f * kick, -8f * brace, -14f * brace);
                rightArm += new Vector3(22f * brace - 34f * gather + 13f * kick, 8f * brace, 14f * brace);
                leftElbow -= 25f * brace + 23f * gather;
                rightElbow -= 25f * brace + 23f * gather;
                leftFoot = new Vector3(-0.08f * brace, 0f, 0.09f * brace);
                rightFoot = new Vector3(0.08f * brace, 0f, -0.13f * brace);
                leftToe = -12f * brace;
                rightToe = 14f * brace;
                tailLift = 2f * gather - 5f * kick;
                ignition = charging ? Ease(0.05f, 1f, phase) : (1f - 0.32f * unload);
                break;
            }
        }

        // Knees catch the load first. The shoulders and neck continue through
        // contact, then recover over a longer interval than the initial impulse.
        if (contactAge < 0.34f && !dying)
        {
            contactAge += dt;
            float catchWeight = contactForce * Pulse(contactAge, 0.056f, 0.26f);
            float followThrough = contactForce * Pulse(contactAge - 0.035f, 0.074f, 0.30f);
            bool firing = action == KaijuAction.Beam || action == KaijuAction.Blast;
            float pitch = firing ? -3f : 5f;
            height -= legScale * 0.065f * catchWeight;
            travel -= 0.055f * catchWeight;
            torso.x += pitch * catchWeight;
            head.x += firing ? -pitch * catchWeight : 4f * (followThrough - catchWeight);
            leftArm.x += 7f * followThrough;
            rightArm.x += 7f * followThrough;
            tailLift -= 4f * followThrough;
        }

        // Taking a hit: the body jolts away from the attacker and the knees give, the arms pull in and the
        // head whips back a beat later with the jaw cracking open. Attacks keep most of their pose through it.
        float flinch = hurtSnap * (1f - 0.55f * attackBlend);
        float flinchHead = hurtLag * (1f - 0.55f * attackBlend);
        torso.x += -15f * flinch * hurtFront + 4f * flinch;
        torso.y += -10f * flinch * hurtSide;
        torso.z += 9f * flinch * hurtSide;
        head.x += -16f * flinchHead * hurtFront + 6f * flinch;
        head.y += -14f * flinchHead * hurtSide;
        head.z += 6f * flinchHead * hurtSide;
        height -= 0.13f * flinch;
        travel -= 0.07f * flinch * hurtFront;
        lateral -= 0.06f * flinch * hurtSide;
        leftArm += new Vector3(-16f * flinch, 0f, 10f * flinch);
        rightArm += new Vector3(-16f * flinch, 0f, -10f * flinch);
        leftElbow -= 22f * flinch;
        rightElbow -= 22f * flinch;
        jaw = Mathf.Max(jaw, Mathf.Lerp(ClosedJaw, 9f, flinchHead));

        // Standing still, he breathes deep and slow, rocks his weight between his feet and looks around.
        // Left alone long enough, he draws in a breath and roars.
        bool resting = !dying && grounded && action == KaijuAction.Idle && speed < 0.3f && Mathf.Abs(turn) < 0.15f && hurt < 0.2f;
        stillTime = resting ? stillTime + dt : 0f;
        rest = Mathf.Lerp(rest, resting ? 1f : 0f, 1f - Mathf.Exp(-dt * (resting ? 1.6f : 7f)));
        if (!resting)
        {
            roarTime = -1f;
            nextRoar = FirstRoar;
        }
        else if (roarTime >= 0f)
        {
            roarTime += dt;
            if (!roarVoiced && roarTime > RoarLength * 0.24f)
            {
                roarVoiced = true;
                Util.PlaySound("Play_alloyHunter_VO_short_loud", gameObject);
                ShakeEmitter.CreateSimpleShakeEmitter(position, new Wave { amplitude = 0.13f, frequency = 6.5f }, 1.5f, 30f, true);
                tailKick = Mathf.Max(tailKick, 0.8f);
            }
            if (roarTime > RoarLength)
                roarTime = -1f;
        }
        else if (stillTime > nextRoar)
        {
            roarTime = 0f;
            roarVoiced = false;
            nextRoar = stillTime + UnityEngine.Random.Range(16f, 24f);
        }
        // The entrance: rise out of a deep crouch as the plates light up, then roar. Moving or attacking cuts it short.
        if (entranceTime >= 0f)
        {
            if (!resting)
                entranceTime = -1f;
            else
            {
                entranceTime += dt;
                rest = 1f;
                if (roarTime < 0f && entranceTime > EntranceRoar && entranceTime < EntranceRoar + 0.5f)
                {
                    roarTime = 0f;
                    roarVoiced = false;
                    nextRoar = stillTime + UnityEngine.Random.Range(16f, 24f);
                }
                if (entranceTime > EntranceRoar + RoarLength)
                    entranceTime = -1f;
            }
        }
        if (Time.time > nextLook)
        {
            nextLook = Time.time + UnityEngine.Random.Range(2.2f, 4.8f);
            lookTarget = new Vector2(UnityEngine.Random.Range(-7f, 9f), UnityEngine.Random.Range(-26f, 26f));
        }
        look = Vector2.Lerp(look, lookTarget, 1f - Mathf.Exp(-dt * 2.4f));
        float roarT = roarTime >= 0f ? roarTime / RoarLength : 1f;
        float inhale = Pulse(roarT, 0.2f, 0.34f) * rest;
        float bellow = Ease(0.24f, 0.36f, roarT) * (1f - Ease(0.78f, 0.98f, roarT)) * rest;
        float calm = rest * (1f - Mathf.Max(inhale, bellow));
        float sway = Mathf.Sin(Time.time * 0.41f) * calm;
        torso.x += -2.6f * breath * calm;
        torso.y += 0.3f * look.y * calm;
        torso.z -= 2.4f * sway;
        pelvisRoll += 2.8f * sway;
        lateral += 0.05f * sway;
        head.x += 1.6f * breath * calm + look.x * calm;
        head.y += 0.6f * look.y * calm;
        leftArm += new Vector3(3f * breath * calm, 0f, 0f);
        rightArm += new Vector3(3f * breath * calm, 0f, 0f);
        leftElbow += 2.5f * breath * calm;
        rightElbow += 2.5f * breath * calm;
        // The roar: head drops and the chest fills, then he rears back, throws the head up and bellows with arms spread.
        float roarShudder = Mathf.Sin(Time.time * 41f) * bellow;
        torso.x += 7f * inhale - 15f * bellow;
        torso.z += 1.2f * roarShudder;
        head.x += 13f * inhale - 30f * bellow + 2f * roarShudder;
        head.y += 9f * Mathf.Sin(roarT * Mathf.PI * 2.4f) * bellow;
        height += -0.05f * inhale + 0.05f * bellow;
        leftArm += new Vector3(-10f * inhale - 22f * bellow, 0f, 8f * inhale - 26f * bellow);
        rightArm += new Vector3(-10f * inhale - 22f * bellow, 0f, -8f * inhale + 26f * bellow);
        leftElbow -= 12f * inhale + 26f * bellow;
        rightElbow -= 12f * inhale + 26f * bellow;
        jaw = Mathf.Max(jaw, Mathf.Lerp(ClosedJaw, 24f, bellow));
        if (bellow > 0f)
            dorsalAfterglow = Mathf.Max(dorsalAfterglow, 0.4f * bellow);
        if (entranceTime >= 0f)
        {
            float e = entranceTime;
            float crouched = Ease(0f, 0.14f, e) * (1f - Ease(0.3f, EntranceRoar + 0.1f, e));
            float shudder = Mathf.Sin(Time.time * 23f) * Pulse(e, 0.5f, 1.1f);
            torso.x += 30f * crouched + 1.4f * shudder;
            head.x += 14f * crouched;
            height -= 0.42f * crouched;
            leftArm += new Vector3(24f * crouched, 0f, 10f * crouched);
            rightArm += new Vector3(24f * crouched, 0f, -10f * crouched);
            leftElbow -= 20f * crouched;
            rightElbow -= 20f * crouched;
            dorsalAfterglow = Mathf.Max(dorsalAfterglow, 0.55f * Pulse(e, 1.0f, 2.4f));
        }

        // Death: a last cry with the head thrown back, the knees give way, and he topples onto his side,
        // gathering speed until he crashes down, rocks once and lies still as the dorsal glow dies out.
        bool fallen = dying && deathTime > FallStart;
        if (dying)
        {
            float t = deathTime;
            float cry = Pulse(t, 0.18f, 0.75f);
            float buckle = Ease(0.45f, 1.25f, t);
            float fall = Mathf.Clamp01((t - FallStart) / FallLength);
            float limp = Ease(FallStart, FallStart + FallLength + 0.3f, t);
            float lastBreath = Pulse(t - 3.1f, 0.5f, 1.3f);
            if (!deathCried && t > 0.05f)
            {
                deathCried = true;
                Util.PlaySound("Play_alloyHunter_VO_death", gameObject);
                tailKick = Mathf.Max(tailKick, 1f);
            }
            torso.x += -14f * cry + 22f * buckle * (1f - 0.6f * limp) - 4f * lastBreath;
            torso.z += -deathSide * 10f * fall;
            head.x += -26f * cry + 18f * buckle + 8f * limp;
            head.y += deathSide * 14f * limp;
            head.z += -deathSide * 8f * limp;
            height -= 0.30f * buckle;
            leftArm += new Vector3(-14f * cry + 30f * buckle, 0f, -10f * cry + 14f * limp);
            rightArm += new Vector3(-14f * cry + 30f * buckle, 0f, 10f * cry - 14f * limp);
            leftElbow += 6f * buckle - 16f * cry;
            rightElbow += 6f * buckle - 16f * cry;
            jaw = Mathf.Lerp(Mathf.Max(jaw, Mathf.Lerp(ClosedJaw, 26f, cry)), Mathf.Lerp(ClosedJaw, 4f, 0.5f), limp);
            dorsalAfterglow = Mathf.Max(dorsalAfterglow, 0.6f * cry);
            // Falling accelerates like a tree going over; on impact he rocks back once and settles.
            float angle = 86f * fall * fall;
            if (fall >= 1f)
            {
                float since = t - FallStart - FallLength;
                angle -= 6f * Mathf.Exp(-since * 5f) * Mathf.Abs(Mathf.Sin(since * 13f));
                if (!deathLanded)
                {
                    deathLanded = true;
                    Vector3 side = transform.right * deathSide * legLength * 1.6f;
                    RiftmawArt.DustAt(Chest.position + side, RiftmawArt.SlamDust, 1.6f, out _);
                    RiftmawArt.DustAt(position + side * 0.5f, RiftmawArt.SlamDust, 1.2f, out _);
                    Util.PlaySound("Play_grandParent_attack1_boulderLarge_impact", gameObject);
                    ShakeEmitter.CreateSimpleShakeEmitter(position, new Wave { amplitude = 0.45f, frequency = 7f }, 0.5f, 40f, true);
                    tailKick = Mathf.Max(tailKick, 1.5f);
                }
            }
            transform.localRotation = rootRest * Quaternion.Euler(6f * fall, 0f, -deathSide * angle);
        }

        float bodyResponse = Mathf.Lerp(response, 1f - Mathf.Exp(-dt * 38f), attackBlend);
        torsoOffset = Vector3.Lerp(torsoOffset, new Vector3(lateral, height, travel), bodyResponse);
        Torso.localPosition = TorsoRestPosition + torsoOffset;
        var pelvis = new Vector3(torso.x * pelvisPitch, torso.y * hipTwist + pelvisYaw, torso.z * 0.42f + pelvisRoll);
        Rotate(Torso, pelvis, 1f - Mathf.Exp(-dt * Mathf.Lerp(24f, 39f, attackBlend)));
        Quaternion chestPose = Quaternion.Inverse(Torso.localRotation) * Quaternion.Euler(torso);
        Chest.localRotation = Quaternion.Slerp(Chest.localRotation, chestPose, bodyResponse);
        float strikeResponse = 1f - Mathf.Exp(-dt * Mathf.Lerp(24f, 58f, attackBlend));
        Rotate(Head, head, strikeResponse);
        Head.localPosition = Vector3.Lerp(Head.localPosition, headRestPosition + Vector3.forward * headReach, strikeResponse);
        float jawResponse = action == KaijuAction.Bite ? 1f : 1f - Mathf.Exp(-dt * 24f);
        PoseJaw(jaw, jawResponse);
        Rotate(LeftArm, leftArm, strikeResponse);
        Rotate(RightArm, rightArm, strikeResponse);
        Rotate(LeftElbow, new Vector3(leftElbow, leftForearmTurn, 0f), strikeResponse);
        Rotate(RightElbow, new Vector3(rightElbow, rightForearmTurn, 0f), strikeResponse);

        float tuck = Mathf.Lerp(0.13f, 0.28f, Mathf.InverseLerp(-12f, 9f, velocity.y));
        // Each swinging foot aims for where the hip will be when it lands, plus half the planted sweep,
        // so the hip passes over the foot at mid-stance instead of the foot landing far ahead.
        Vector3 heading = speed > 0.05f ? move / speed : Vector3.zero;
        Vector3 strideAim = heading * (strideDistance * Mathf.Clamp01(speed / 0.6f) * (1f - 0.28f * attackBlend));
        // The step direction swings round over a few frames, so reversing never throws the landing spot across the body.
        strideVector = teleported ? strideAim : Vector3.Lerp(strideVector, strideAim, 1f - Mathf.Exp(-dt * 10f));
        bool leftContact = !fallen && leftLeg.Plant(gait, duty, stepping, teleported, grounded, strideVector, yaw, stride,
            air, tuck, leftFoot, leftToe, motion, Body, kickSoles);
        bool rightContact = !fallen && rightLeg.Plant(Mathf.Repeat(gait + 0.5f, 1f), duty, stepping, teleported, grounded,
            strideVector, yaw, stride, air, tuck * 0.8f, rightFoot, rightToe, motion, Body, kickSoles);

        // Lower the hips just enough for each supporting foot to stay in reach, which also gives the
        // body its lowest point when the feet are spread furthest apart.
        // The drop never folds the other supporting leg past a heavy crouch, and the hips rise back quickly
        // once the reach is over so the leg passing underneath stays long.
        float overreach = grounded && !teleported
            ? Mathf.Min(Mathf.Max(leftLeg.Overreach(), rightLeg.Overreach()),
                Mathf.Min(leftLeg.Headroom(), rightLeg.Headroom())) * (1f - 0.6f * attackBlend) : 0f;
        // A critically damped spring keeps the hips from jolting when the target changes quickly.
        // The target itself can only move so fast, so a leg changing role mid-turn never yanks the hips.
        if (teleported)
            (reachDrop, reachDropSpeed, dropTarget) = (overreach, 0f, overreach);
        else
        {
            // Sink quickly but rise slowly: on a slope the downhill foot needs the drop every step, so the hips
            // settle into a steady lower stance instead of plunging and springing back with each stride.
            dropTarget = Mathf.MoveTowards(dropTarget, overreach,
                (overreach > dropTarget ? 3.5f : stepping ? 1.2f : 2f) * legLength * dt);
            reachDrop = Mathf.SmoothDamp(reachDrop, dropTarget, ref reachDropSpeed, 0.07f, Mathf.Infinity, dt);
        }
        // The spring remembers a downhill step even after the other leg has
        // taken the load. Check the leading thigh as well as the knee angle.
        if (grounded && stepping && !fallen && action == KaijuAction.Idle && landSink < 0.05f)
        {
            leftLeg.LimitLead(hill, Body);
            rightLeg.LimitLead(hill, Body);
            float room = Mathf.Min(leftLeg.WalkRoom(), rightLeg.WalkRoom());
            if (reachDrop > room)
            {
                reachDrop = Mathf.Max(0f, room);
                reachDropSpeed = Mathf.Min(reachDropSpeed, 0f);
                dropTarget = Mathf.Min(dropTarget, reachDrop);
                // On a high step the keyed pelvis itself may be too low.
                Torso.position += Vector3.up * Mathf.Clamp(-room, 0f, 0.24f * legLength);
            }
        }
        // Once he is going over, the legs stop planting and ride along with the falling body.
        Torso.position += (fallen ? -transform.up : Vector3.down) * reachDrop;
        if (!fallen)
        {
            leftLeg.Unfold();
            rightLeg.Unfold();
            leftLeg.Solve();
            rightLeg.Solve();
        }
        if (Body && action != KaijuAction.Stomp && stride > 0.28f && (leftContact || rightContact))
            Footfall(leftContact ? LeftAnkle.position : RightAnkle.position, stride);

        AnimateTail(dt, phase, cycle, ignition, tailCounter, tailLift, move, grounded, teleported, position);
        if (Body)
        {
            trails ??= new RiftmawTrails(this);
            trails.Update(action, phase, mirrored, transform.lossyScale.y);
            // The tail tip scours the ground as it sweeps round, throwing up a ring of dust.
            if (action == KaijuAction.Tail && phase > TailSweep.SpinStart + 0.08f && phase < TailSweep.SpinEnd + 0.04f
                && Time.time >= nextTailDust)
            {
                nextTailDust = Time.time + 0.045f;
                Vector3 tip = Tail[Tail.Length - 1].TransformPoint(TailTipOffset);
                RiftmawArt.DustAt(new Vector3(tip.x, Mathf.Min(tip.y, position.y + 0.6f), tip.z), RiftmawArt.FootDust, 0.75f, out _);
            }
        }

        GodzillaSkin skin = Skin;
        bool paleBreath = aimedBreath && skin == GodzillaSkin.Original;
        AnimateDorsalGlow(phase, heat, dt, skin, paleBreath);
        if (paleBreath && action == KaijuAction.Charge)
        {
            flameBreath ??= new RiftmawFlameBreath(transform, Mouth);
            flameBreath.Charge(phase);
        }
        else if (paleBreath && action == KaijuAction.Beam && beamReady)
        {
            flameBreath ??= new RiftmawFlameBreath(transform, Mouth);
            flameBreath.Fire(beamTarget, beamNormal, beamHeat, phase, phase / progressRate);
            // 2014's breath is a focused white-hot jet inside the pale blue flame.
            breathFx ??= new RiftmawBreathFx(transform, Mouth, Head);
            breathFx.Fire(beamTarget, beamNormal, beamHeat, phase, phase / progressRate, skin, false, true);
        }
        else if (action == KaijuAction.Charge)
        {
            breathFx ??= new RiftmawBreathFx(transform, Mouth, Head);
            breathFx.Charge(phase, heat, skin);
        }
        else if (action == KaijuAction.Beam && beamReady)
        {
            breathFx ??= new RiftmawBreathFx(transform, Mouth, Head);
            float elapsed = phase / progressRate;
            breathFx.Fire(beamTarget, beamNormal, beamHeat, phase, elapsed, skin, skywardBreath);
            if (skin != GodzillaSkin.Original)
            {
                flameBreath ??= new RiftmawFlameBreath(transform, Mouth);
                flameBreath.Fire(beamTarget, beamNormal, beamHeat, phase, elapsed, skin);
            }
            if (skywardBreath)
            {
                skywardFx ??= new SkywardBreathEffect(transform);
                skywardFx.Draw(Body.footPosition, elapsed, phase, skin);
            }
        }
        else if (action == KaijuAction.Blast && beamReady)
        {
            float elapsed = phase / progressRate;
            if (elapsed < AtomicBlast.FlashDuration)
            {
                breathFx ??= new RiftmawBreathFx(transform, Mouth, Head);
                breathFx.Fire(beamTarget, Vector3.zero, beamHeat,
                    elapsed / AtomicBlast.FlashDuration, elapsed, skin);
            }
            else
                breathFx?.Hide();
        }
    }

    private void AnimateDorsalGlow(float phase, float heat, float dt, GodzillaSkin skin, bool paleBreath)
    {
        bool charging = action == KaijuAction.Charge;
        bool firing = action == KaijuAction.Beam || action == KaijuAction.Blast;
        if (charging || firing)
            whiteDorsalCharge = paleBreath;
        float elapsed = firing && progressRate > 0f ? phase / progressRate : 0f;
        float firingPulse = firing ? Mathf.Exp(-elapsed * 12f) : 0f;
        float fuel = firing ? beamHeat : heat;
        float activeGlow = firing ? (1f - 0.68f * Ease(0.62f, 1f, phase)) : charging ? phase : 0f;
        dorsalAfterglow = charging || firing ? activeGlow : dorsalAfterglow * Mathf.Exp(-7.5f * dt);
        float front = charging ? Mathf.Clamp01(phase * 1.16f) : 1f;
        glow ??= new MaterialPropertyBlock();
        for (int i = 0; i < DorsalRenderers.Length; i++)
        {
            float band = i / (DorsalRenderers.Length - 1f);
            float start = aimedBreath ? 0.02f + band * 0.81f : 0.025f + band * 0.72f;
            float lit = charging ? Ease(start, start + (aimedBreath ? 0.15f : 0.21f), phase) : dorsalAfterglow;
            float wave = charging ? Mathf.Max(0f, 1f - Mathf.Abs(front - band) * 4.1f) * lit : firingPulse;
            // Stored Heat simmers in the plates: they warm steadily as it builds, and past half Heat a slow
            // pulse climbs from tail to neck so a full reactor reads at a glance on every skin.
            float simmer = heat * (0.35f + 0.65f * heat) * (1f + 0.14f * heat * Mathf.Sin(Time.time * 2.4f - band * 2.2f));
            float power = 0.018f + 0.95f * simmer + lit * Mathf.Lerp(1.8f, 2.65f, fuel) + wave * 2.4f;
            Renderer plate = DorsalRenderers[i];
            plate.GetPropertyBlock(glow);
            float flare = Mathf.Clamp01(wave * 0.6f + lit * 0.4f + 0.35f * heat);
            Color tint = skin switch
            {
                GodzillaSkin.Evolved => Color.Lerp(EvolvedMagenta, EvolvedPink, flare),
                GodzillaSkin.KingOfTheMonsters => Color.Lerp(KingBlue, KingCyan, flare),
                _ => Color.Lerp(ReactorBlue, ChargedCyan, flare)
            };
            if (whiteDorsalCharge)
                tint = Color.Lerp(tint, BreathWhite, Mathf.Clamp01(lit * 4.6f + wave * 0.6f));
            float intensity = skin switch
            {
                GodzillaSkin.Evolved => 0.33f + 1.25f * power,
                // The 2019 fins are pale, so stored Heat needs extra strength to show on them.
                GodzillaSkin.KingOfTheMonsters => power * 1.22f + 0.45f * simmer,
                _ => power
            };
            // In death the plates fade out after the fall.
            float dying = this.dying ? 1f - 0.92f * Ease(2.2f, 5f, deathTime) : 1f;
            glow.SetColor(EmissionColor, tint * intensity * dying);
            plate.SetPropertyBlock(glow);
        }

        if (!dorsalLight && (charging || firing))
        {
            dorsalLight = RiftmawArt.Node(transform, "Dorsal Charge Light", Vector3.zero).gameObject.AddComponent<Light>();
            dorsalLight.type = LightType.Point;
            dorsalLight.shadows = LightShadows.None;
        }
        if (dorsalLight)
        {
            dorsalLight.enabled = dorsalAfterglow > 0.035f;
            dorsalLight.color = skin switch
            {
                GodzillaSkin.Evolved => EvolvedPink,
                GodzillaSkin.KingOfTheMonsters => KingCyan,
                _ => whiteDorsalCharge ? BreathWhite : ChargedCyan
            };
            Vector3 shoulder = Chest.position + Vector3.up * 0.75f - transform.forward * 0.62f;
            float path = front * 3f;
            Vector3 section = path < 1f ? Vector3.Lerp(Tail[8].position, Tail[4].position, path)
                : path < 2f ? Vector3.Lerp(Tail[4].position, Tail[0].position, path - 1f)
                : Vector3.Lerp(Tail[0].position, shoulder, path - 2f);
            dorsalLight.transform.position = section + Vector3.up * 0.38f;
            dorsalLight.range = 2.3f + 1.3f * dorsalAfterglow;
            dorsalLight.intensity = 0.9f * dorsalAfterglow + 1.5f * firingPulse;
        }
    }

    private void AnimateTail(float dt, float phase, float cycle, float ignition, float counter, float lift,
        Vector3 movement, bool grounded, bool teleported, Vector3 position)
    {
        if (action == KaijuAction.Tail)
        {
            sweepPhase = phase;
            sweepRate = progressRate;
        }
        else
            sweepPhase = Mathf.Min(2f, sweepPhase + dt * sweepRate);

        float scale = transform.lossyScale.y;
        Vector3 inertia = transform.InverseTransformDirection(tailAcceleration) / 22f;
        Vector3 back = -transform.forward;
        float travelAngle = movement.sqrMagnitude > 0.09f
            ? Mathf.Clamp(Vector3.SignedAngle(back, -movement, Vector3.up), -29f, 29f) * stride : 0f;
        if (Vector3.Dot(movement, transform.forward) < -0.25f)
            travelAngle *= 0.25f;
        bool reset = !tailInPosition || teleported;
        float tipTravel = 0f, tipGround = float.NegativeInfinity;
        Vector3 pivot = Tail[0].position;
        int substeps = Mathf.Clamp(Mathf.CeilToInt(dt * 120f), 1, 8);
        float step = dt / substeps;
        float swayLead = 0f;
        float kick = reset ? 0f : tailKick;
        tailKick = 0f;
        for (int i = 0; i < Tail.Length; i++)
        {
            float distance = tailArc[i];
            // The base swings with the hips and the swing travels down the tail, so the tip answers
            // each step late and wider; the tail also lifts slightly after each footfall.
            float wave = Mathf.Cos(cycle - distance * 2.8f) * stride;
            float bob = Mathf.Sin(2f * cycle - 1.3f - distance * 2.2f) * stride;
            float yaw = Mathf.Lerp(0f, travelAngle, distance) - 7f * Ease(0.42f, 1f, distance) * (1f - stride)
                + Mathf.Lerp(10f, 24f, distance) * wave - turn * Mathf.Lerp(4f, 15f, distance)
                + inertia.x * Mathf.Lerp(2f, 7f, distance) + counter * (1f - distance * 0.55f);

            // Through the spin the tail is flung out behind the turn, dragging further back toward the tip, and
            // lifts off the ground to sweep at body height. When the body stops it keeps going and wraps round.
            float localPhase = sweepPhase - distance * 0.06f;
            float turnPoint = Mathf.InverseLerp(TailSweep.SpinStart, TailSweep.SpinEnd, localPhase);
            float spinSpeed = turnPoint > 0f && turnPoint < 1f ? 4f * turnPoint * (1f - turnPoint) : 0f;
            float coil = Pulse(localPhase, TailSweep.SpinStart - 0.01f, TailSweep.SpinStart + 0.14f);
            float overrun = Pulse(localPhase - (TailSweep.SpinEnd - 0.08f), 0.12f, 0.40f);
            float sweepWeight = Ease(0.02f, 0.18f, localPhase) * (1f - Ease(0.84f, 1.08f, localPhase));
            float strikeYaw = yaw * (1f - sweepWeight) + 18f * coil * distance
                - Mathf.Lerp(6f, 48f, distance) * spinSpeed + Mathf.Lerp(14f, 62f, distance) * overrun;
            float fling = Mathf.Max(spinSpeed, 0.6f * overrun);
            if (reset)
                tailYaw[i] = tailYawVelocity[i] = 0f;
            tailYaw[i] = Mathf.SmoothDampAngle(tailYaw[i], strikeYaw, ref tailYawVelocity[i],
                Mathf.Lerp(0.041f, 0.069f, distance), Mathf.Infinity, dt);

            // The tail is a chain of heavy, slightly springy segments: each one chases its pose a little behind
            // the segment in front of it and overshoots, so turns, stops and footfalls whip down to the tip.
            float idle = 1f - stride;
            yaw += idle * Mathf.Lerp(2f, 13f, distance)
                * (Mathf.PerlinNoise(Time.time * 0.23f + distance * 0.55f, 3.1f) - 0.5f) * 2f;
            if (i > 0)
                yaw += 0.55f * swayLead;
            float swayFrequency = Mathf.Lerp(13f, 6.5f, distance);
            float swayDamping = Mathf.Lerp(0.62f, 0.32f, distance);
            if (reset)
            {
                tailSway[i] = yaw;
                tailSwayVelocity[i] = 0f;
            }
            for (int s = 0; s < substeps; s++)
            {
                tailSwayVelocity[i] += (swayFrequency * swayFrequency * Mathf.DeltaAngle(tailSway[i], yaw)
                    - 2f * swayDamping * swayFrequency * tailSwayVelocity[i]) * step;
                tailSway[i] += tailSwayVelocity[i] * step;
            }
            tailSway[i] = Mathf.Clamp(tailSway[i], -75f, 75f);
            swayLead = tailSway[i] - yaw;
            Vector3 trail = Quaternion.AngleAxis(tailSway[i], Vector3.up) * back;
            Vector3 retained = Vector3.ProjectOnPlane(tailEndpoints[i] - pivot, Vector3.up);
            if (!reset && retained.sqrMagnitude > 0.0025f)
            {
                // Each segment is pulled from where it was in world space, with more drag near the ground.
                float pull = Mathf.Lerp(22f, grounded ? 3.4f : 9f, distance);
                Vector3 limited = Vector3.RotateTowards(trail, retained.normalized,
                    Mathf.Lerp(0.23f, 0.94f, distance), 0f);
                trail = Vector3.Slerp(limited, trail, 1f - Mathf.Exp(-dt * pull));
            }
            Vector3 strikeDirection = Quaternion.AngleAxis(tailYaw[i], Vector3.up) * back;
            Vector3 direction = Vector3.Slerp(trail, strikeDirection, sweepWeight);
            float length = tailLengths[i] * scale;
            Vector3 next = pivot + direction * length;
            // The tail curves down from the hips and lies flat along the ground for the rest of its length;
            // only the raised base bobs with the steps, so nothing humps up in the middle.
            float onGround = Ease(0f, 0.62f, distance);
            float clearance = Mathf.Lerp(0.43f, 0.04f, onGround);
            clearance += Mathf.Lerp(0.10f, 0.62f, distance) * fling * sweepWeight;
            clearance += (0.013f * lift - 0.045f * ignition) * distance + 0.03f * bob * (1f - onGround);
            float ground = position.y;
            if (grounded && Body && distance >= 0.12f &&
                Physics.Raycast(next + Vector3.up * 1.65f, Vector3.down, out var hit, 3.4f,
                    LayerIndex.world.mask, QueryTriggerInteraction.Ignore) && hit.normal.y > 0.5f)
            {
                ground = hit.point.y;
                if (i == Tail.Length - 1)
                    tipGround = ground;
            }
            float elevation = ground + clearance * scale - pivot.y;
            float pitch = Mathf.Asin(Mathf.Clamp(elevation / length, -0.54f, 0.52f)) * Mathf.Rad2Deg;
            pitch = Mathf.Lerp(pitch, -18f * (1f - distance) + 4f * wave, air);
            // The pitch settles on a heavy, critically damped spring so the tail never bounces off the ground;
            // a landing just slaps it down. The ground stops it from sinking in.
            float floorPitch = Mathf.Asin(Mathf.Clamp((ground + 0.02f * scale - pivot.y) / length, -0.9f, 0.9f))
                * Mathf.Rad2Deg;
            if (reset)
            {
                tailPitch[i] = pitch;
                tailPitchVelocity[i] = 0f;
            }
            else
            {
                tailPitchVelocity[i] += kick * -90f * (1f - air);
                float pitchFrequency = Mathf.Lerp(16f, 10f, distance);
                const float pitchDamping = 1f;
                for (int s = 0; s < substeps; s++)
                {
                    tailPitchVelocity[i] += (pitchFrequency * pitchFrequency * (pitch - tailPitch[i])
                        - 2f * pitchDamping * pitchFrequency * tailPitchVelocity[i]) * step;
                    tailPitch[i] += tailPitchVelocity[i] * step;
                }
                if (grounded && tailPitch[i] < floorPitch)
                {
                    tailPitch[i] = floorPitch;
                    tailPitchVelocity[i] = Mathf.Max(tailPitchVelocity[i], 0f);
                }
            }
            direction = Quaternion.AngleAxis(tailPitch[i], Vector3.Cross(direction, Vector3.up)) * direction;
            tailPivots[i] = pivot;
            tailDirections[i] = direction;
            pivot += direction * length;
            if (i == Tail.Length - 1)
                tipTravel = Vector3.ProjectOnPlane(pivot - tailEndpoints[i], Vector3.up).magnitude;
            tailEndpoints[i] = pivot;
        }
        tailInPosition = true;

        // Keep segment lengths fixed and orient each skin joint along the bisector of the adjoining segments.
        for (int i = 0; i < Tail.Length; i++)
        {
            Vector3 tangent = i == 0 ? tailDirections[i] : tailDirections[i - 1] + tailDirections[i];
            Tail[i].SetPositionAndRotation(tailPivots[i], Quaternion.LookRotation(tangent, Vector3.up) * tailRestFrames[i]);
        }
        if (!reset && sweepPhase > 1.14f && stride > 0.42f && Mathf.Abs(pivot.y - tipGround) < 0.14f &&
            tipTravel > 1.20f * dt && Time.time - lastTailDust > 0.47f)
        {
            lastTailDust = Time.time;
            RiftmawArt.DustAt(pivot, RiftmawArt.FootDust, 0.29f, out _);
        }
    }

    private void Footfall(Vector3 position, float strength)
    {
        footImpact = Mathf.Max(footImpact, strength);
        if (Time.time - lastFootfall < 0.20f)
            return;
        lastFootfall = Time.time;
        if (strength >= 0.3f)
            RiftmawArt.DustAt(position, RiftmawArt.FootDust, Mathf.Lerp(0.45f, 1.2f, strength), out _);
        if (strength >= 0.45f)
            Util.PlaySound("Play_titanboss_step", gameObject);
        // A short thud as the foot comes down, then a low rumble as the ground takes the weight.
        ShakeEmitter.CreateSimpleShakeEmitter(position, new Wave { amplitude = 0.15f * strength, frequency = 6f },
            0.16f, 28f, true);
        ShakeEmitter.CreateSimpleShakeEmitter(position, new Wave { amplitude = 0.05f * strength, frequency = 2.6f },
            0.42f, 34f, true);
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
    // Distance from the ankle to the ball of the foot, in the rig's local units. The heel rolls over it before lift-off.
    private const float BallOfFoot = 0.28f;
    private readonly Transform root, hip, knee, ankle;
    private readonly Vector3 restHip, restFoot, restUpper, restLower, kneeBend;
    private readonly float thigh, shin, kneeSign, kneeSplay;
    private Vector3 anchor, target, swingStart, touchdown, goal, smoothTarget, targetSpeed;
    private Quaternion anchorRotation, footRotation, swingRotation, touchdownRotation, goalRotation;
    private Vector3 attackOffset;
    private float attackToe, swingFrom, heelRoll, swingLift, swingFloor;
    private Vector3 trailDirection;
    private bool wasGrounded, wasSwinging;
    private float bearing;

    internal float Length => thigh + shin;

    internal RiftmawLeg(Transform root, Transform hip, Transform knee, Transform ankle, Transform otherAnkle)
    {
        this.root = root;
        this.hip = hip;
        this.knee = knee;
        this.ankle = ankle;
        // The sculpt stands mid-stride, so both feet share one neutral depth to keep the steps even.
        restHip = root.InverseTransformPoint(hip.position);
        restFoot = root.InverseTransformPoint(ankle.position);
        restFoot.z = 0.5f * (restFoot.z + root.InverseTransformPoint(otherAnkle.position).z);
        restUpper = knee.localPosition;
        restLower = ankle.localPosition;
        thigh = restUpper.magnitude;
        shin = restLower.magnitude;
        Vector3 chain = (restUpper + restLower).normalized;
        kneeBend = Vector3.ProjectOnPlane(restUpper, chain).normalized;
        // The knee stays in the leg's forward plane, keeping only a little of the sculpt's outward splay,
        // so a high, far-reaching step cannot swing it out sideways.
        Vector3 restKnee = root.InverseTransformDirection(hip.parent.TransformDirection(kneeBend));
        kneeSign = restKnee.z >= 0f ? 1f : -1f;
        kneeSplay = Mathf.Clamp(restKnee.x, -0.25f, 0.25f);
        anchor = target = goal = smoothTarget = ankle.position;
        anchorRotation = footRotation = goalRotation = root.rotation;
    }

    internal bool Plant(float phase, float duty, bool stepping, bool reset, bool grounded, Vector3 strideVector,
        float yaw, float stride, float air, float tuck, Vector3 strikeOffset, float toe, float settle,
        CharacterBody body, float kickSoles)
    {
        Vector3 neutral = root.TransformPoint(restFoot);
        float scale = root.lossyScale.y;
        // A trailing foot the hip can no longer reach, as on a slope, peels off early instead of being dragged.
        Vector3 fromHip = goal - hip.position;
        bool outOfReach = wasGrounded && !wasSwinging && !reset && phase > 0.80f * duty
            && fromHip.magnitude > 0.995f * Length * scale && Vector3.Dot(fromHip, strideVector) < 0f;
        // A planted foot the body has turned across its centre line steps out before the legs tangle.
        float side = Mathf.Sign(restFoot.x);
        bool crossing = wasGrounded && !wasSwinging && !reset
            && root.InverseTransformPoint(goal).x * side < 0.4f * Mathf.Abs(restFoot.x);
        bool swing = grounded && stepping && (wasSwinging ? phase >= swingFrom : phase >= duty || outOfReach || crossing);
        bool planted = grounded && wasGrounded && wasSwinging && !swing && stepping && !reset;
        float swingTime = 0f;
        if (!grounded)
        {
            target = root.TransformPoint(restFoot + new Vector3(0f, tuck * air, -0.14f * air));
            footRotation = root.rotation * Quaternion.Euler(24f * air, 0f, 0f);
            heelRoll = 0f;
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
                    swingFrom = Mathf.Min(phase, duty);
                    swingStart = reset || !wasGrounded ? anchor : target;
                    swingRotation = reset || !wasGrounded ? anchorRotation : footRotation;
                }
                swingTime = Mathf.InverseLerp(swingFrom, 1f, phase);
                if (!wasSwinging || swingTime < 0.40f)
                {
                    float anticipatedTurn = Mathf.Clamp(yaw * 0.10f / Mathf.Max(Time.deltaTime, 0.001f), -24f, 24f);
                    Quaternion rotation = Quaternion.AngleAxis(anticipatedTurn, Vector3.up) * root.rotation;
                    Vector3 turnLead = Vector3.ProjectOnPlane(rotation * restFoot - root.rotation * restFoot, Vector3.up);
                    // Land well ahead of where the hip will be at touchdown, so most of the stance is spent
                    // reaching forward under the body instead of trailing a straight leg behind it.
                    Vector3 lead = strideVector * ((1f - phase) + 0.46f * duty);
                    // Sideways steps keep each foot on its own side of the body.
                    // The rest pose stands the foot a little behind the hip; centre the stride on the hip itself
                    // so the sweep is split evenly in front and behind instead of running out of reach behind.
                    Vector3 underHip = Vector3.Project(root.TransformPoint(restHip + Vector3.forward * RiftmawRig.WalkLead) - neutral, strideVector.sqrMagnitude > 1e-4f ? strideVector : root.forward);
                    Vector3 landing = root.InverseTransformPoint(neutral + underHip * stride + turnLead * root.lossyScale.x + lead);
                    landing.x = side * Mathf.Max(landing.x * side, 0.75f * Mathf.Abs(restFoot.x));
                    touchdown = FindGround(root.TransformPoint(landing), rotation, body, out touchdownRotation);
                    // Slope shortening is already included in strideVector. Shortening
                    // the entire prediction again leaves the foot behind on descent.
                }

                // Lift the foot quickly off the ground, carry it forward, then reach and lower it for the landing.
                float sweep = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 0.94f, swingTime));
                float rise = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 0.43f, swingTime));
                // Hold the foot high, then drop it with accelerating weight into the stomp.
                float drop = Mathf.InverseLerp(0.52f, 1f, swingTime);
                float lower = drop * drop;
                float lift = rise * (1f - lower) * Mathf.Lerp(0.035f, 0.082f, stride) * Length * scale;
                swingLift = lift;
                float arc = 4f * sweep * (1f - sweep);
                target = Vector3.Lerp(swingStart, touchdown, sweep) + Vector3.up * lift
                    + root.right * (side * arc * 0.065f * Length * scale * stride);
                // On a slope or over a step the foot follows the line between its footprints but never dips under
                // the ground it is passing over, so it clears an edge without floating high above a long slope.
                swingFloor = FindGround(target, root.rotation, body, out _).y;
                target.y = Mathf.Max(target.y, swingFloor + 0.6f * lift);
                trailDirection = strideVector;
                // A foot that lifts off from under the body swings round the outside of the planted leg.
                Vector3 path = root.InverseTransformPoint(target);
                float inside = 0.6f * Mathf.Abs(restFoot.x) - path.x * side;
                if (inside > 0f)
                    target += root.right * (side * inside * rise * (1f - lower) * root.lossyScale.x);
                footRotation = Quaternion.Slerp(swingRotation, touchdownRotation, sweep);
                float releaseToe = Mathf.Sin(Mathf.PI * Mathf.InverseLerp(0f, 0.5f, swingTime));
                float extendHeel = Mathf.Sin(Mathf.PI * Mathf.InverseLerp(0.5f, 1f, swingTime));
                footRotation *= Quaternion.Euler((8f * releaseToe - 6f * extendHeel) * stride, 0f, 0f);
                heelRoll = 0f;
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
                else if (stepping && !reset && wasGrounded)
                {
                    anchor.y = FindGround(anchor, anchorRotation, body, out _).y;
                }
                if (!stepping)
                {
                    Vector3 restingFoot = FindGround(neutral, root.rotation, body, out Quaternion rotation);
                    anchor = Vector3.Lerp(anchor, restingFoot, settle);
                    anchorRotation = Quaternion.Slerp(anchorRotation, rotation, settle);
                }

                // Late in the stance the heel peels up and the foot rolls over the ball before it lifts.
                float stanceTime = phase < duty ? phase / duty : 1f;
                float roll = stepping ? 10f * stride * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.66f, 1f, stanceTime)) : 0f;
                heelRoll = Mathf.Lerp(heelRoll, roll, stepping ? 1f : settle);
                Vector3 ball = anchor + anchorRotation * new Vector3(0f, -restFoot.y, BallOfFoot) * scale;
                Quaternion peel = Quaternion.AngleAxis(heelRoll, anchorRotation * Vector3.right);
                target = ball + peel * (anchor - ball);
                footRotation = peel * anchorRotation;
            }
        }

        if (!swing || !grounded)
            swingLift = 0f;
        wasSwinging = swing;
        wasGrounded = grounded;
        // Weight fades off a lifting foot and onto a landing one, so the hips settle toward a far landing before
        // the foot arrives without ever jumping when a leg changes role.
        bearing = !grounded ? 0f : !swing ? 1f
            : Mathf.Max(1f - Mathf.SmoothStep(0f, 1f, swingTime / 0.25f), Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.45f, 0.85f, swingTime)));
        // Keep the normal gait anchor intact underneath the attack pose.
        float strikeResponse = 1f - Mathf.Exp(-Time.deltaTime * 65f);
        attackOffset = Vector3.Lerp(attackOffset, strikeOffset, strikeResponse);
        attackToe = Mathf.Lerp(attackToe, toe, strikeResponse);
        Vector3 horizontal = root.TransformVector(new Vector3(attackOffset.x, 0f, attackOffset.z));
        Vector3 up = grounded ? footRotation * Vector3.up : Vector3.up;
        Vector3 offset = Vector3.ProjectOnPlane(horizontal, up) + Vector3.up * (attackOffset.y * scale);
        goalRotation = Quaternion.AngleAxis(attackToe, up) * footRotation;
        if (!grounded && kickSoles > 0f)
            goalRotation = Quaternion.Slerp(goalRotation, root.rotation * Quaternion.Euler(-90f, 0f, 0f), kickSoles);
        // Every foot target passes through a short spring. A planted foot never moves, so it stays locked to the
        // ground, while a sudden change of plan (a reversal, a stop mid-step, a snap turn) eases in over a few frames.
        if (reset)
            (smoothTarget, targetSpeed) = (target, Vector3.zero);
        else
            smoothTarget = Vector3.SmoothDamp(smoothTarget, target, ref targetSpeed, 0.035f, Mathf.Infinity, Time.deltaTime);
        goal = smoothTarget + offset;
        return planted;
    }

    // How far the hip must drop for this supporting foot to stay within a slightly bent leg's reach.
    internal float Overreach()
    {
        if (bearing <= 0f)
            return 0f;
        float scale = root.lossyScale.y;
        float limit = 0.975f * Length * scale;
        Vector3 reach = goal - hip.position;
        float horizontal = new Vector2(reach.x, reach.z).magnitude;
        float clearance = horizontal < limit ? Mathf.Sqrt(limit * limit - horizontal * horizontal) : 0f;
        // Slopes need more room: a foot planted downhill would otherwise hang out of reach and drag.
        return bearing * Mathf.Clamp(-reach.y - clearance, 0f, 0.45f * Length * scale);
    }

    // A swinging foot passing under lowered hips skims lower instead of folding the knee up tight.
    // A foot lifting off far behind, as going downhill, folds in toward the hip instead of trailing on a
    // locked-straight leg while the body walks away from it.
    internal void Unfold()
    {
        float scale = root.lossyScale.y;
        Vector3 trail = goal - hip.position;
        float trailReach = 0.98f * Length * scale;
        if (wasSwinging && wasGrounded && Vector3.Dot(trail, trailDirection) < 0f && trail.magnitude > trailReach)
            goal = hip.position + trail.normalized * trailReach;
        if (swingLift <= 0f)
            return;
        float shortest = 0.81f * Length * scale;
        Vector3 reach = goal - hip.position;
        float horizontal = new Vector2(reach.x, reach.z).magnitude;
        if (horizontal >= shortest)
            return;
        float floor = Mathf.Sqrt(shortest * shortest - horizontal * horizontal);
        // Never down through the ground it is passing over, which a slope rising under the foot would allow.
        // Preserve clearance even when the hips dip on the opposite step.
        float clearance = 0.50f * swingLift;
        goal.y = Mathf.Max(goal.y - Mathf.Clamp(floor + reach.y, 0f, swingLift - clearance),
            Mathf.Min(goal.y, swingFloor + clearance));
    }

    // How far the hip can drop before this supporting leg folds past a heavy, open-kneed crouch.
    internal float Headroom()
    {
        if (wasSwinging || !wasGrounded)
            return float.PositiveInfinity;
        return Mathf.Max(0f, DropRoom(0.84f));
    }

    // Limit the ankle relative to its own moving hip. A late change of
    // direction or a high step can otherwise put the thigh almost horizontal.
    internal void LimitLead(float hill, CharacterBody body)
    {
        // An uphill foot left behind on descent can end up almost level with
        // the hip. Bring it under the body and sample the new ground height.
        if (hill > 0f)
        {
            var socket = root.TransformPoint(restHip);
            var offset = Vector3.ProjectOnPlane(goal - socket, Vector3.up);
            float limit = Length * root.lossyScale.y * Mathf.Lerp(1.1f, 0.36f, hill);
            if (offset.sqrMagnitude > limit * limit)
            {
                Vector3 near = goal + offset.normalized * (limit - offset.magnitude);
                Vector3 ground = FindGround(near, root.rotation, body, out _);
                near.y = ground.y + swingLift;
                goal = near;
            }
        }
        float length = root.lossyScale.y * Length;
        float lead = Vector3.Dot(goal - hip.position, root.forward) / length;
        if (lead > 0.40f)
        {
            float excess = lead - 0.40f;
            float limited = 0.40f + 0.08f * excess / (0.08f + excess);
            goal -= root.forward * ((lead - limited) * length);
        }
    }

    internal float WalkRoom()
    {
        float lead = Vector3.Dot(goal - hip.position, root.forward) / (Length * root.lossyScale.y);
        // Near extension at heel strike, more flex as the ankle passes underneath.
        float straightening = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.04f, 0.44f, lead));
        float minimum = Mathf.Lerp(0.89f, 0.91f, bearing);
        return DropRoom(Mathf.Lerp(minimum, 0.963f, straightening));
    }

    private float DropRoom(float fraction)
    {
        float shortest = fraction * Length * root.lossyScale.y;
        Vector3 reach = goal - hip.position;
        float horizontal = new Vector2(reach.x, reach.z).magnitude;
        float floor = horizontal < shortest ? Mathf.Sqrt(shortest * shortest - horizontal * horizontal) : 0f;
        return -reach.y - floor;
    }

    internal void Solve() => Solve(goal, goalRotation);

    private Vector3 FindGround(Vector3 position, Quaternion rotation, CharacterBody body, out Quaternion foot)
    {
        foot = rotation;
        if (!body)
            return position;

        float ankleHeight = restFoot.y * root.lossyScale.y;
        // Search about a leg length above and below the body's feet: a full stride up or down a steep slope lands
        // well outside a tight window, which left the foot hanging in the air or buried in the ground.
        float window = 1.4f * Length * root.lossyScale.y;
        Vector3 origin = new(position.x, body.footPosition.y + window, position.z);
        if (!Physics.Raycast(origin, Vector3.down, out var hit, 2f * window, LayerIndex.world.mask, QueryTriggerInteraction.Ignore)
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
        Vector3 right = hip.parent.InverseTransformDirection(root.right).normalized;
        Vector3 forward = Vector3.Cross(axis, right).normalized * kneeSign;
        Vector3 pole = Vector3.ProjectOnPlane(forward + right * kneeSplay, axis).normalized;
        if (pole.sqrMagnitude < 0.5f)
            pole = Vector3.ProjectOnPlane(kneeBend, axis).normalized;
        Vector3 upper = axis * along + pole * bend;
        Vector3 lower = axis * distance - upper;
        hip.localRotation = Quaternion.FromToRotation(restUpper, upper);
        knee.localRotation = Quaternion.FromToRotation(restLower, Quaternion.Inverse(hip.localRotation) * lower);
        ankle.localRotation = Quaternion.Inverse(knee.rotation) * rotation;
    }
}

public sealed class StompRing : MonoBehaviour
{
    public LineRenderer Main, Echo, Rise, RiseEcho;
    public float Radius, Height;
    private float time;

    private void Update()
    {
        time += Time.deltaTime;
        float age = time / 0.46f;
        if (age >= 1f && (!Rise || time >= 0.7f))
        {
            Destroy(gameObject);
            return;
        }
        Draw(Main, Mathf.Clamp01(age), Radius, 0.32f, 0.085f);
        Draw(Echo, Mathf.Clamp01((age - 0.13f) / 0.87f), Radius * 0.78f, 0.20f, 0.12f);
        if (Rise)
        {
            DrawRise(Rise, Mathf.Clamp01(time / 0.62f), 1f);
            DrawRise(RiseEcho, Mathf.Clamp01((time - 0.08f) / 0.6f), 0.72f);
        }
    }

    // Starts as a wide ring at the feet, then shoots up while drawing in and fading.
    private void DrawRise(LineRenderer ring, float phase, float scale)
    {
        ring.enabled = phase > 0f && phase < 1f;
        if (!ring.enabled) return;
        float climb = 1f - Mathf.Pow(1f - phase, 2.4f);
        float radius = Radius * scale * Mathf.Lerp(0.42f, 0.24f, climb);
        float height = 0.3f + Height * scale * climb;
        for (int i = 0; i < ring.positionCount; i++)
        {
            float angle = i * (2f * Mathf.PI / ring.positionCount);
            ring.SetPosition(i, new Vector3(Mathf.Cos(angle) * radius, height, Mathf.Sin(angle) * radius));
        }
        ring.widthMultiplier = 0.3f * scale * Mathf.Sin(Mathf.PI * Mathf.Min(1f, phase * 1.6f)) * (1f - phase);
    }

    private static void Draw(LineRenderer ring, float phase, float range, float width, float height)
    {
        ring.enabled = phase > 0f && phase < 1f;
        if (!ring.enabled) return;
        float radius = range * (1f - Mathf.Pow(1f - phase, 3f));
        for (int i = 0; i < ring.positionCount; i++)
        {
            float angle = i * (2f * Mathf.PI / ring.positionCount);
            ring.SetPosition(i, new Vector3(Mathf.Cos(angle) * radius, height, Mathf.Sin(angle) * radius));
        }
        ring.widthMultiplier = width * (1f - phase) * (1f - phase);
    }
}

internal static class RiftmawArt
{
    internal static GameObject FootDust, SlamDust, SlashFlash, HeavyFlash, KickBlast;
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
        PreviewLight("Preview Key", new Vector3(1.7f, 2.55f, 2.45f), new Color(1f, 0.92f, 0.82f), 7.2f, 8f);
        PreviewLight("Preview Face Fill", new Vector3(-1.6f, 1.65f, 1.9f), new Color(0.73f, 0.85f, 1f), 3.6f, 7f);
        PreviewLight("Preview Dorsal Rim", new Vector3(0.8f, 2.45f, -1.8f), new Color(0.72f, 0.87f, 1f), 4.6f, 7f);
        var framing = stage.gameObject.AddComponent<ModelPanelParameters>();
        framing.focusPointTransform = Node(stage, "Focus", new(0f, 1.01f, -0.04f));
        framing.cameraPositionTransform = Node(stage, "Camera", new(3.1f, 2.1f, 4.8f));
        framing.minDistance = 3.2f;
        framing.maxDistance = 9f;
        return stage.gameObject;

        void PreviewLight(string name, Vector3 position, Color color, float intensity, float range)
        {
            var light = Node(stage, name, position).gameObject.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = color;
            light.range = range;
            light.intensity = intensity;
            light.renderMode = LightRenderMode.ForcePixel;
            light.shadows = LightShadows.None;
        }
    }

    internal static RiftmawRig Create(Transform parent) => RiftmawModel.Create(parent);

    internal static Quaternion DustAt(Vector3 position, GameObject effect, float scale, out Vector3 surface)
    {
        surface = position;
        Quaternion rotation = Quaternion.identity;
        if (Physics.Raycast(position + Vector3.up * 0.32f, Vector3.down, out var hit,
            1.6f, LayerIndex.world.mask, QueryTriggerInteraction.Ignore) && hit.normal.y >= 0.45f)
        {
            surface = hit.point;
            rotation = Quaternion.FromToRotation(Vector3.up, hit.normal);
            if (effect)
                EffectManager.SpawnEffect(effect, new EffectData { origin = surface, rotation = rotation, scale = scale }, false);
        }
        return rotation;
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

    // An additive, soft-textured energy material on the game's own FX shader. Overlapping layers add up toward
    // white, so a beam reads as glowing plasma rather than flat ribbons. Null if the shader is unavailable.
    // A point back in the throat on the line of fire: halfway from the mouth to the neck joint.
    internal static Vector3 ThroatPoint(Vector3 mouth, Vector3 neck, Vector3 direction) =>
        mouth - direction * Mathf.Max(0f, Vector3.Dot(mouth - neck, direction)) * ThroatFraction;

    internal const float ThroatFraction = 0.5f;

    internal static Material Glow(string name, Texture texture)
    {
        Shader shader = Shader.Find("Hopoo Games/FX/Cloud Remap");
        if (!shader)
            return null;
        var material = new Material(shader) { name = name, mainTexture = texture };
        material.SetColor("_TintColor", Color.white);
        material.SetFloat("_Boost", 1f);
        material.SetFloat("_AlphaBoost", 1f);
        material.SetFloat("_AlphaBias", 0f);
        material.SetFloat("_InvFade", 0f);
        material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        material.SetFloat("_DstBlend", (float)BlendMode.One);
        material.SetFloat("_Cull", (float)CullMode.Off);
        material.SetFloat("_ZTest", (float)CompareFunction.LessEqual);
        material.SetFloat("_DisableRemapOn", 1f);
        material.SetFloat("_VertexColorOn", 1f);
        material.SetFloat("_VertexAlphaOn", 1f);
        foreach (string keyword in new[] { "DISABLEREMAP", "VERTEXCOLOR", "VERTEXALPHA" })
            material.EnableKeyword(keyword);
        material.renderQueue = 3000;
        return material;
    }

    // A ribbon texture: bright down the middle, fading softly to both edges, with faint streaks along its length.
    internal static Texture2D BeamTexture()
    {
        if (beamTexture)
            return beamTexture;
        const int length = 128, across = 32;
        var pixels = new Color32[length * across];
        for (int y = 0; y < across; y++)
        for (int x = 0; x < length; x++)
        {
            float v = (y + 0.5f) / across * 2f - 1f;
            float body = Mathf.Exp(-v * v * 4.2f) - Mathf.Exp(-4.2f);
            float streak = Mathf.PerlinNoise(x / (float)length * 6f, v * 2.3f + 4.1f) * 0.45f
                + Mathf.PerlinNoise(x / (float)length * 16f, v * 5f + 9.7f) * 0.25f;
            float alpha = Mathf.Clamp01(body / (1f - Mathf.Exp(-4.2f)) * (0.62f + streak));
            pixels[y * length + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(255f * alpha));
        }
        beamTexture = new Texture2D(length, across, TextureFormat.RGBA32, false)
        {
            name = "Atomic beam glow",
            filterMode = FilterMode.Bilinear,
            wrapModeU = TextureWrapMode.Repeat,
            wrapModeV = TextureWrapMode.Clamp
        };
        beamTexture.SetPixels32(pixels);
        beamTexture.Apply(false, true);
        return beamTexture;
    }

    private static Texture2D beamTexture;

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

    internal static Material PreviewMaterial(Material skin)
    {
        var material = new Material(skin) { name = skin.name + " (character select)" };
        material.SetTexture("_EmTex", skin.mainTexture);
        material.SetFloat("_EmPower", 1f);
        material.SetColor("_EmColor", skin.color * 0.8f);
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

    // Painted icons (Icons/*.raw: width, height, then RGBA rows bottom-up), falling back to the procedural ones.
    internal static Sprite Icon(string key)
    {
        string file = key switch
        {
            "Portrait" => "Portrait0",
            "Portrait 2019" => "Portrait1",
            "Portrait 2024" => "Portrait2",
            _ => key
        };
        using (var stream = typeof(RiftmawArt).Assembly.GetManifestResourceStream($"Riftmaw.Icons.{file}.raw"))
        {
            if (stream != null)
            {
                var bytes = new byte[stream.Length];
                int read = 0;
                while (read < bytes.Length)
                    read += stream.Read(bytes, read, bytes.Length - read);
                int width = System.BitConverter.ToInt32(bytes, 0), height = System.BitConverter.ToInt32(bytes, 4);
                var pixels = new Color32[width * height];
                for (int i = 0; i < pixels.Length; i++)
                    pixels[i] = new Color32(bytes[8 + i * 4], bytes[9 + i * 4], bytes[10 + i * 4], bytes[11 + i * 4]);
                var painted = new Texture2D(width, height, TextureFormat.RGBA32, true) { name = "Riftmaw " + key, wrapMode = TextureWrapMode.Clamp };
                painted.SetPixels32(pixels);
                painted.Apply(true, false);
                return Sprite.Create(painted, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f));
            }
        }
        return ProceduralIcon(key);
    }

    private static Sprite ProceduralIcon(string key)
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
                "KICK" => Mathf.Abs(p.y - p.x * 0.37f) < 0.16f && p.x > -0.60f && p.x < 0.58f ||
                    p.x > 0.27f && p.x < 0.70f && Mathf.Abs(p.y - 0.25f) < 0.26f,
                "BLAST" => p.magnitude < 0.26f || Mathf.Abs(p.magnitude - 0.57f) < 0.09f ||
                    Mathf.Min(Mathf.Abs(p.x), Mathf.Abs(p.y)) < 0.06f && p.magnitude < 0.76f,
                "BEAM" => Mathf.Abs(p.y - p.x * 0.48f) < 0.15f && Mathf.Abs(p.x) < 0.73f ||
                    (p - new Vector2(-0.50f, -0.24f)).sqrMagnitude < 0.11f,
                "Portrait" or "Portrait 2019" or "Portrait 2024" => Mathf.Abs(p.x) * 0.9f + Mathf.Abs(p.y + 0.07f) * 1.25f < 0.68f ||
                    Mathf.Abs(p.x) > 0.31f && Mathf.Abs(p.x) < 0.58f && p.y > 0.17f && p.y < 0.57f,
                _ => Mathf.Abs(p.x) * 1.5f + Mathf.Abs(p.y) < 0.70f &&
                    Mathf.Abs(p.x) * 1.5f + Mathf.Abs(p.y) > 0.32f
            };
            if (mark)
                color = key is "CLAW" or "STOMP" or "KICK" ? new Color(0.92f, 0.59f, 0.34f) : Ice;
            if (mark && key == "Portrait 2019")
                color = new Color(0.21f, 0.51f, 1f);
            if (mark && key == "Portrait 2024")
                color = new Color(1f, 0.28f, 0.64f);
            if (key is "Portrait" or "Portrait 2019" or "Portrait 2024" && Mathf.Abs(p.y - 0.04f) < 0.072f &&
                Mathf.Abs(p.x) > 0.16f && Mathf.Abs(p.x) < 0.42f)
                color = new Color(0.04f, 0.12f, 0.13f);
            pixels[y * size + x] = color;
        }
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
    }
}
