using EntityStates;
using RoR2;
using UnityEngine;
using UnityEngine.Networking;

namespace Riftmaw;

public sealed class Reactor : MonoBehaviour
{
    private const float HeatGainMultiplier = 0.52f;

    public float Heat { get; private set; }

    public RiftmawRig Rig;
    private float comboExpires;
    private int combo;

    internal void AddHeat(float amount)
    {
        if (amount <= 0f)
            return;
        Heat = Mathf.Min(100f, Heat + amount * HeatGainMultiplier);
    }

    internal float Discharge()
    {
        float fraction = Heat / 100f;
        Heat = 0f;
        return fraction;
    }

    internal int NextClaw()
    {
        if (Time.fixedTime >= comboExpires)
            combo = 0;
        int strike = combo;
        combo = (combo + 1) % 3;
        comboExpires = Time.fixedTime + 1.85f;
        return strike;
    }
}

public abstract class RiftmawSkill : BaseSkillState
{
    protected Reactor Reactor;
    protected Vector3 Facing;
    private PlaytestLog.Cast recordedCast;

    protected void RecordCast(string skill)
    {
        if (isAuthority) recordedCast = PlaytestLog.Begin(characterBody, Reactor, skill, GetSkillDamageSource());
    }

    protected void RecordContact(string kind) => recordedCast?.Contact(kind, Reactor.Heat);

    protected void RecordBeamTick() => recordedCast?.BeamTick();

    public override void OnEnter()
    {
        base.OnEnter();
        Reactor = GetComponent<Reactor>();
        Facing = Vector3.ProjectOnPlane(GetAimRay().direction, Vector3.up).normalized;
        if (Facing.sqrMagnitude < 0.01f)
            Facing = characterDirection.forward;
        characterBody.SetAimTimer(2f);
    }

    protected void SetMovement(Vector3 moveDirection, Vector3 facing)
    {
        if (!isAuthority)
            return;
        characterMotor.moveDirection = moveDirection;
        if (facing.sqrMagnitude > 0.001f)
            characterDirection.moveVector = facing;
    }

    protected int Blast(Vector3 center, float radius, float multiplier, float proc, float force,
        DamageType damageType, BlastAttack.CustomFilter filter = null, Vector3 bonusForce = default,
        System.Collections.Generic.HashSet<HealthComponent> struck = null, bool? critical = null,
        AttackerFiltering filtering = AttackerFiltering.NeverHitSelf)
    {
        var result = new BlastAttack
        {
            attacker = gameObject,
            inflictor = gameObject,
            teamIndex = GetTeam(),
            attackerFiltering = filtering,
            position = center,
            radius = radius,
            baseDamage = damageStat * multiplier,
            baseForce = force,
            bonusForce = bonusForce,
            procCoefficient = proc,
            crit = critical ?? RollCrit(),
            damageType = new DamageTypeCombo(damageType, DamageTypeExtended.Generic, GetSkillDamageSource()),
            falloffModel = BlastAttack.FalloffModel.None,
            losType = BlastAttack.LoSType.NearestHit,
            filterCallback = filter
        }.Fire();
        if (struck != null && result.hitCount > 0)
            for (int i = 0; i < result.hitCount; i++)
            {
                var hurt = result.hitPoints[i].hurtBox;
                if (hurt) struck.Add(hurt.healthComponent);
            }
        return result.hitCount;
    }

    public override void OnExit()
    {
        if (Reactor) recordedCast?.End(fixedAge, Reactor.Heat);
        if (Reactor && Reactor.Rig)
            Reactor.Rig.ClearAction();
        base.OnExit();
    }

    public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.PrioritySkill;
}

public sealed class RendingClaws : RiftmawSkill
{
    internal const float Contact = 0.47f;
    internal const float BiteContact = 0.49f;
    private int strike;
    private float duration;
    private float biteLift;
    private bool hit, planted;

    public override void OnEnter()
    {
        base.OnEnter();
        strike = Reactor.NextClaw();
        if (strike == 2)
            biteLift = Mathf.InverseLerp(0.12f, 0.68f, GetAimRay().direction.y);
        duration = (strike == 2 ? 1.02f : 0.75f) / Mathf.Max(0.2f, attackSpeedStat);
        RecordCast(strike == 2 ? "Bite" : strike == 0 ? "Claw1" : "Claw2");
        PoseStrike(0f);
    }

    public override void FixedUpdate()
    {
        base.FixedUpdate();
        float progress = Mathf.Clamp01(fixedAge / duration);
        bool bite = strike == 2;
        float contact = bite ? BiteContact : Contact;
        PoseStrike(progress);
        if (!bite && !planted && progress >= contact - 0.14f)
        {
            planted = true;
            Reactor.Rig.BraceDust(strike == 1, 0.48f);
        }
        float commitment = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.10f, contact, progress))
            * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(contact + 0.10f, 1f, progress)));
        SetMovement(inputBank.moveVector * Mathf.Lerp(0.76f, 0.39f, commitment), Facing);
        if (!hit && progress >= contact)
        {
            hit = true;
            RecordContact("swing");
            int targets = 0;
            Vector3 center = characterBody.corePosition + Facing * (bite ? 2.95f : 2.45f);
            if (bite)
                center += Vector3.up * (1.65f * biteLift);
            if (isAuthority)
            {
                targets = Blast(center, bite ? 3.5f : 4.1f, bite ? 3.9f : 2.05f, 1f, 240f, DamageType.Generic,
                    target => Vector3.Dot(target.healthComponent.body.corePosition - characterBody.corePosition, Facing) > -0.65f);
                if (targets > 0)
                    Reactor.AddHeat(bite ? 19f : 10f);
            }
            Util.PlaySound(bite ? "Play_lemurian_bite_attack" : "Play_bison_headbutt_attack_swing", gameObject);
            if (targets > 0)
            {
                Util.PlaySound("Play_grandParent_attack1_boulderSmall_impact", gameObject);
                RiftmawRig.ImpactFlash(bite ? RiftmawArt.HeavyFlash : RiftmawArt.SlashFlash, center, Facing, bite ? 3.4f : 2.8f);
            }
            if (targets > 0)
                Reactor.Rig.BraceOnContact(bite ? 0.95f : 0.62f);
            Reactor.Rig.AttackImpact(bite ? (targets > 0 ? 0.145f : 0.081f) : (targets > 0 ? 0.088f : 0.042f));
            if (bite) Reactor.Rig.BraceDust(false, 0.64f);
        }
        if (isAuthority && progress >= 1f)
            outer.SetNextStateToMain();
    }

    private void PoseStrike(float progress) =>
        Reactor.Rig.Pose(strike == 2 ? KaijuAction.Bite : KaijuAction.Claw, progress, 1f / duration, strike == 1, biteLift);
}

public sealed class TailSweep : RiftmawSkill
{
    // The body makes one full clockwise turn between these points, so the tail sweeps a whole circle.
    internal const float SpinStart = 0.22f;
    internal const float SpinEnd = 0.72f;
    private readonly System.Collections.Generic.HashSet<HealthComponent> victims = new();
    private readonly float[] previous = new float[3], current = new float[3];
    private float lastPhase;
    private bool? sweepCrit;
    private int sampledFrame = -1;

    private bool InSweep(HealthComponent target)
    {
        if (target == healthComponent || !target.body || victims.Contains(target)) return false;
        Vector3 offset = Vector3.ProjectOnPlane(target.body.corePosition - characterBody.corePosition, Vector3.up);
        float distance = offset.magnitude;
        if (distance < 1.35f) return true;
        int band = distance < 3f ? 0 : distance < 6f ? 1 : 2;
        float angle = Vector3.SignedAngle(-Facing, offset, Vector3.up);
        float half = 0.5f * Mathf.Abs(current[band] - previous[band]);
        float margin = Mathf.Atan2(1.35f, distance) * Mathf.Rad2Deg;
        return Mathf.Abs(Mathf.DeltaAngle(angle, (previous[band] + current[band]) * 0.5f)) <= half + margin;
    }

    private void Sweep(float progress)
    {
        if (sampledFrame == Time.frameCount && progress < 0.88f) return;
        sampledFrame = Time.frameCount;
        sweepCrit ??= RollCrit();
        // Unwrap the rendered joints around the expected turn to cover skipped frames.
        var rig = Reactor.Rig;
        for (int i = 0; i < 3; i++)
        {
            previous[i] = current[i];
            Transform joint = rig.Tail[(rig.Tail.Length - 1) * (i + 1) / 3];
            Vector3 sample = i == 2 ? joint.TransformPoint(rig.TailTipOffset) : joint.position;
            float observed = Vector3.SignedAngle(-Facing,
                Vector3.ProjectOnPlane(sample - characterBody.corePosition, Vector3.up), Vector3.up);
            float expected = 360f * SpinTurn(progress);
            current[i] = expected + Mathf.Clamp(Mathf.DeltaAngle(expected, observed), -75f, 75f);
            if (progress >= 0.88f) current[i] = Mathf.Max(360f, current[i]);
        }
        int before = victims.Count;
        // The game only consults a filter callback in CustomFilter mode; without it every enemy in range is hit each frame.
        Blast(characterBody.corePosition, 9.5f, 4.25f, 1f, 3800f, DamageType.Generic,
            target => InSweep(target.healthComponent), Vector3.up * 1600f, victims, sweepCrit, AttackerFiltering.CustomFilter);
        if (victims.Count == before) return;
        Reactor.AddHeat((before == 0 ? 10f : 0f) + 5f * (Mathf.Min(5, victims.Count) - Mathf.Min(5, before)));
        if (before != 0) return;
        Util.PlaySound("Play_grandParent_attack1_boulderLarge_impact", gameObject);
        Reactor.Rig.BraceOnContact(0.85f);
        Reactor.Rig.AttackImpact(0.205f);
    }
    private float duration;
    private bool hit, swung;

    internal static float SpinTurn(float progress) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(SpinStart, SpinEnd, progress));

    public override void OnEnter()
    {
        base.OnEnter();
        RecordCast("TailSweep");
        duration = 1.40f / Mathf.Max(0.2f, attackSpeedStat);
        Reactor.Rig.Pose(KaijuAction.Tail, 0f, 1f / duration);
    }

    public override void FixedUpdate()
    {
        base.FixedUpdate();
        float progress = Mathf.Clamp01(fixedAge / duration);
        Reactor.Rig.Pose(KaijuAction.Tail, progress, 1f / duration);
        float release = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.74f, 1f, progress));
        Vector3 heading = Quaternion.AngleAxis(360f * SpinTurn(progress), Vector3.up) * Facing;
        SetMovement(inputBank.moveVector * Mathf.Lerp(0.3f, 0.66f, release), heading);
        if (isAuthority)
            characterDirection.forward = heading;
        if (!swung && progress >= SpinStart)
        {
            swung = true;
            RecordContact("sweep");
            Util.PlaySound("Play_moonBrother_swing_horizontal", gameObject);
        }
        if (isAuthority && progress >= SpinStart && lastPhase < 0.88f)
            Sweep(progress);
        lastPhase = progress;
        if (!hit && progress >= 0.50f)
        {
            hit = true;
            Reactor.Rig.BraceDust(false, 0.93f);
            if (victims.Count == 0) Reactor.Rig.AttackImpact(0.09f);
        }
        if (isAuthority && progress >= 1f)
            outer.SetNextStateToMain();
    }
}

public sealed class SeismicStomp : RiftmawSkill
{
    internal const float Contact = 0.5f;
    private const float LungeDuration = 0.46f;
    private const float RecoveryDuration = 0.66f;
    // The top of the blast sphere reaches 14.5 m above the feet.
    private const float ColumnLift = 2.5f, ColumnRadius = 12f;
    private Vector3 travel;
    private bool landed;
    private float landedAt;

    public override void OnEnter()
    {
        base.OnEnter();
        travel = inputBank.moveVector.sqrMagnitude > 0.05f ? inputBank.moveVector.normalized : Facing;
        RecordCast("SeismicStomp");
        Reactor.Rig.Pose(KaijuAction.Stomp, 0f);
    }

    public override void FixedUpdate()
    {
        base.FixedUpdate();
        if (!landed)
        {
            SetMovement(travel, travel);
            float approach = Mathf.Clamp01(fixedAge / LungeDuration);
            Reactor.Rig.Pose(KaijuAction.Stomp, (Contact - 0.02f) * approach);
            if (isAuthority && fixedAge <= LungeDuration)
            {
                float drive = Mathf.SmoothStep(0.48f, 1.97f, Mathf.InverseLerp(0.04f, 0.32f, fixedAge));
                Vector3 velocity = travel * (moveSpeedStat * drive);
                velocity.y = characterMotor.isGrounded ? characterMotor.velocity.y :
                    Mathf.Min(characterMotor.velocity.y, -Mathf.Lerp(12f, 32f, fixedAge / 0.13f));
                characterMotor.velocity = velocity;
            }
            else if (isAuthority && !characterMotor.isGrounded)
            {
                Vector3 velocity = characterMotor.velocity;
                velocity.y = Mathf.Min(-32f, velocity.y);
                characterMotor.velocity = velocity;
            }
            if (fixedAge < LungeDuration || !characterMotor.isGrounded)
                return;
            landed = true;
            RecordContact("landed");
            landedAt = fixedAge;
            if (isAuthority)
            {
                // The shock also rolls straight up as a column over the footprint, so low fliers above the
                // ring are caught too. One taller blast, trimmed back to the ground ring's reach plus the column,
                // so nothing is hit twice.
                Vector3 foot = characterBody.footPosition;
                Vector3 ground = foot + Vector3.up * 0.4f;
                int targets = Blast(foot + Vector3.up * ColumnLift, ColumnRadius, 5.6f, 1f, 1475f, DamageType.Stun1s,
                    target =>
                    {
                        Vector3 core = target.healthComponent.body.corePosition;
                        Vector3 rel = core - foot;
                        float across = new Vector2(rel.x, rel.z).magnitude;
                        return (core - ground).magnitude <= 10.5f || (rel.y > 0f && across <= 9.5f);
                    });
                if (targets > 0)
                    Reactor.AddHeat(18f + 4f * Mathf.Min(4, targets));
            }
            Reactor.Rig.Shockwave(Reactor.Rig.RightAnkle.position, 9.5f, stomp: true);
        }

        SetMovement(Vector3.zero, travel);
        float recovery = Mathf.Clamp01((fixedAge - landedAt) / RecoveryDuration);
        Reactor.Rig.Pose(KaijuAction.Stomp, Contact + recovery * (1f - Contact), (1f - Contact) / RecoveryDuration);
        if (isAuthority && recovery >= 1f)
            outer.SetNextStateToMain();
    }

    public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.Pain;
}

public sealed class AtomicBreathInput : RiftmawSkill
{
    internal const float HoldThreshold = 0.30f;

    public override void FixedUpdate()
    {
        base.FixedUpdate();
        if (!isAuthority)
            return;

        SetMovement(inputBank.moveVector, Facing);
        bool held = inputBank.skill4.down;
        if (held && fixedAge < HoldThreshold)
            return;

        outer.SetNextState(new AtomicBreath { QuickShot = !held, activatorSkillSlot = activatorSkillSlot });
    }

    public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.Pain;
}

// Atomic Blast's slot works the same way: a tap fires Atomic Breath's quick aimed shot, which keeps the Heat
// and can pick off fliers, while holding winds up the Heat-spending blast.
public sealed class AtomicBlastInput : RiftmawSkill
{
    public override void FixedUpdate()
    {
        base.FixedUpdate();
        if (!isAuthority)
            return;

        SetMovement(inputBank.moveVector, Facing);
        bool held = inputBank.skill4.down;
        if (held && fixedAge < AtomicBreathInput.HoldThreshold)
            return;

        outer.SetNextState(held
            ? new AtomicBlast { activatorSkillSlot = activatorSkillSlot }
            : new AtomicBreath { QuickShot = true, SlotCooldown = AtomicBlast.Cooldown, activatorSkillSlot = activatorSkillSlot });
    }

    public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.Pain;
}

public sealed class AtomicBreath : RiftmawSkill
{
    // Damage per tick climbs with the Heat spent, on top of the longer channel.
    internal const float DamagePerTick = 0.95f;
    internal const float MaxDamagePerTick = 1.25f;
    internal const float SkywardDamage = 3.40f;
    // The skyward beam is drawn far up into the sky; damage still lands in the area around Godzilla.
    private const float SkywardReach = 260f;
    internal const float AirAimThreshold = 0.34202f;
    internal const float RegularCooldown = 10f;
    internal const float QuickCooldown = 5.5f;
    internal const float AimedMoveFraction = 0.30f;
    private const float RegularCharge = 0.45f;
    private const float QuickCharge = 0.12f;
    private const float QuickChannel = 0.42f;
    private const float Interval = 0.18f;
    private const float Range = 75f;
    internal const float SkywardRadius = 18f;
    internal const float SkywardPulseInterval = 0.48f;
    private float fireTime = -1f;
    private float channel;
    private float nextTick;
    private float heat;
    private bool fullHeat, skyward, receivedMode;
    internal bool QuickShot { get; set; }
    // The full cooldown of the slot that fired this shot, so a quick shot from either special recharges in the same time.
    internal float SlotCooldown { get; set; } = RegularCooldown;
    private float Charge => QuickShot ? QuickCharge : skyward ? 0.94f : RegularCharge;

    public override void OnEnter()
    {
        base.OnEnter();
        if (!receivedMode)
        {
            fullHeat = !QuickShot && Reactor.Heat >= 100f;
            skyward = fullHeat && GetAimRay().direction.y < AirAimThreshold;
        }
        RecordCast(QuickShot ? "QuickShot" : skyward ? "SkywardBreath" : "AimedBreath");
        Reactor.Rig.SetBreathMode(skyward, QuickShot);
        Reactor.Rig.Pose(KaijuAction.Charge, 0f, 1f / Charge);
        Util.PlaySound("Play_titanboss_R_laser_preshoot", gameObject);
    }

    public override void FixedUpdate()
    {
        base.FixedUpdate();
        Ray aim = GetAimRay();
        bool canMove = !QuickShot && !skyward && fixedAge >= Charge;
        Vector3 move = canMove ? inputBank.moveVector * AimedMoveFraction : Vector3.zero;
        SetMovement(move, skyward ? Facing : Vector3.ProjectOnPlane(aim.direction, Vector3.up).normalized);
        if (isAuthority && !canMove)
            characterMotor.velocity = new Vector3(0f, characterMotor.velocity.y, 0f);

        if (fixedAge < Charge)
        {
            Reactor.Rig.Pose(KaijuAction.Charge, fixedAge / Charge, 1f / Charge);
            return;
        }
        if (fireTime < 0f)
        {
            RecordContact("beam-start");
            fireTime = fixedAge;
            nextTick = fireTime;
            heat = QuickShot ? 0f : Reactor.Discharge();
            if (fullHeat)
                heat = 1f;
            channel = QuickShot ? QuickChannel : 1.2f + 2.6f * heat;
            Util.PlaySound("Play_titanboss_R_laser_shoot", gameObject);
            Reactor.Rig.BraceOnContact(skyward ? 1f : Mathf.Lerp(0.45f, 0.8f, heat));
            Reactor.Rig.AttackImpact(skyward ? 0.27f : Mathf.Lerp(0.10f, 0.21f, heat));
        }

        Reactor.Rig.Pose(KaijuAction.Beam, Mathf.Clamp01((fixedAge - fireTime) / channel), 1f / channel);
        if (skyward)
        {
            Vector3 originUp = Reactor.Rig.Mouth.position;
            bool indoors = Physics.Raycast(originUp, Vector3.up, out var ceiling, SkywardReach,
                LayerIndex.world.mask, QueryTriggerInteraction.Ignore);
            Reactor.Rig.DrawBeam(indoors ? ceiling.point : originUp + Vector3.up * SkywardReach,
                indoors ? ceiling.normal : Vector3.zero, 1f);
            if (fixedAge >= nextTick && nextTick < fireTime + channel)
            {
                nextTick += SkywardPulseInterval;
                Reactor.Rig.BraceOnContact(0.38f);
                if (isAuthority)
                {
                    RecordBeamTick();
                    Blast(characterBody.corePosition, SkywardRadius, SkywardDamage, 0.35f, 75f, DamageType.Generic);
                }
            }
            if (isAuthority && fixedAge >= fireTime + channel)
                outer.SetNextStateToMain();
            return;
        }
        Vector3 target = aim.GetPoint(Range);
        int aimMask = LayerIndex.world.mask;
        if (QuickShot)
            aimMask |= LayerIndex.entityPrecise.mask;
        if (Physics.Raycast(aim, out var sightHit, Range, aimMask, QueryTriggerInteraction.Ignore))
            target = sightHit.point;
        Vector3 origin = Reactor.Rig.Mouth.position;
        Vector3 direction = (target - origin).normalized;
        if (Vector3.Dot(direction, aim.direction) < 0.1f)
            direction = aim.direction;
        bool hitWorld = Physics.Raycast(origin, direction, out var worldHit, Range, LayerIndex.world.mask, QueryTriggerInteraction.Ignore);
        if (hitWorld)
            target = worldHit.point;
        else
            target = origin + direction * Range;

        Reactor.Rig.DrawBeam(target, hitWorld ? worldHit.normal : Vector3.zero, heat);
        if (isAuthority && fixedAge >= nextTick && nextTick < fireTime + channel)
        {
            nextTick += Interval;
            RecordBeamTick();
            new BulletAttack
            {
                owner = gameObject,
                weapon = gameObject,
                origin = origin,
                aimVector = direction,
                bulletCount = 1,
                damage = damageStat * Mathf.Lerp(DamagePerTick, MaxDamagePerTick, heat),
                damageType = new DamageTypeCombo(DamageType.Generic, DamageTypeExtended.Generic, DamageSource.Special),
                procCoefficient = 0.35f,
                isCrit = RollCrit(),
                radius = Mathf.Lerp(0.55f, 1.25f, heat),
                maxDistance = Range,
                falloffModel = BulletAttack.FalloffModel.None,
                stopperMask = LayerIndex.world.mask,
                smartCollision = true,
                queryTriggerInteraction = QueryTriggerInteraction.UseGlobal
            }.Fire();
        }
        if (isAuthority && fixedAge >= fireTime + channel)
            outer.SetNextStateToMain();
    }

    public override void OnSerialize(NetworkWriter writer)
    {
        base.OnSerialize(writer);
        writer.Write(QuickShot);
        writer.Write(fullHeat);
        writer.Write(skyward);
    }

    public override void OnDeserialize(NetworkReader reader)
    {
        base.OnDeserialize(reader);
        QuickShot = reader.ReadBoolean();
        fullHeat = reader.ReadBoolean();
        skyward = reader.ReadBoolean();
        receivedMode = true;
        if (Reactor)
            Reactor.Rig.SetBreathMode(skyward, QuickShot);
    }

    public override void OnExit()
    {
        // Accelerate the shared stock after a quick shot without modifying the equipped skill.
        if (isAuthority && QuickShot && fireTime >= 0f && activatorSkillSlot &&
            activatorSkillSlot.stock < activatorSkillSlot.maxStock)
        {
            float interval = activatorSkillSlot.cooldownRemaining + activatorSkillSlot.rechargeStopwatch;
            activatorSkillSlot.rechargeStopwatch += interval * Mathf.Max(0f, 1f - QuickCooldown / SlotCooldown);
        }
        base.OnExit();
    }

    public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.Pain;
}

public sealed class FlyingDropkick : RiftmawSkill
{
    internal const float LaunchPose = 0.22f;
    internal const float ImpactPose = 0.62f;
    private const float Windup = 0.27f;
    private const float FlightDrive = 1.2f;
    private const float Recovery = 0.85f;
    // Fraction of gravity cancelled while sailing, so the kick skims along low and carries a long way.
    private const float Glide = 0.55f;
    private readonly Collider[] contacts = new Collider[24];
    private float launchedAt = -1f;
    private float landedAt = -1f;
    private float driveSpeed;
    private bool struck;

    public override void OnEnter()
    {
        base.OnEnter();
        if (inputBank.moveVector.sqrMagnitude > 0.05f)
            Facing = inputBank.moveVector.normalized;
        RecordCast("FlyingDropkick");
        Reactor.Rig.Pose(KaijuAction.Dropkick, 0f);
    }

    public override void FixedUpdate()
    {
        base.FixedUpdate();
        SetMovement(Vector3.zero, Facing);
        if (fixedAge < Windup)
        {
            Reactor.Rig.Pose(KaijuAction.Dropkick, LaunchPose * fixedAge / Windup, LaunchPose / Windup);
            return;
        }
        if (launchedAt < 0f)
        {
            launchedAt = fixedAge;
            driveSpeed = Mathf.Clamp(moveSpeedStat * 4.4f, 24f, 38f);
            if (isAuthority)
            {
                float lift = characterMotor.isGrounded ? 11.5f : 7f;
                characterMotor.Motor.ForceUnground(0.13f);
                characterMotor.velocity = Facing * driveSpeed + Vector3.up * lift;
            }
            Util.PlaySound("Play_moonBrother_swing_horizontal", gameObject);
            Reactor.Rig.BraceDust(false, 0.88f);
        }

        if (landedAt < 0f)
        {
            float flight = fixedAge - launchedAt;
            float drive = struck ? 0.78f : Mathf.SmoothStep(0f, 0.92f, Mathf.Clamp01(flight / 0.65f));
            Reactor.Rig.Pose(KaijuAction.Dropkick, Mathf.Lerp(LaunchPose, ImpactPose, drive));

            bool grounded = flight > 0.17f && characterMotor.isGrounded;
            Vector3 feet = characterBody.corePosition + Facing * 2.25f - Vector3.up * 0.45f;
            if (!struck && flight > 0.10f &&
                (grounded || HasEnemy(feet) || Physics.SphereCast(characterBody.corePosition, 0.58f, Facing,
                    out _, 1.9f, LayerIndex.world.mask, QueryTriggerInteraction.Ignore)))
            {
                struck = true;
                RecordContact(grounded ? "landed" : "impact");
                Vector3 center = grounded ? characterBody.footPosition + Facing * 1.35f + Vector3.up * 0.38f : feet;
                if (isAuthority)
                {
                    int targets = Blast(center, 6.8f, 6.4f, 1f, 1700f, DamageType.Stun1s);
                    if (targets > 0)
                        Reactor.AddHeat(20f + 4f * Mathf.Min(4, targets));
                    // Bounce back off whatever was kicked, the way a movie monster rebounds off its foe.
                    characterMotor.velocity = grounded
                        ? Facing * 1.7f + Vector3.up * Mathf.Min(0f, characterMotor.velocity.y)
                        : -Facing * 5f + Vector3.up * 6f;
                }
                Reactor.Rig.Shockwave(center, 6.8f);
                RiftmawRig.ImpactFlash(RiftmawArt.HeavyFlash, center, Facing, 4.5f);
                RiftmawRig.ImpactFlash(RiftmawArt.KickBlast, grounded ? characterBody.footPosition + Facing * 1.35f : center,
                    Facing, 6.8f);
                Reactor.Rig.AttackImpact(0.22f);
            }
            if (!grounded)
            {
                if (isAuthority && !struck && flight <= FlightDrive)
                {
                    float momentum = 1f - 0.2f * drive * drive;
                    float glide = -Physics.gravity.y * Glide * Time.fixedDeltaTime;
                    characterMotor.velocity = Facing * (driveSpeed * momentum) + Vector3.up * (characterMotor.velocity.y + glide);
                }
                return;
            }
            landedAt = fixedAge;
        }

        float settle = Mathf.Clamp01((fixedAge - landedAt) / Recovery);
        if (settle == 0f)
        {
            Reactor.Rig.BraceDust(true, 1.35f);
            Reactor.Rig.BraceDust(false, 1.35f);
            Reactor.Rig.AttackImpact(0.14f);
        }
        if (isAuthority && settle < 0.27f && characterMotor.isGrounded)
            characterMotor.velocity = Facing * Mathf.SmoothStep(2.6f, 0f, settle / 0.27f) + Vector3.up * characterMotor.velocity.y;
        Reactor.Rig.Pose(KaijuAction.Dropkick, Mathf.Lerp(ImpactPose, 1f, settle), (1f - ImpactPose) / Recovery);
        if (isAuthority && settle >= 1f)
            outer.SetNextStateToMain();
    }

    private bool HasEnemy(Vector3 position)
    {
        int count = Physics.OverlapSphereNonAlloc(position, 2.3f, contacts, LayerIndex.entityPrecise.mask,
            QueryTriggerInteraction.Collide);
        for (int i = 0; i < count; i++)
        {
            var hurt = contacts[i].GetComponent<HurtBox>();
            if (hurt && hurt.healthComponent && hurt.healthComponent.alive &&
                hurt.teamIndex != GetTeam())
                return true;
        }
        return false;
    }

    public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.Pain;
}

public sealed class AtomicBlast : RiftmawSkill
{
    internal const float MinimumDamage = 9f;
    internal const float PartialHeatCeiling = 16f;
    internal const float FullHeatDamage = 20.5f;
    internal const float Cooldown = 14f;
    internal const float FullHeatRadius = 18f;
    internal const float PartialHeatRadius = 16f;
    // The button is held for the tap window before the wind-up starts, including it in the total cast time.
    internal const float CastTime = 3.9f;
    private const float Charge = CastTime - AtomicBreathInput.HoldThreshold;
    internal const float FlashDuration = 0.43f;
    internal const float FullHeatGuardLead = 0.60f;
    internal const float Recovery = 0.70f;
    private const float Range = 86f;
    private float firedAt = -1f;
    private Vector3 target;
    private float heat;
    private bool fullHeat, receivedTier;
    private bool guarding;

    private void SetGuard(bool active)
    {
        if (!NetworkServer.active || !characterBody || guarding == active)
            return;
        // Own one stack so interrupting this cast preserves other sources of immunity.
        if (active)
            characterBody.AddBuff(RoR2Content.Buffs.HiddenInvincibility);
        else
            characterBody.RemoveBuff(RoR2Content.Buffs.HiddenInvincibility);
        guarding = active;
    }

    public override void OnExit()
    {
        SetGuard(false);
        base.OnExit();
    }

    public override void OnEnter()
    {
        base.OnEnter();
        if (!receivedTier)
            fullHeat = Reactor.Heat >= 100f;
        RecordCast(fullHeat ? "FullHeatAtomicBlast" : "AtomicBlast");
        Reactor.Rig.SetBlastMode(fullHeat, Reactor.Heat / 100f);
        Reactor.Rig.Pose(KaijuAction.Charge, 0f, 1f / Charge);
        Util.PlaySound("Play_titanboss_R_laser_preshoot", gameObject);
    }

    public override void FixedUpdate()
    {
        base.FixedUpdate();
        Ray aim = GetAimRay();
        Vector3 aimFacing = Vector3.ProjectOnPlane(aim.direction, Vector3.up).normalized;
        SetMovement(Vector3.zero, firedAt < 0f ? aimFacing : Facing);
        if (isAuthority)
            characterMotor.velocity = Vector3.up * characterMotor.velocity.y;

        SetGuard(firedAt < 0f
            ? fixedAge >= Charge - (fullHeat ? FullHeatGuardLead : 0f)
            : fixedAge - firedAt < FlashDuration);
        if (fixedAge < Charge)
        {
            Reactor.Rig.Pose(KaijuAction.Charge, fixedAge / Charge, 1f / Charge);
            return;
        }
        if (firedAt < 0f)
        {
            RecordContact("detonation");
            firedAt = fixedAge;
            if (aimFacing.sqrMagnitude > 0.001f)
                Facing = aimFacing;
            heat = Reactor.Discharge();
            FindImpact(aim, out Vector3 aimPoint, out _);
            Vector3 origin = Reactor.Rig.Mouth.position;
            Vector3 direction = (aimPoint - origin).normalized;
            if (Vector3.Dot(direction, aim.direction) < 0.1f)
                direction = aim.direction;
            FindImpact(new Ray(origin, direction), out target, out Vector3 normal);
            // The cloud keeps its size; only the damage reach is tighter than the visual.
            float radius = fullHeat ? 24f : Mathf.Lerp(12.5f, 20f, heat);
            float reach = fullHeat ? FullHeatRadius : Mathf.Lerp(12.5f, PartialHeatRadius, heat);
            if (isAuthority)
                Blast(target + normal * 0.38f, reach,
                    fullHeat ? FullHeatDamage : Mathf.Lerp(MinimumDamage, PartialHeatCeiling, heat), 1f,
                    fullHeat ? 350f : 1050f, DamageType.Generic);
            Reactor.Rig.AtomicDetonation(target, normal, radius, heat, fullHeat, GetTeam());
        }

        float elapsed = fixedAge - firedAt;
        Reactor.Rig.Pose(KaijuAction.Blast, Mathf.Clamp01(elapsed / Recovery), 1f / Recovery);
        if (elapsed < FlashDuration)
            Reactor.Rig.DrawBeam(target, Vector3.zero, heat);
        if (isAuthority && elapsed >= Recovery)
            outer.SetNextStateToMain();
    }

    public override void OnSerialize(NetworkWriter writer)
    {
        base.OnSerialize(writer);
        writer.Write(fullHeat);
    }

    public override void OnDeserialize(NetworkReader reader)
    {
        base.OnDeserialize(reader);
        fullHeat = reader.ReadBoolean();
        receivedTier = true;
    }

    private void FindImpact(Ray ray, out Vector3 point, out Vector3 normal)
    {
        float distance = Range;
        point = ray.GetPoint(distance);
        normal = Vector3.zero;
        if (Physics.Raycast(ray, out var wall, distance, LayerIndex.world.mask, QueryTriggerInteraction.Ignore))
        {
            distance = wall.distance;
            point = wall.point;
            normal = wall.normal;
        }
        foreach (var hit in Physics.RaycastAll(ray, distance, LayerIndex.entityPrecise.mask, QueryTriggerInteraction.Collide))
        {
            var hurt = hit.collider.GetComponent<HurtBox>();
            if (hit.distance >= distance || !hurt || !hurt.healthComponent || !hurt.healthComponent.alive ||
                hurt.teamIndex == GetTeam())
                continue;
            distance = hit.distance;
            point = hit.point;
            normal = Vector3.zero;
        }
    }

    public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.Pain;
}
