using RoR2;
using UnityEngine;

namespace Riftmaw.Shin;

// Plays one form's baked clips: standing, moving and airborne by itself, and whatever a skill asks for on top.
public sealed class ShinRig : MonoBehaviour
{
    public CharacterBody Body;
    public int Form;
    public Transform[] Bones;
    public SkinnedMeshRenderer Skin;

    private ShinModel model;
    private ShinClip idle, walk, run, fall, jump, land, flinch, death, spawn;
    private Quaternion[] turn, layerTurn;
    private Vector3[] move, layerMove;
    private ShinBlood blood;
    private ShinLegs legs;
    private float heading, reversing = 1f;
    private ShinLooks looks;
    private ShinCore core;
    private ShinChange change;
    private bool resized;
    // An empty shell: the next form showing through the old one's skin.
    internal bool Shell;

    private float idleTime, cycle, moving, air, airTime, fallSpeed, aim;
    private bool grounded = true, dead, jumped;

    // The clip a skill, landing, flinch or death is playing.
    private ShinClip action, fading;
    private float actionTime, actionRate, actionWeight, fadeTime, fadeWeight, fadeIn;
    private bool actionHolds, actionUpper, fadeUpper, skillOwned;
    private float lastVitality = -1f, nextFlinch, nextCry;
    private float lastStep;

    internal ShinModel Model => model ??= ShinModel.Get(Form);
    internal ShinClip Current => action;
    internal float CurrentTime => actionTime;
    internal float Scale => transform.lossyScale.y;
    internal ShinGrowth Growth => core ? core.Growth : null;
    internal ShinClip Clip(string name) => Model.Clips[name];

    private void Awake()
    {
        var clips = Model.Clips;
        idle = clips["Idle"];
        walk = clips[Form == 2 ? "Crawl" : "Walk"];
        run = clips["Sprint"];
        fall = clips["Fall"];
        jump = clips["Jump"];
        land = clips["Land"];
        flinch = clips["Flinch"];
        death = clips["Death"];
        spawn = clips["Spawn"];
        turn = new Quaternion[Bones.Length];
        layerTurn = new Quaternion[Bones.Length];
        move = new Vector3[Bones.Length];
        layerMove = new Vector3[Bones.Length];
        idleTime = Random.value * idle.Length;
        if (Body) Body.TryGetComponent(out core);
    }

    private void OnEnable()
    {
        // On the character select screen he hauls himself up every time he is picked.
        if (!Body) Play(spawn, 1f, false, 0f);
    }

    private void Start()
    {
        if (Shell) return;
        if (Model.Gills.Length > 0) blood = new ShinBlood(this);
        if (Growth) looks = new ShinLooks(this);
    }

    private void OnDestroy()
    {
        change?.Dispose();
        blood?.Leave();
        looks?.Dispose();
    }

    // Plays his evolution from the given moment on.
    internal void Change(ShinScene scene, bool fresh, bool lead, float time, Quaternion lean)
    {
        change?.Dispose();
        change = new ShinChange(this, scene, fresh, lead, time, lean);
        Play(change.Clip, 1f, false, fresh ? 0f : 0.35f);
        actionTime = time;
        skillOwned = true;
    }

    internal void Spurt(Vector3 from, int count, float speed) => blood?.Spurt(from, count, speed);

    // Flares the part of his body an adaptation changed, when that adaptation acts.
    internal void Flare(Evolution.Trait trait) => looks?.Kick(trait);

    // rate is playback speed. A clip played by a skill stays until the skill stops it or it runs out.
    internal ShinClip Act(string name, float rate = 1f, float blend = 0.10f)
    {
        var clip = Clip(name);
        Play(clip, rate, clip.Upper, blend);
        skillOwned = true;
        return clip;
    }

    internal void Seek(float time) => actionTime = time;

    internal void Release(string name)
    {
        if (action == null || action.Name != name) return;
        skillOwned = false;
        // Past the point where it may be cut short he recovers at his own pace; before it he was interrupted.
        if (action.Loops || actionTime < action.Next - 0.08f) StopAction();
    }

    private void Play(ShinClip clip, float rate, bool upper, float blend, bool holds = false)
    {
        if (action != null)
        {
            fading = action;
            fadeTime = actionTime;
            fadeWeight = actionWeight;
            fadeUpper = actionUpper;
        }
        action = clip;
        actionTime = 0f;
        actionRate = rate;
        actionUpper = upper;
        actionHolds = holds;
        actionWeight = blend <= 0f ? 1f : 0f;
        fadeIn = blend;
        skillOwned = false;
    }

    private void StopAction()
    {
        fading = action;
        fadeTime = actionTime;
        fadeWeight = actionWeight;
        fadeUpper = actionUpper;
        action = null;
        actionWeight = 0f;
    }

    // Hauls himself up the first time he stands on his own.
    internal void Entrance()
    {
        Play(spawn, 1.2f, false, 0.1f);
        ShinSound.Play("cry_2", gameObject);
    }

    internal void Spill(Vector3 at, float radius) => blood?.Puddle(at, radius);

    // Somewhere along the plates on his back, where the dorsal beams come from.
    internal Vector3 BackPoint(int index = 0)
    {
        backs ??= System.Array.FindAll(Bones, b => Form == 4 ? b.name is "fin4" or "fin5" or "fin6" or "fin7" : b.name is "spine0" or "spine1" or "tail1");
        return backs[(index % backs.Length + backs.Length) % backs.Length].position + Vector3.up * ((Form == 4 ? 0.5f : 0.35f) * Scale);
    }

    internal float Glow;
    // How steeply the blood from his gills climbs, for when he aims it at something above him.
    internal float Rise;
    private float shownGlow;
    private Transform[] backs;
    private MaterialPropertyBlock paint;

    private void ShowGlow(float dt)
    {
        if (Form != 4) return;
        shownGlow = Mathf.Lerp(shownGlow, Glow, 1f - Mathf.Exp(-dt * 6f));
        paint ??= new MaterialPropertyBlock();
        Skin.GetPropertyBlock(paint);
        paint.SetFloat("_EmPower", 0.35f + 3.2f * shownGlow);
        Skin.SetPropertyBlock(paint);
    }

    private void LateUpdate()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f || turn == null) return;
        var motor = Body ? Body.characterMotor : null;
        Vector3 velocity = motor ? motor.velocity : Vector3.zero;
        bool onGround = !motor || motor.isGrounded;
        if (!dead && Body && Body.healthComponent && !Body.healthComponent.alive)
        {
            dead = true;
            Play(death, 1f, false, 0.15f, true);
            ShinSound.Play("death_" + Form, gameObject);
        }
        if (!dead) React(velocity, onGround);
        Vector3 flat = Vector3.ProjectOnPlane(velocity, Vector3.up) / Scale;
        Locomotion(dead ? Vector3.zero : flat, onGround, dt);
        Overlay(dt);
        Aim(dt);
        for (int i = 0; i < Bones.Length; i++)
        {
            Bones[i].localRotation = turn[i];
            Bones[i].localPosition = move[i];
        }
        LowerTail(dt);
        DriveTail();
        Plant(dt, onGround);
        Resize();
        blood?.Update(dt);
        ShowGlow(dt);
        if (looks != null && Growth) looks.Update(dt, Growth, dead, change is { Done: false } ? change.Shed : 0f, change is { Done: false, Fresh: false });
        if (change is { Done: false }) change.Update(dt);
    }

    // His feet hold their ground while the walk carries him or he stands and fights. Attacks that throw him forward move his legs themselves.
    private void Plant(float dt, bool onGround)
    {
        if (!Body || Shell) return;
        legs ??= new ShinLegs(transform, Bones, Model);
        bool thrown = action != null && !actionUpper && !action.Loops && action.Travel[action.Frames - 1] > 0.2f;
        bool free = !onGround || air > 0.3f || dead || thrown || change is { Done: false } || action == spawn || cycleCapped;
        bool walking = moving > 0.5f && (action == null || actionUpper || action.Steps.Length > 0);
        legs.Update(dt, !free, walking ? heading : 0f, walking);
    }

    private void FindTail()
    {
        if (tail != null) return;
        tail = System.Array.FindAll(Bones, b => b.name.StartsWith("tail"));
        System.Array.Sort(tail, (a, b) => a.IsChildOf(b) ? 1 : -1);
        reach = new Vector3[tail.Length];
    }

    // The very end of his tail, a little past its last bone.
    internal Vector3 TailTip
    {
        get
        {
            FindTail();
            return tail[^1].position * 2f - tail[^2].position;
        }
    }

    internal Vector3 FootPoint(bool right)
    {
        foot ??= new[] { System.Array.Find(Bones, b => b.name.Contains("foot.L")), System.Array.Find(Bones, b => b.name.Contains("foot.R")) };
        var bone = foot[right ? 1 : 0];
        return bone ? bone.position : transform.position;
    }

    private Transform[] foot;
    internal const float StabLands = 1.50f;

    // The stab was drawn for open air. Here the end of his tail is bent on down until it is buried in whatever ground lies beneath it.
    private void DriveTail()
    {
        if (!Body || action is not { Name: "TailStab" }) return;
        float drive = Smooth(Mathf.InverseLerp(1.22f, StabLands, actionTime)) * (1f - Smooth(Mathf.InverseLerp(1.95f, 2.6f, actionTime))) * Smooth(actionWeight);
        if (drive <= 0f) return;
        Vector3 tip = TailTip;
        if (!Physics.Raycast(tip + Vector3.up * Scale, Vector3.down, out var ground, 7f * Scale, LayerIndex.world.mask, QueryTriggerInteraction.Ignore)) return;
        Vector3 goal = Vector3.Lerp(tip, ground.point - Vector3.up * (0.25f * Scale), drive);
        for (int pass = 0; pass < 4; pass++)
            for (int i = tail.Length - 2; i >= tail.Length / 4; i--)
            {
                var bend = Quaternion.FromToRotation(TailTip - tail[i].position, goal - tail[i].position);
                tail[i].rotation = Quaternion.RotateTowards(Quaternion.identity, bend, 5f) * tail[i].rotation;
            }
    }

    private const float TailHeight = 0.35f;
    private Transform[] tail;
    private Vector3[] reach;
    private float lowered = 1f;

    // His last form carries its tail high over his back, right where the player's camera looks past him. In play it trails lower,
    // and only rises again for the attacks that swing it.
    private void LowerTail(float dt)
    {
        if (Form != 4 || !Body) return;
        bool free = dead || change is { Done: false } || action is { Name: "LashLeft" or "LashRight" or "TailStab" };
        lowered = Mathf.MoveTowards(lowered, free ? 0f : 1f, dt * 2.2f);
        if (lowered <= 0f) return;
        FindTail();
        for (int i = 0; i < tail.Length - 1; i++) reach[i] = tail[i + 1].position - tail[i].position;
        float height = Mathf.Lerp(1f, TailHeight, Smooth(lowered));
        for (int i = 0; i < tail.Length - 1; i++)
        {
            Vector3 wish = reach[i];
            wish.y *= height;
            tail[i].rotation = Quaternion.FromToRotation(tail[i + 1].position - tail[i].position, wish) * tail[i].rotation;
        }
    }

    // Swells and shrinks him part by part while he changes shape.
    private void Resize()
    {
        var clip = action?.Grow != null ? action : fading?.Grow != null ? fading : null;
        if (clip == null && !resized) return;
        resized = clip != null;
        float time = clip == action ? actionTime : fadeTime, weight = clip == null ? 0f : Smooth(clip == action ? actionWeight : fadeWeight);
        for (int i = 0; i < Bones.Length; i++)
            Bones[i].localScale = Vector3.one * (clip == null ? 1f : Mathf.Lerp(1f, clip.GrownAt(time, i), weight));
    }

    private void React(Vector3 velocity, bool onGround)
    {
        if (onGround && !grounded)
        {
            float hard = Mathf.InverseLerp(5f, 24f, fallSpeed);
            if (hard > 0.12f)
            {
                if (action == null || !skillOwned) Play(land, Mathf.Lerp(1.7f, 1.05f, hard), false, 0.05f);
                Footfall(transform.position, Mathf.Lerp(0.6f, 1.5f, hard));
                if (hard > 0.45f) ShinImpact.Slam(transform.position, Scale, hard * (Form == 2 ? 0.5f : Form == 3 ? 0.7f : 0.95f));
            }
            fallSpeed = 0f;
            jumped = false;
        }
        if (!onGround)
        {
            fallSpeed = Mathf.Max(fallSpeed, -velocity.y);
            if (velocity.y > 5f && !jumped)
            {
                jumped = true;
                airTime = 0f;
            }
            if (action == land) StopAction();
        }
        else if (action == land && moving > 0.6f && actionTime > land.Length * 0.35f)
            StopAction();
        // Walking off cuts a whole-body recovery short.
        else if (action != null && !skillOwned && !actionUpper && action != flinch && action != land && moving > 0.55f && actionTime > 0.3f)
            StopAction();
        grounded = onGround;

        var health = Body ? Body.healthComponent : null;
        if (!health) return;
        float vitality = health.health + health.shield;
        float lost = lastVitality > 0f ? (lastVitality - vitality) / Mathf.Max(1f, health.fullCombinedHealth) : 0f;
        lastVitality = vitality;
        if (lost > 0.02f) blood?.Wound(Mathf.InverseLerp(0.02f, 0.2f, lost));
        if (lost > 0.07f && action == null && Time.time > nextFlinch)
        {
            nextFlinch = Time.time + 1.6f;
            if (Time.time > nextCry)
            {
                nextCry = Time.time + 6f;
                ShinSound.Play("cry_" + Form, gameObject);
            }
            Play(flinch, 1.15f, moving > 0.3f, 0.06f);
        }
    }

    private void Locomotion(Vector3 flat, bool onGround, float dt)
    {
        float speed = flat.magnitude;
        float walkSpeed = walk.Travel[walk.Frames - 1] / walk.Length, runSpeed = run.Travel[run.Frames - 1] / run.Length;
        float gait = Mathf.InverseLerp(walkSpeed, runSpeed, speed);
        moving = Mathf.Lerp(moving, onGround ? Mathf.Clamp01(speed / (walkSpeed * 0.45f)) : 0f, 1f - Mathf.Exp(-dt * 7f));
        // Which way he goes compared to where he faces. Past a right angle he walks backwards.
        if (speed > 0.3f)
        {
            float angle = Vector3.SignedAngle(transform.forward, flat, Vector3.up);
            if (Mathf.Abs(angle) > (reversing > 0f ? 110f : 70f)) reversing = -1f;
            else reversing = 1f;
            if (reversing < 0f) angle = Mathf.DeltaAngle(180f, angle);
            heading = Mathf.LerpAngle(heading, angle, 1f - Mathf.Exp(-dt * 9f));
        }
        // The walk runs exactly as fast as the ground goes by, so his feet stay planted. Only when items make him many times faster than
        // his legs were ever meant to go does he give up and slide.
        float stride = Mathf.Lerp(walk.Travel[walk.Frames - 1], run.Travel[run.Frames - 1], gait) * Mathf.Clamp(moving, 0.35f, 1f);
        float natural = 1f / Mathf.Lerp(walk.Length, run.Length, gait);
        float wanted = speed / stride, rate = Mathf.Min(wanted, natural * MaxRate);
        cycleCapped = wanted > rate * 1.1f && moving > 0.5f;
        float before = cycle;
        if (onGround && moving > 0.05f) cycle = Mathf.Repeat(cycle + reversing * rate * dt, 1f);
        if (moving > 0.4f && action?.Steps.Length is null or 0) Steps(gait > 0.5f ? run : walk, before, cycle, Mathf.Lerp(0.45f, 0.85f, gait));

        idleTime += dt;
        idle.Sample(idleTime, Model.Rest, turn, move);
        if (moving > 0.001f)
        {
            walk.Sample(cycle * walk.Length, Model.Rest, layerTurn, layerMove);
            Blend(gait >= 1f ? 0f : moving, null, false);
            if (gait > 0.001f)
            {
                run.Sample(cycle * run.Length, Model.Rest, layerTurn, layerMove);
                Blend(gait * moving, null, false);
            }
        }
        air = Mathf.Lerp(air, onGround ? 0f : 1f, 1f - Mathf.Exp(-dt * (onGround ? 14f : 9f)));
        airTime += dt;
        if (air < 0.002f) return;
        if (jumped && airTime < jump.Length) jump.Sample(airTime, Model.Rest, layerTurn, layerMove);
        else fall.Sample(airTime, Model.Rest, layerTurn, layerMove);
        Blend(air, null, false);
    }

    private const float MaxRate = 1.9f;
    private bool cycleCapped;

    private void Overlay(float dt)
    {
        if (fading != null)
        {
            fadeWeight -= dt / 0.28f;
            if (fadeWeight <= 0f) fading = null;
            else
            {
                fading.Sample(fadeTime, Model.Rest, layerTurn, layerMove);
                Blend(Smooth(fadeWeight), fadeUpper, true);
            }
        }
        if (action == null) return;
        float before = actionTime;
        actionTime += dt * actionRate;
        actionWeight = fadeIn <= 0f ? 1f : Mathf.Min(1f, actionWeight + dt / fadeIn);
        if (action.Steps.Length > 0) Steps(action, before / action.Length, Mathf.Repeat(actionTime / action.Length, 1f), 1.15f);
        action.Sample(action.Loops ? actionTime : Mathf.Min(actionTime, action.Length), Model.Rest, layerTurn, layerMove);
        Blend(Smooth(actionWeight), actionUpper, true);
        if (action.Loops)
        {
            if (actionTime > action.Length) actionTime -= action.Length;
        }
        else if (actionTime >= action.Length && !actionHolds)
            StopAction();
    }

    private static float Smooth(float x) => Mathf.SmoothStep(0f, 1f, x);

    // An upper-body clip leaves the legs to the walk while he moves, and takes the whole body when he stands.
    private void Blend(float weight, bool? upper, bool overlay)
    {
        if (weight <= 0f) return;
        float legs = overlay && upper == true ? weight * (1f - Mathf.Max(moving, air)) : weight;
        for (int i = 0; i < turn.Length; i++)
        {
            float w = Model.Legs[i] ? legs : weight;
            if (w >= 1f)
            {
                turn[i] = layerTurn[i];
                move[i] = layerMove[i];
            }
            else if (w > 0f)
            {
                turn[i] = Quaternion.Lerp(turn[i], layerTurn[i], w);
                move[i] = Vector3.Lerp(move[i], layerMove[i], w);
            }
        }
    }

    // During an attack the neck follows the crosshair up and down, so he can bite things above him.
    private void Aim(float dt)
    {
        float target = 0f;
        if (Body && !dead && skillOwned && action != null && action.Hits.Length > 0 && action.Hits[0].Shape != HitShape.Circle)
            target = Mathf.Clamp(-Mathf.Asin(Mathf.Clamp(Body.inputBank.aimDirection.y, -1f, 1f)) * Mathf.Rad2Deg, AimUp, 25f);
        aim = Mathf.Lerp(aim, target, 1f - Mathf.Exp(-dt * 10f));
        if (Mathf.Abs(aim) < 0.2f) return;
        int count = 0;
        foreach (bool neck in Model.Necks) if (neck) count++;
        var share = Quaternion.Euler(aim / Mathf.Max(1, count), 0f, 0f);
        for (int i = 0; i < turn.Length; i++)
            if (Model.Necks[i]) turn[i] = share * turn[i];
    }

    private float AimUp => Form == 2 ? -55f : -45f;

    private void Steps(ShinClip clip, float from, float to, float strength)
    {
        foreach (var step in clip.Steps)
        {
            float at = step.Time / clip.Length;
            bool crossed = to >= from ? at > from && at <= to : at > from || at <= to;
            if (crossed && Mathf.Abs(to - from) > 0f) Footfall(transform.position + transform.right * (step.Right ? 0.4f : -0.4f) * Scale, strength);
        }
    }

    internal void Footfall(Vector3 position, float strength)
    {
        if (!Body || Time.time - lastStep < 0.18f) return;
        lastStep = Time.time;
        float size = Form == 2 ? 0.6f : Form == 3 ? 0.9f : 1.35f;
        RiftmawArt.DustAt(position, RiftmawArt.FootDust, size * Mathf.Lerp(0.6f, 1.1f, strength), out _);
        ShinSound.Play("step_" + Form, gameObject);
        Shake(0.12f * strength * size, 0.2f, 30f);
    }

    internal void Shake(float strength, float seconds, float radius) =>
        ShakeEmitter.CreateSimpleShakeEmitter(transform.position, new Wave { amplitude = strength, frequency = 5f }, seconds, radius, true);

    internal Vector3 MouthPoint => At(Model.Lip);

    internal Vector3 At(in ShinModel.Source source) => Bones[source.Bone].TransformPoint(source.Offset);
}
