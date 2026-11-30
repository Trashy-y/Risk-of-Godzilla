using EntityStates;
using RoR2;
using UnityEngine;
using UnityEngine.Networking;

namespace Riftmaw;

public sealed class Reactor : MonoBehaviour
{
    public float Heat { get; private set; }
    public RiftmawRig Rig;
    private float sinceHit;
    private float comboExpires;
    private int combo;

    private void FixedUpdate()
    {
        sinceHit += Time.fixedDeltaTime;
        if (sinceHit > 5f)
            Heat = Mathf.Max(0f, Heat - 9f * Time.fixedDeltaTime);
    }

    internal void AddHeat(float amount)
    {
        if (amount <= 0f)
            return;
        sinceHit = 0f;
        Heat = Mathf.Min(100f, Heat + amount);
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
        DamageType damageType, BlastAttack.CustomFilter filter = null)
    {
        var result = new BlastAttack
        {
            attacker = gameObject,
            inflictor = gameObject,
            teamIndex = GetTeam(),
            attackerFiltering = AttackerFiltering.NeverHitSelf,
            position = center,
            radius = radius,
            baseDamage = damageStat * multiplier,
            baseForce = force,
            procCoefficient = proc,
            crit = RollCrit(),
            damageType = new DamageTypeCombo(damageType, DamageTypeExtended.Generic, GetSkillDamageSource()),
            falloffModel = BlastAttack.FalloffModel.None,
            losType = BlastAttack.LoSType.NearestHit,
            filterCallback = filter
        }.Fire();
        return result.hitCount;
    }

    public override void OnExit()
    {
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
    private bool hit;

    public override void OnEnter()
    {
        base.OnEnter();
        strike = Reactor.NextClaw();
        duration = (strike == 2 ? 1.02f : 0.75f) / Mathf.Max(0.2f, attackSpeedStat);
        PoseStrike(0f);
    }

    public override void FixedUpdate()
    {
        base.FixedUpdate();
        float progress = Mathf.Clamp01(fixedAge / duration);
        bool bite = strike == 2;
        float contact = bite ? BiteContact : Contact;
        PoseStrike(progress);
        float commitment = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.10f, contact, progress))
            * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(contact + 0.10f, 1f, progress)));
        SetMovement(inputBank.moveVector * Mathf.Lerp(0.76f, 0.39f, commitment), Facing);
        if (!hit && progress >= contact)
        {
            hit = true;
            int targets = 0;
            if (isAuthority)
            {
                Vector3 center = characterBody.corePosition + Facing * (bite ? 2.95f : 2.45f);
                targets = Blast(center, bite ? 3.5f : 4.1f, bite ? 3.9f : 2.05f, 1f, 240f, DamageType.Generic,
                    target => Vector3.Dot(target.healthComponent.body.corePosition - characterBody.corePosition, Facing) > -0.65f);
                if (targets > 0)
                    Reactor.AddHeat(bite ? 19f : 10f);
            }
            Util.PlaySound(bite ? "Play_lemurian_bite_attack" : "Play_bison_headbutt_attack_swing", gameObject);
            if (targets > 0)
                Util.PlaySound("Play_grandParent_attack1_boulderSmall_impact", gameObject);
            Reactor.Rig.AttackImpact(bite ? (targets > 0 ? 0.145f : 0.081f) : (targets > 0 ? 0.088f : 0.042f));
            if (bite)
                Reactor.Rig.BraceDust(false, 0.64f);
        }
        if (isAuthority && progress >= 1f)
            outer.SetNextStateToMain();
    }

    private void PoseStrike(float progress) =>
        Reactor.Rig.Pose(strike == 2 ? KaijuAction.Bite : KaijuAction.Claw, progress, 1f / duration, strike == 1);
}

public sealed class TailSweep : RiftmawSkill
{
    internal const float Contact = 0.56f;
    private float duration;
    private bool hit;

    public override void OnEnter()
    {
        base.OnEnter();
        duration = 1.30f / Mathf.Max(0.2f, attackSpeedStat);
        Reactor.Rig.Pose(KaijuAction.Tail, 0f, 1f / duration);
    }

    public override void FixedUpdate()
    {
        base.FixedUpdate();
        float progress = Mathf.Clamp01(fixedAge / duration);
        Reactor.Rig.Pose(KaijuAction.Tail, progress, 1f / duration);
        float release = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.72f, 1f, progress));
        SetMovement(inputBank.moveVector * Mathf.Lerp(0.34f, 0.66f, release), Facing);
        if (!hit && progress >= Contact)
        {
            hit = true;
            int targets = 0;
            if (isAuthority)
            {
                Vector3 center = characterBody.corePosition;
                targets = Blast(center, 8.15f, 4.25f, 1f, 1700f, DamageType.Generic,
                    target =>
                    {
                        Vector3 offset = Vector3.ProjectOnPlane(target.healthComponent.body.corePosition - center, Vector3.up);
                        return offset.sqrMagnitude < 3.24f || Vector3.Dot(offset.normalized, Facing) < 0.44f;
                    });
                if (targets > 0)
                    Reactor.AddHeat(10f + 5f * Mathf.Min(5, targets));
            }
            Util.PlaySound("Play_moonBrother_swing_horizontal", gameObject);
            if (targets > 0)
                Util.PlaySound("Play_grandParent_attack1_boulderLarge_impact", gameObject);
            Reactor.Rig.AttackImpact(targets > 0 ? 0.205f : 0.11f);
            Reactor.Rig.BraceDust(false, 0.93f);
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
    private Vector3 travel;
    private bool landed;
    private float landedAt;

    public override void OnEnter()
    {
        base.OnEnter();
        travel = inputBank.moveVector.sqrMagnitude > 0.05f ? inputBank.moveVector.normalized : Facing;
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
            landedAt = fixedAge;
            if (isAuthority)
            {
                int targets = Blast(characterBody.footPosition + Vector3.up * 0.4f, 9.5f, 5.6f, 1f, 1475f, DamageType.Stun1s);
                if (targets > 0)
                    Reactor.AddHeat(18f + 4f * Mathf.Min(4, targets));
            }
            Reactor.Rig.Shockwave(characterBody.footPosition + Vector3.up * 0.15f, 9.5f);
        }

        SetMovement(Vector3.zero, travel);
        float recovery = Mathf.Clamp01((fixedAge - landedAt) / RecoveryDuration);
        Reactor.Rig.Pose(KaijuAction.Stomp, Contact + recovery * (1f - Contact), (1f - Contact) / RecoveryDuration);
        if (isAuthority && recovery >= 1f)
            outer.SetNextStateToMain();
    }

    public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.Pain;
}

public sealed class AtomicBreath : RiftmawSkill
{
    private const float Charge = 0.68f;
    private const float Interval = 0.18f;
    private const float Range = 75f;
    private float fireTime = -1f;
    private float channel;
    private float nextTick;
    private float heat;

    public override void OnEnter()
    {
        base.OnEnter();
        Reactor.Rig.Pose(KaijuAction.Charge, 0f, 1f / Charge);
        Util.PlaySound("Play_titanboss_R_laser_preshoot", gameObject);
    }

    public override void FixedUpdate()
    {
        base.FixedUpdate();
        Ray aim = GetAimRay();
        SetMovement(Vector3.zero, Vector3.ProjectOnPlane(aim.direction, Vector3.up).normalized);
        if (isAuthority)
            characterMotor.velocity = new Vector3(0f, characterMotor.velocity.y, 0f);

        if (fixedAge < Charge)
        {
            Reactor.Rig.Pose(KaijuAction.Charge, fixedAge / Charge, 1f / Charge);
            return;
        }
        if (fireTime < 0f)
        {
            fireTime = fixedAge;
            nextTick = fireTime;
            heat = Reactor.Discharge();
            channel = 1.2f + 2.6f * heat;
            Util.PlaySound("Play_titanboss_R_laser_shoot", gameObject);
            Reactor.Rig.AttackImpact(Mathf.Lerp(0.135f, 0.18f, heat));
        }

        Reactor.Rig.Pose(KaijuAction.Beam, Mathf.Clamp01((fixedAge - fireTime) / channel), 1f / channel);
        Vector3 target = aim.GetPoint(Range);
        if (Physics.Raycast(aim, out var sightHit, Range, LayerIndex.world.mask, QueryTriggerInteraction.Ignore))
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
            new BulletAttack
            {
                owner = gameObject,
                weapon = gameObject,
                origin = origin,
                aimVector = direction,
                bulletCount = 1,
                damage = damageStat * 1.2f,
                damageType = new DamageTypeCombo(DamageType.Generic, DamageTypeExtended.Generic, DamageSource.Special),
                procCoefficient = 0.35f,
                isCrit = RollCrit(),
                radius = 0.68f,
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

    public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.Pain;
}

