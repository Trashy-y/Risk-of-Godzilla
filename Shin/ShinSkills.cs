using System.Collections.Generic;
using System.Linq;
using EntityStates;
using RoR2;
using RoR2.Skills;
using UnityEngine;
using UnityEngine.Networking;

namespace Riftmaw.Shin;

// Plays an attack clip and lands its hits at the moments and in the shapes the clip was animated with.
public abstract class ShinSkill : BaseSkillState
{
    private protected ShinRig Rig;
    private protected ShinCore Core;
    private protected ShinClip Clip;
    protected Vector3 Facing;
    protected float Rate;
    private float started, travelled;
    private bool critical;
    private bool[] begun;
    private float[] nextTick;
    private HashSet<HealthComponent>[] struck;
    private readonly List<Vector3> points = new();

    protected float Now => (fixedAge - started) * Rate;
    protected float Size => Rig.Scale;
    protected Vector3 Feet => characterBody.footPosition;

    protected abstract string Animation { get; }
    protected virtual bool Atomic => false;
    protected virtual float Walking => 0.45f;
    protected virtual float Turning => Core.Form == 2 ? 190f : Core.Form == 3 ? 120f : 75f;
    protected virtual float Proc => 1f;
    // Slow as he is, a hit that opens a combo must not throw its victim out of reach of the next one.
    protected virtual float Force(int hit) => 300f;
    protected virtual DamageType Effect => DamageType.Generic;
    protected abstract float Damage(int hit);
    // Seconds between repeats inside one long hit; zero strikes each enemy once.
    protected virtual float Repeat(int hit) => 0f;
    // How far above his feet a hit reaches, before his size. Lift is how far up he is aiming, from 0 to 0.85.
    protected virtual float Tall(float lift) => 3.4f;
    protected virtual void Swing(int hit) { }
    protected virtual void Landed(int hit, int enemies) { }

    public override void OnEnter()
    {
        base.OnEnter();
        Core = GetComponent<ShinCore>();
        Rig = Core.Rig;
        Facing = Vector3.ProjectOnPlane(GetAimRay().direction, Vector3.up).normalized;
        if (Facing.sqrMagnitude < 0.01f) Facing = characterDirection.forward;
        characterBody.SetAimTimer(2f);
        Rate = Mathf.Max(0.3f, attackSpeedStat);
        Begin(Animation);
        if (Voice != null) ShinSound.Play(Voice, gameObject);
    }

    private protected void Begin(string name, float blend = 0.12f)
    {
        Clip = Rig.Act(name, Rate, blend);
        started = fixedAge;
        travelled = 0f;
        critical = RollCrit();
        begun = new bool[Clip.Hits.Length];
        nextTick = new float[Clip.Hits.Length];
        struck = Clip.Hits.Select(_ => new HashSet<HealthComponent>()).ToArray();
    }

    public override void FixedUpdate()
    {
        base.FixedUpdate();
        Steer();
        Strike(Now);
        if (!struckGround && Now >= Impact)
        {
            struckGround = true;
            Smash();
        }
        if (isAuthority && Now >= Clip.Next) Finish();
    }

    // When the blow reaches the ground, for those that do, and what happens there.
    protected virtual float Impact => float.MaxValue;
    protected virtual void Smash() { }

    // The wind of his tail going by lifts the dust under it.
    private protected void DragTail(float from, float to)
    {
        Vector3 tip = Rig.TailTip;
        if (Now < from || Now > to || dragged == 0f)
        {
            lastTip = tip;
            dragged = 1f;
            return;
        }
        // Laid down by distance, not by time: the tip of a swing crosses his whole width in a blink.
        Vector3 moved = tip - lastTip;
        int puffs = Mathf.Min(10, (int)(moved.magnitude / (0.55f * Size)));
        if (puffs == 0) return;
        for (int i = 1; i <= puffs; i++)
            ShinImpact.Skid(lastTip + moved * (i / (float)puffs), moved / Mathf.Max(GetDeltaTime(), 0.001f), Size, 1.15f);
        lastTip = tip;
    }

    private Vector3 lastTip;
    private float dragged;
    private bool struckGround;

    // What he lets out as the attack begins, if anything.
    protected virtual string Voice => null;

    protected virtual void Finish() => outer.SetNextStateToMain();

    protected void Steer()
    {
        if (!isAuthority) return;
        Vector3 aim = Vector3.ProjectOnPlane(GetAimRay().direction, Vector3.up).normalized;
        if (aim.sqrMagnitude > 0.01f)
            Facing = Vector3.RotateTowards(Facing, aim, Turning * Mathf.Deg2Rad * GetDeltaTime(), 0f);
        characterDirection.moveVector = Facing;
        if (Clip.Upper || Clip.Loops) characterMotor.moveDirection = inputBank.moveVector * Walking;
        else
        {
            // Whole-body attacks carry him exactly as far as they were animated to.
            characterMotor.moveDirection = Vector3.zero;
            characterDirection.forward = Facing;
            float travel = Clip.TravelAt(Now);
            characterMotor.rootMotion += Facing * ((travel - travelled) * Size);
            travelled = travel;
        }
    }

    protected void Strike(float time)
    {
        for (int i = 0; i < Clip.Hits.Length; i++)
        {
            var hit = Clip.Hits[i];
            if (hit.Shape == HitShape.Seek || time < hit.From || begun[i] && time > hit.To) continue;
            if (!begun[i])
            {
                begun[i] = true;
                nextTick[i] = hit.From;
                Swing(i);
            }
            if (!isAuthority) continue;
            float every = Repeat(i);
            if (every > 0f)
            {
                if (time < nextTick[i]) continue;
                // Counted from when it was due, so quick repeats keep up with high attack speed.
                nextTick[i] += every;
                struck[i].Clear();
            }
            Land(i, hit);
        }
    }

    private void Land(int index, ShinHit hit)
    {
        float lift = Mathf.Clamp(GetAimRay().direction.y, -0.2f, 0.85f);
        float reach = hit.Reach * Size * 1.12f, tall = Tall(Mathf.Max(0f, lift)) * Size;
        var victims = struck[index];
        points.Clear();
        int count = ShinDamage.Blast(characterBody, Feet + Vector3.up * (1.2f * Size), Mathf.Sqrt(reach * reach + tall * tall),
            Damage(index), Proc, Force(index), Effect, Atomic, GetSkillDamageSource(), Inside, victims, critical, Facing * Force(index), points);
        if (count == 0) return;
        for (int i = 0; i < Mathf.Min(points.Count, 3); i++)
            if (Repeat(index) <= 0f) ShinImpact.Hit(Rig, points[i], Facing, Mathf.Clamp(Damage(index) / 4f, 0.7f, 1.4f));
        Landed(index, count);

        bool Inside(HurtBox box)
        {
            if (victims.Contains(box.healthComponent)) return false;
            Vector3 offset = box.collider.ClosestPoint(Feet + Vector3.up * (1.2f * Size)) - Feet;
            Vector3 flat = Vector3.ProjectOnPlane(offset, Vector3.up);
            float distance = flat.magnitude;
            if (distance > reach) return false;
            if (hit.Shape == HitShape.Circle) return offset.y < tall;
            float height = offset.y - Mathf.Max(0f, lift) * distance * 1.2f;
            if (height < -2f * Size || height > tall) return false;
            if (hit.Shape == HitShape.Line)
                return Vector3.Dot(flat, Facing) > -0.5f && Mathf.Abs(Vector3.Dot(flat, Vector3.Cross(Vector3.up, Facing))) < hit.Size * 0.5f * Size + 0.6f;
            return distance < 1.1f * Size || Vector3.Angle(flat, Facing) < hit.Size * 0.5f + 8f;
        }
    }

    private protected void Slam(float strength, float ahead = 0f)
    {
        ShinImpact.Slam(Feet + Facing * (ahead * Size), Size, Mathf.Min(1f, 0.7f * strength));
        ShinSound.Play(strength > 1.2f ? "crash" : "slam", gameObject);
        Rig.Shake(0.22f * strength, 0.4f, 45f);
    }

    public override void OnExit()
    {
        if (Rig && Clip != null) Rig.Release(Clip.Name);
        base.OnExit();
    }

    public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.PrioritySkill;
}

// ---------------------------------------------------------------- Form 2

public sealed class SnappingBite : ShinSkill
{
    private int strike;
    protected override string Animation => (strike = Core.NextStrike(3, 2.4f)) switch { 0 => "Bite1", 1 => "Bite2", _ => "Chomp" };
    protected override float Damage(int hit) => strike == 2 ? 4.2f : 2.2f;
    // He is low, but he can throw his long neck up at what flies over him.
    protected override float Tall(float lift) => 3.4f + 2.5f * lift;
    protected override float Walking => strike == 2 ? 0.35f : 0.6f;
    protected override float Force(int hit) => strike == 2 ? 450f : 100f;
    protected override void Swing(int hit) => ShinSound.Play(strike == 2 ? "chomp" : "bite", gameObject);
    protected override void Landed(int hit, int enemies)
    {
        ShinSound.Play("hit", gameObject);
        Rig.Shake(strike == 2 ? 0.2f : 0.08f, 0.2f, 25f);
    }
}

public sealed class GillBurst : ShinSkill
{
    private bool pooled;
    protected override string Animation => "GillBurst";
    protected override bool Atomic => true;
    protected override float Proc => 0.35f;
    protected override float Force(int hit) => 60f;
    protected override float Walking => 0.3f;
    protected override DamageType Effect => DamageType.IgniteOnHit;
    protected override float Damage(int hit) => 0.9f;
    protected override float Repeat(int hit) => 0.1f;
    // The jets go where he aims, and spread out as they climb.
    protected override float Tall(float lift) => 3.4f + 4f * lift;
    protected override void Swing(int hit) => ShinSound.Play("gush", gameObject);

    public override void OnExit()
    {
        Rig.Rise = 0f;
        base.OnExit();
    }

    public override void FixedUpdate()
    {
        base.FixedUpdate();
        Rig.Rise = Mathf.Clamp(GetAimRay().direction.y, 0f, 0.85f) * 1.2f;
        if (Now >= Clip.Hits[0].From && Now <= Clip.Hits[0].To + 0.2f)
            for (int i = 0; i < 2; i++)
                ShinImpact.Steam(Rig.At(Rig.Model.Gills[Random.Range(0, Rig.Model.Gills.Length)]) + (Facing + Vector3.up * Rig.Rise) * (Random.Range(0f, 2.5f) * Size), (Facing + Vector3.up * Rig.Rise) * (Random.Range(2f, 6f) * Size), Size);
        if (pooled || Now < 1.15f) return;
        pooled = true;
        Vector3 spot = Feet + Facing * (3.6f * Size);
        if (!Physics.Raycast(spot + Vector3.up * 3f, Vector3.down, out var ground, 12f, LayerIndex.world.mask, QueryTriggerInteraction.Ignore)) return;
        Rig.Spill(ground.point, 3.2f * Size);
        if (isAuthority) ShinPool.Spawn(characterBody, ground.point, 3.4f * Size, 6f, GetSkillDamageSource());
    }
}

public sealed class BellySlide : ShinSkill
{
    protected override string Animation => "BellySlide";
    protected override float Damage(int hit) => 4.5f;
    protected override float Force(int hit) => 1100f;
    protected override float Turning => 70f;
    protected override void Swing(int hit)
    {
        Slam(0.8f, 1f);
        ShinSound.Play("slide", gameObject);
    }

    // He ploughs a furrow of dust the whole way.
    public override void FixedUpdate()
    {
        base.FixedUpdate();
        if (Now < Clip.Hits[0].From || Now > Clip.Hits[0].To + 0.25f || !isGrounded) return;
        Vector3 side = Vector3.Cross(Vector3.up, Facing) * (0.9f * Size);
        ShinImpact.Skid(Feet + side + Facing * Size, (Facing + side) * 5f, Size, 1.1f);
        ShinImpact.Skid(Feet - side + Facing * Size, (Facing - side) * 5f, Size, 1.1f);
    }
    protected override void Landed(int hit, int enemies) => ShinSound.Play("hit", gameObject);
}

public sealed class DeathThroes : ShinSkill
{
    protected override string Animation => "DeathThroes";
    protected override string Voice => "cry_2";
    protected override float Damage(int hit) => hit == Clip.Hits.Length - 1 ? 6.5f : 3f;
    protected override float Force(int hit) => hit == Clip.Hits.Length - 1 ? 1400f : 0f;
    protected override float Turning => 40f;
    protected override DamageType Effect => DamageType.Stun1s;
    protected override void Swing(int hit)
    {
        if (hit == Clip.Hits.Length - 1) Slam(1.5f, 0.8f);
        else ShinSound.Play("whoosh", gameObject);
    }

    public override void FixedUpdate()
    {
        base.FixedUpdate();
        DragTail(Clip.Hits[0].From - 0.1f, Clip.Hits[^1].To);
    }
}

// ---------------------------------------------------------------- Form 3

public sealed class LurchingMaul : ShinSkill
{
    private int strike;
    protected override string Animation => (strike = Core.NextStrike(3, 3f)) switch { 0 => "MaulLeft", 1 => "MaulRight", _ => "MaulSlam" };
    protected override string Voice => strike == 2 ? "cry_3" : null;
    protected override float Damage(int hit) => strike == 2 ? 6f : 3.2f;
    // He rears up to snap at whatever flies over him.
    protected override float Tall(float lift) => 3.4f + 3f * lift;
    protected override float Walking => 0.4f;
    protected override float Force(int hit) => strike == 2 ? 700f : 200f;
    protected override void Swing(int hit)
    {
        ShinSound.Play(strike == 2 ? "chomp" : "whoosh", gameObject);
        if (strike == 2) Slam(0.9f, 2.4f);
    }
    protected override void Landed(int hit, int enemies) => ShinSound.Play("hit", gameObject);
}

public sealed class TailWhip : ShinSkill
{
    protected override string Animation => "TailWhip";
    protected override float Damage(int hit) => 6.5f;
    // The tail comes down from high overhead, through anything in the air above the line.
    protected override float Tall(float lift) => 8f;
    protected override float Force(int hit) => 900f;
    protected override DamageType Effect => DamageType.Stun1s;
    protected override void Swing(int hit)
    {
        ShinSound.Play("crack", gameObject);
    }
    protected override float Impact => Clip.Mark("impact");
    protected override void Smash()
    {
        // The whole length of it comes down at once.
        ShinImpact.Slam(Rig.TailTip, Size, 0.9f);
        ShinImpact.Slam(Feet + Facing * (2.6f * Size), Size, 0.5f);
        ShinSound.Play("slam", gameObject);
        Rig.Shake(0.34f, 0.4f, 50f);
    }

    public override void FixedUpdate()
    {
        base.FixedUpdate();
        DragTail(0.85f, 1.3f);
    }
}

public sealed class Collapse : ShinSkill
{
    protected override string Animation => "Collapse";
    protected override string Voice => "cry_3";
    protected override float Damage(int hit) => 6f;
    protected override float Force(int hit) => 1300f;
    protected override float Turning => 50f;
    protected override DamageType Effect => DamageType.Stun1s;
    protected override void Swing(int hit) => Slam(1.6f, 2.2f);
}

public sealed class Meltdown : ShinSkill
{
    private uint sputter;
    private ShinBreath breath;
    private float held;
    private bool paid;
    protected override string Animation => "Meltdown";
    protected override bool Atomic => true;
    protected override float Proc => 0.4f;
    protected override float Force(int hit) => 60f;
    protected override float Turning => 55f;
    protected override DamageType Effect => DamageType.IgniteOnHit;
    protected override float Damage(int hit) => Clip.Hits[hit].Shape == HitShape.Circle ? 1f : 2.2f;
    protected override float Repeat(int hit) => Clip.Hits[hit].Shape == HitShape.Circle ? 0.16f : 0.1f;

    protected override void Swing(int hit)
    {
        if (Clip.Hits[hit].Shape == HitShape.Circle)
            ShinSound.Play("steam", gameObject);
        else sputter = ShinSound.Play("sputter", gameObject);
        Rig.Shake(0.2f, 0.8f, 40f);
    }

    public override void FixedUpdate()
    {
        if (!paid && Now >= 1f)
        {
            paid = true;
            // The heat hurts him too, but it can never finish him off.
            if (NetworkServer.active)
                healthComponent.TakeDamage(new DamageInfo
                {
                    damage = healthComponent.combinedHealth * 0.08f,
                    position = characterBody.corePosition,
                    damageType = DamageType.NonLethal | DamageType.BypassArmor | DamageType.BypassBlock,
                    procCoefficient = 0f
                });
        }
        base.FixedUpdate();
    }

    public override void Update()
    {
        base.Update();
        if (Clip == null) return;
        if (!breath)
        {
            breath = ShinBreath.Create(Rig, true);
            breath.Dim = 0.45f;
        }
        float vent = Clip.Mark("steam"), from = Clip.Mark("blast"), to = Clip.Mark("blast_end");
        // The heat climbs until his skin splits with light, beats while he vents it, and goes out with the blast.
        float heat = Mathf.InverseLerp(0.15f, vent, Now) * (1f - 0.85f * Mathf.InverseLerp(to, to + 0.7f, Now));
        breath.Overheat(heat * (1.5f + 0.7f * Mathf.Sin(Now * 9f)));
        breath.Charge(heat, 0.35f * heat, Mathf.InverseLerp(from - 0.6f, from, Now) * (1f - Mathf.InverseLerp(to, to + 0.4f, Now)) * 1.8f);
        // It comes in two great gusts, one for each time he doubles over.
        breath.Vent(Now < vent ? 0.12f * heat : Now < 2.4f ? 0.65f + 0.45f * Mathf.Abs(Mathf.Sin((Now - vent) * 2.4f)) : 0.14f * heat);
        Vector3 mouth = Rig.MouthPoint;
        if (Now >= from && Now <= to)
        {
            // An unsteady first attempt at the breath. It bucks in his throat, and only now and then does it catch and become a beam.
            float rough = Mathf.PerlinNoise(Now * 7f, 3f), age = Now - from;
            Vector3 aim = Vector3.RotateTowards(Facing, GetAimRay().direction, 0.6f, 0f);
            aim = Quaternion.AngleAxis(9f * (Mathf.PerlinNoise(Now * 4f, 11f) - 0.5f), Vector3.up) * Quaternion.AngleAxis(12f * (Mathf.PerlinNoise(Now * 5f, 29f) - 0.5f), Vector3.Cross(Vector3.up, Facing)) * aim;
            float choke = rough < 0.3f ? 0.25f : 1f;
            breath.Pour(mouth, aim, 0.5f, choke * (1f - Mathf.InverseLerp(to - 0.2f, to, Now)), 0.08f + 0.42f * rough * Mathf.InverseLerp(0f, 0.6f, age), 14f);
            bool caught = age > 0.18f && Mathf.PerlinNoise(Now * 9f, 47f) > 0.47f;
            held = caught ? held + Time.deltaTime : 0f;
            if (caught)
            {
                bool wall = Physics.Raycast(mouth, aim, out var hit, 15f * Size, LayerIndex.world.mask, QueryTriggerInteraction.Ignore);
                breath.Beam(mouth, aim, wall ? hit.distance : 15f * Size, wall, held + 0.06f);
            }
            else breath.HideBeam();
        }
        else
        {
            breath.HideBeam();
            if (Now > to) breath.Wisps(mouth, Facing, 1f - Mathf.InverseLerp(to, to + 1.4f, Now));
        }
    }

    public override void OnExit()
    {
        ShinSound.Stop(ref sputter);
        if (breath) breath.Finish();
        base.OnExit();
    }
}

// ---------------------------------------------------------------- Form 4

public sealed class TailLash : ShinSkill
{
    private int strike;
    protected override string Animation => (strike = Core.NextStrike(3, 4f)) switch { 0 => "LashLeft", 1 => "LashRight", _ => "TailStab" };
    protected override string Voice => strike == 2 ? "cry_4" : null;
    protected override float Damage(int hit) => strike == 2 ? 7.6f : 4f;
    protected override float Force(int hit) => strike == 2 ? 1000f : 250f;
    protected override float Walking => 0.35f;
    protected override void Swing(int hit)
    {
        ShinSound.Play(strike == 2 ? "stab" : "sweep", gameObject);
    }
    protected override float Impact => strike == 2 ? ShinRig.StabLands : float.MaxValue;
    protected override void Smash()
    {
        ShinImpact.Slam(Rig.TailTip, Size, 0.95f);
        Rig.Shake(0.5f, 0.45f, 60f);
    }

    public override void FixedUpdate()
    {
        base.FixedUpdate();
        if (strike != 2) DragTail(Clip.Hits[0].From - 0.12f, Clip.Hits[0].To + 0.1f);
    }
    protected override void Landed(int hit, int enemies)
    {
        Core.Growth?.AddEnergy(2f * Mathf.Min(5, enemies));
        ShinSound.Play("hit", gameObject);
    }
}

public sealed class DorsalBarrage : ShinSkill
{
    private static readonly float[] Volleys = { 1.35f, 1.70f, 2.05f, 2.40f };
    private int volley;
    private ShinBreath light;
    protected override string Animation => "DorsalBarrage";
    protected override float Damage(int hit) => 2f;

    public override void OnEnter()
    {
        base.OnEnter();
        ShinSound.Play("dorsal_charge", gameObject);
    }

    public override void FixedUpdate()
    {
        Rig.Glow = 2f * Mathf.InverseLerp(0.4f, 1.3f, Now) * (1f - Mathf.InverseLerp(2.5f, 3.2f, Now));
        while (volley < Volleys.Length && Now >= Volleys[volley])
        {
            volley++;
            Fire();
        }
        base.FixedUpdate();
    }

    private ShinBreath Light
    {
        get
        {
            if (light) return light;
            light = ShinBreath.Create(Rig);
            light.Dim = 0.6f;
            return light;
        }
    }

    public override void Update()
    {
        base.Update();
        if (Clip == null) return;
        // Every spike lights from the tail up, blazes while the beams last, then gutters out.
        float fade = 1f - Mathf.InverseLerp(2.75f, 3.5f, Now);
        Light.Charge(Mathf.InverseLerp(0.1f, 1.25f, Now) * Mathf.Max(fade, 0.02f), (Now < Volleys[0] ? 1f : 1.7f) * fade, 0f);
    }

    private void Fire()
    {
        ShinSound.Play("dorsal", gameObject);
        Rig.Shake(0.2f, 0.25f, 45f);
        var targets = Core.Targets(45f, false).Take(4).Select(b => Core.Mark(b)).ToList();
        // Each volley outlasts the gap to the next, so the whole fan stands until the last one dies.
        Light.Volley(targets, (volley == Volleys.Length ? 0.85f : 0.55f) / Rate, targets.Count == 0 ? 11 : 8);
        if (isAuthority)
            foreach (var target in targets) ShinDamage.Blast(characterBody, target, 1.8f, Damage(0), 0.6f, 500f, DamageType.Generic, true, GetSkillDamageSource());
    }

    public override void OnExit()
    {
        if (light) light.Finish();
        Rig.Glow = 0f;
        base.OnExit();
    }
}

public sealed class UnstoppableMarch : ShinSkill
{
    private const float Seconds = 5f, Hide = 60f;
    private int steps;
    private bool wasUnmovable;
    protected override string Animation => "March";
    protected override string Voice => "cry_4";
    protected override float Damage(int hit) => 2f;
    protected override float Force(int hit) => 500f;
    protected override float Turning => 110f;
    // Faster than he can walk by himself, and nothing pushes him back.
    protected override float Walking => 1.65f;

    public override void OnEnter()
    {
        base.OnEnter();
        // Exactly as fast as the ground goes by under him.
        Rate = 1.9f;
        Begin("March", 0.3f);
        Core.Guard = Hide;
        wasUnmovable = (characterBody.bodyFlags & CharacterBody.BodyFlags.Unmovable) != 0;
        characterBody.bodyFlags |= CharacterBody.BodyFlags.Unmovable;
    }

    public override void FixedUpdate()
    {
        fixedAge += GetDeltaTime();
        Steer();
        if (isAuthority && inputBank.moveVector.sqrMagnitude < 0.01f) characterMotor.moveDirection = Facing * Walking;
        // Four footfalls to a cycle, and each one is a small earthquake.
        if (Now >= steps * Clip.Length / 4f)
        {
            steps++;
            // Left and right in turn, under the foot that has just come down.
            ShinImpact.Slam(Rig.FootPoint(steps % 2 == 0), Size, 0.6f);
            Rig.Shake(0.30f, 0.35f, 50f);
            if (isAuthority)
                ShinDamage.Blast(characterBody, Feet + Vector3.up, 5.5f * Size, Damage(0), 0.7f, Force(0), DamageType.Generic, false,
                    GetSkillDamageSource(), box => box.collider.ClosestPoint(Feet).y < Feet.y + 3f);
        }
        if (isAuthority && fixedAge >= Seconds) outer.SetNextStateToMain();
    }

    public override void OnExit()
    {
        Core.Guard = 0f;
        if (!wasUnmovable) characterBody.bodyFlags &= ~CharacterBody.BodyFlags.Unmovable;
        base.OnExit();
    }

    // Any other attack may cut the march short.
    public override InterruptPriority GetMinimumInterruptPriority() => fixedAge < 0.8f ? InterruptPriority.PrioritySkill : InterruptPriority.Any;
}

// Smoke pours out first, then fire, then the beam, which lasts while the button is held and there is energy to burn.
public sealed class ShinAtomicBreath : ShinSkill
{
    internal const float Cost = 25f, Tick = 0.125f, SmokeDamage = 0.35f, FireDamage = 0.5f, BeamDamage = 1.6f, Drain = 25f;
    // He is rooted to the spot for the whole of it, so his hide takes more of what he cannot dodge.
    private const float Hide = 40f;
    private const float Range = 55f;
    // How long the beam takes to climb from the ground in front of him to where he is aiming.
    private const float Climb = 1.55f;
    private ShinBreath breath;
    private float next, ending = -1f, lit, climb = Climb;
    private Vector3 swept;
    private int phase;
    private uint gathering, pouring, roaring;
    private bool roared, wide;
    private CameraTargetParams.CameraParamsOverrideHandle view;

    protected override string Animation => "BreathStart";
    protected override bool Atomic => true;
    // Once it burns, swinging it round is like swinging a tower.
    protected override float Turning => phase == 1 ? 34f : 48f;
    protected override float Walking => 0.15f;
    protected override float Damage(int hit) => 0f;

    public override void OnEnter()
    {
        base.OnEnter();
        gathering = ShinSound.Play("breath_gather", gameObject);
        Core.Guard = Hide;
        // The camera steps out to one side, or his own head would hide the beam from whoever is firing it.
        if (!cameraTargetParams || !cameraTargetParams.cameraParams) return;
        var frame = cameraTargetParams.cameraParams.data;
        var place = frame.idealLocalCameraPos.value;
        frame.idealLocalCameraPos = new Vector3(place.x + 5.5f, place.y + 1.5f, place.z * 1.12f);
        view = cameraTargetParams.AddParamsOverride(new CameraTargetParams.CameraParamsOverrideRequest { cameraParamsData = frame, priority = 0.5f }, 2.5f);
        wide = true;
    }

    private Vector3 Mouth => Rig.MouthPoint;
    private Vector3 Direction
    {
        get
        {
            Ray aim = GetAimRay();
            Vector3 target = Physics.Raycast(aim, out var hit, 200f, LayerIndex.world.mask | LayerIndex.entityPrecise.mask, QueryTriggerInteraction.Ignore)
                && hit.distance > 8f ? hit.point : aim.GetPoint(120f);
            // He can only throw it where his head can point.
            Vector3 wish = (target - Mouth).normalized;
            Vector3 ahead = Quaternion.AngleAxis(-Mathf.Asin(Mathf.Clamp(wish.y, -0.7f, 0.7f)) * Mathf.Rad2Deg, Vector3.Cross(Vector3.up, Facing)) * Facing;
            return Vector3.RotateTowards(ahead, wish, 0.45f, 0f);
        }
    }

    public override void FixedUpdate()
    {
        fixedAge += GetDeltaTime();
        Steer();
        var energy = Core.Growth;
        if (phase == 0)
        {
            if (Now >= Clip.Mark("beam"))
            {
                phase = 1;
                lit = fixedAge;
                swept = Spilling;
                // With little left to burn he throws his head up faster, so that the beam still gets where he is aiming.
                climb = Mathf.Min(Climb, energy.Energy / Drain * 0.6f * Rate);
                ShinSound.Stop(ref gathering, 120);
                ShinSound.Stop(ref pouring, 350);
                ShinSound.Play("breath_open", gameObject);
                roaring = ShinSound.Play("breath_beam", gameObject);
                Rig.Shake(0.5f, 0.6f, 70f);
            }
            else if (Now >= Clip.Mark("smoke") && fixedAge >= next)
            {
                next = Mathf.Max(next, fixedAge - 0.1f) + 0.15f;
                bool burning = Now >= Clip.Mark("fire");
                if (burning && !roared)
                {
                    roared = true;
                    pouring = ShinSound.Play("breath_fire", gameObject);
                    Rig.Shake(0.35f, 0.5f, 60f);
                }
                if (burning) Rig.Shake(0.09f, 0.25f, 45f);
                if (isAuthority) Cone(burning ? 13f : 9f, burning ? FireDamage : SmokeDamage, burning ? DamageType.IgniteOnHit : DamageType.SlowOnHit);
            }
        }
        if (phase == 1)
        {
            // The opening clip runs on for a moment after the beam breaks out; then the held pose loops.
            if (Clip.Name == "BreathStart" && Now >= Clip.Length - 0.05f) Begin("BreathBeam", 0.15f);
            energy.AddEnergy(-(Drain + 1.6f) * GetDeltaTime());
            if (fixedAge >= next)
            {
                next = Mathf.Max(next, fixedAge - 0.1f) + Tick / Rate;
                if (isAuthority) Beam();
                Rig.Shake(0.1f, 0.2f, 50f);
            }
            bool minimum = (fixedAge - lit) * Rate > climb + 0.3f;
            if (energy.Energy <= 0f || isAuthority && minimum && !IsKeyDownAuthority()) Stop();
        }
        if (phase == 2 && isAuthority && fixedAge >= ending) outer.SetNextStateToMain();
        Rig.Glow = phase == 1 ? 2.4f + 0.3f * Mathf.Sin(fixedAge * 41f) : phase == 0 ? 1.6f * Mathf.InverseLerp(0.3f, 3f, Now) : Mathf.Clamp01(ending - fixedAge);
    }

    private void Stop()
    {
        phase = 2;
        ShinSound.Stop(ref roaring);
        ShinSound.Play("breath_end", gameObject);
        Begin("BreathEnd", 0.12f);
        ending = fixedAge + 2f / Rate;
    }

    private void Cone(float reach, float damage, DamageType type)
    {
        Vector3 mouth = Mouth, direction = Direction;
        ShinDamage.Blast(characterBody, mouth, reach * Size, damage, 0.3f, 200f, type, true, GetSkillDamageSource(),
            box => Vector3.Angle(box.collider.ClosestPoint(mouth + direction * 3f) - mouth, direction) < 24f);
    }

    // At the ground: first almost at his own feet, then slowly further out.
    private Vector3 Spilling
    {
        get
        {
            Vector3 flat = Vector3.ProjectOnPlane(Direction, Vector3.up).normalized;
            float steep = Mathf.Lerp(58f, 42f, phase == 0 ? Mathf.InverseLerp(Clip.Mark("smoke"), Clip.Mark("beam"), Now) : 1f);
            return Quaternion.AngleAxis(-steep, Vector3.Cross(flat, Vector3.up)) * flat;
        }
    }

    // It breaks out at the ground and he hauls it up from there; after that it trails heavily behind the crosshair.
    private void Sweep(float dt)
    {
        float t = Mathf.SmoothStep(0f, 1f, (fixedAge - lit) * Rate / climb);
        swept = t < 1f ? Vector3.Slerp(Spilling, Direction, t) : Vector3.RotateTowards(swept, Direction, 42f * Mathf.Deg2Rad * dt, 0f);
    }

    private void Beam()
    {
        Vector3 mouth = Mouth, direction = swept;
        float length = Length(mouth, direction), wide = 0.9f * Size;
        var struck = new HashSet<HealthComponent>();
        foreach (var hit in Physics.SphereCastAll(mouth, wide, direction, length, LayerIndex.entityPrecise.mask, QueryTriggerInteraction.UseGlobal))
        {
            var box = hit.collider.GetComponent<HurtBox>();
            if (!box || !box.healthComponent || box.healthComponent == healthComponent || !struck.Add(box.healthComponent)) continue;
            var victim = box.healthComponent;
            ShinDamage.Blast(characterBody, box.transform.position, 0.5f, BeamDamage, 0.35f, 300f, DamageType.IgniteOnHit, true,
                GetSkillDamageSource(), other => other.healthComponent == victim);
        }
        if (length < Range - 0.1f)
            ShinDamage.Blast(characterBody, mouth + direction * (length - 0.3f), 2.4f * Size, BeamDamage * 0.7f, 0.25f, 300f, DamageType.Generic, true,
                GetSkillDamageSource(), box => !struck.Contains(box.healthComponent));
    }

    // The nearest enemy standing in the beam, for the fire to show on.
    private bool Struck(Vector3 mouth, float length, out Vector3 at)
    {
        at = default;
        float nearest = length;
        foreach (var hit in Physics.SphereCastAll(mouth, 0.5f * Size, swept, length, LayerIndex.entityPrecise.mask, QueryTriggerInteraction.UseGlobal))
        {
            var box = hit.collider.GetComponent<HurtBox>();
            if (!box || !box.healthComponent || box.healthComponent == healthComponent || box.teamIndex == teamComponent.teamIndex || hit.distance >= nearest) continue;
            nearest = hit.distance;
            at = hit.distance > 0f ? mouth + swept * hit.distance : box.transform.position;
        }
        return nearest < length;
    }

    private static float Length(Vector3 mouth, Vector3 direction) =>
        Physics.Raycast(mouth, direction, out var wall, Range, LayerIndex.world.mask, QueryTriggerInteraction.Ignore) ? wall.distance : Range;

    public override void Update()
    {
        base.Update();
        if (Clip == null) return;
        breath ??= ShinBreath.Create(Rig);
        Vector3 mouth = Mouth;
        float smokeAt = Clip.Mark("smoke"), fireAt = Clip.Mark("fire"), beamAt = Clip.Mark("beam");
        if (phase == 0)
        {
            float smoking = Mathf.InverseLerp(smokeAt, smokeAt + 0.3f, Now) * (1f - Mathf.InverseLerp(fireAt, fireAt + 0.25f, Now));
            float burning = Mathf.InverseLerp(fireAt, fireAt + 0.25f, Now), heat = Mathf.InverseLerp(Mathf.Lerp(fireAt, beamAt, 0.48f), beamAt, Now);
            // The light climbs his back and reaches his head just as his mouth opens.
            breath.Charge(Mathf.InverseLerp(0.1f, smokeAt, Now), 1f, 0.9f * Mathf.InverseLerp(smokeAt - 0.5f, smokeAt, Now) + burning * 0.5f);
            breath.Pour(mouth, Spilling, smoking, burning, heat);
        }
        else if (phase == 1)
        {
            Sweep(Time.deltaTime);
            float length = Length(mouth, swept);
            breath.Charge(1f, 1.25f, 2.1f);
            breath.Beam(mouth, swept, length, length < Range - 0.1f, fixedAge - lit);
            if (Struck(mouth, length, out var struck)) breath.Strike(struck, swept);
        }
        else
        {
            breath.HideBeam();
            float left = Mathf.Clamp01((ending - fixedAge) / 1.6f);
            breath.Charge(1f, left * left, left);
            breath.Wisps(mouth, Facing, left);
        }
    }

    public override void OnExit()
    {
        ShinSound.Stop(ref gathering);
        ShinSound.Stop(ref pouring);
        ShinSound.Stop(ref roaring);
        if (breath) breath.Finish();
        if (wide && cameraTargetParams) cameraTargetParams.RemoveParamsOverride(view, 1.4f);
        Core.Guard = 0f;
        Rig.Glow = 0f;
        base.OnExit();
    }
}

// The breath needs a quarter of the gauge before it will light.
internal sealed class NuclearSkillDef : SkillDef
{
    private static bool Charged(GenericSkill slot) =>
        slot.characterBody && slot.characterBody.TryGetComponent<ShinCore>(out var core) && core.Growth && core.Growth.Energy >= ShinAtomicBreath.Cost;

    public override bool CanExecute(GenericSkill skillSlot) => base.CanExecute(skillSlot) && Charged(skillSlot);
    public override bool IsReady(GenericSkill skillSlot) => base.IsReady(skillSlot) && Charged(skillSlot);
}

// ---------------------------------------------------------------- Changing form

// He sheds one body for the next. The scene plays on the old body until none of its skin is left, then the new body picks it up mid-breath.
public sealed class ShinEvolve : BaseState
{
    private ShinCore core;
    private ShinScene scene;
    private bool swapped;

    public override void OnEnter()
    {
        base.OnEnter();
        core = GetComponent<ShinCore>();
        scene = ShinScene.Get(core.Form);
        core.Rig.Change(scene, false, true, 0f, Quaternion.identity);
        if (NetworkServer.active) characterBody.AddBuff(RoR2Content.Buffs.HiddenInvincibility);
        // The camera eases back to where the bigger body will need it.
        cameraTargetParams.AddParamsOverride(View(core.Form + 1, characterBody), 3.5f);
    }

    // How the given form is framed during the scene. The camera hangs from the eyes, so the old body has to look from as high as the new one will.
    internal static CameraTargetParams.CameraParamsOverrideRequest View(int form, CharacterBody seenFrom)
    {
        var next = BodyCatalog.GetBodyPrefab(BodyCatalog.FindBodyIndex(ShinContent.BodyName(form)));
        var view = next.GetComponent<CameraTargetParams>().cameraParams.data;
        view.pivotVerticalOffset = view.pivotVerticalOffset.value
            + next.GetComponent<CharacterBody>().aimOriginTransform.localPosition.y - seenFrom.aimOriginTransform.localPosition.y
            - (form == 4 ? 2.8f : 1.9f);
        // In the middle of the picture instead of beside the crosshair.
        var place = view.idealLocalCameraPos.value;
        view.idealLocalCameraPos = new Vector3(0f, place.y, place.z * 1.08f);
        return new CameraTargetParams.CameraParamsOverrideRequest { cameraParamsData = view, priority = 1f };
    }

    public override void FixedUpdate()
    {
        base.FixedUpdate();
        if (isAuthority) characterMotor.moveDirection = Vector3.zero;
        if (swapped || fixedAge < scene.Gone || !NetworkServer.active) return;
        swapped = true;
        var growth = core.Growth;
        growth.Arriving = true;
        // His adaptations go with the old skin and grow back through the new one.
        growth.Shown.Clear();
        var lean = core.Rig.transform.rotation;
        var master = characterBody.master;
        master.TransformBody(ShinContent.BodyName(scene.To));
        var body = master.GetBody();
        if (!body || !body.TryGetComponent<ShinCore>(out var next)) return;
        next.Rig.Change(scene, true, true, core.Rig.CurrentTime, Quaternion.Inverse(next.Rig.transform.parent.rotation) * lean);
    }

    public override void OnExit()
    {
        if (NetworkServer.active && characterBody) characterBody.RemoveBuff(RoR2Content.Buffs.HiddenInvincibility);
        base.OnExit();
    }

    public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.Death;
}

// The rest of the scene, on the new body. Outside of an evolution it hands over to the normal teleporter entrance.
public sealed class ShinArrive : BaseState
{
    private ShinCore core;
    private ShinScene scene;
    private CameraTargetParams.CameraParamsOverrideHandle view;
    private bool guarded;

    public override void OnEnter()
    {
        base.OnEnter();
        core = GetComponent<ShinCore>();
        var growth = core.Growth;
        if (!growth || !growth.Arriving)
        {
            outer.SetNextState(new SpawnTeleporterState());
            return;
        }
        growth.Arriving = false;
        growth.SeenEntrance = true;
        scene = ShinScene.Get(core.Form - 1);
        view = cameraTargetParams.AddParamsOverride(ShinEvolve.View(core.Form, characterBody), 0f);
        guarded = NetworkServer.active;
        if (guarded) characterBody.AddBuff(RoR2Content.Buffs.HiddenInvincibility);
    }

    public override void FixedUpdate()
    {
        base.FixedUpdate();
        if (scene == null || !isAuthority) return;
        characterMotor.moveDirection = Vector3.zero;
        float time = scene.Gone + fixedAge;
        // Once he has roared, moving or attacking takes over from the rest.
        bool impatient = time > scene.Free && (inputBank.moveVector.sqrMagnitude > 0.1f || inputBank.skill1.down || inputBank.skill2.down
            || inputBank.skill3.down || inputBank.skill4.down || inputBank.jump.down);
        if (impatient || time >= scene.Length - 0.05f) outer.SetNextStateToMain();
    }

    public override void OnExit()
    {
        if (guarded && characterBody)
        {
            characterBody.RemoveBuff(RoR2Content.Buffs.HiddenInvincibility);
            characterBody.AddTimedBuff(RoR2Content.Buffs.HiddenInvincibility, 1.5f);
        }
        if (scene != null)
        {
            if (cameraTargetParams) cameraTargetParams.RemoveParamsOverride(view, 1.6f);
            core.Rig.Release("Evolving");
        }
        base.OnExit();
    }

    public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.Death;
}
