using System.Collections.Generic;
using System.Linq;
using EntityStates;
using Riftmaw.Evolution;
using RoR2;
using RoR2.Projectile;
using UnityEngine;
using UnityEngine.Networking;

namespace Riftmaw.Shin;

// Lives on the character master, so mutation, adaptations and energy survive changing bodies, stages and revives.
internal sealed class ShinGrowth : MonoBehaviour
{
    internal Mutation State;
    internal float Energy = 40f;
    internal bool Arriving, SeenEntrance;
    // Adaptations already visible on his body. A new one grows in; the rest carry straight over to his next form.
    internal readonly HashSet<Trait> Shown = new();
    private CharacterMaster master;
    private float lastHit = float.NegativeInfinity;

    internal static ShinGrowth Of(CharacterBody body)
    {
        var owner = body ? body.master : null;
        if (!owner) return null;
        if (!owner.TryGetComponent<ShinGrowth>(out var growth)) growth = owner.gameObject.AddComponent<ShinGrowth>();
        return growth;
    }

    private void Awake()
    {
        master = GetComponent<CharacterMaster>();
        State = new Mutation(Run.instance ? unchecked((int)Run.instance.seed) : 0);
        GlobalEventManager.onCharacterDeathServer += Death;
        GlobalEventManager.onServerDamageDealt += Damage;
        TeleporterInteraction.onTeleporterChargedGlobal += Charged;
    }

    private void OnDestroy()
    {
        GlobalEventManager.onCharacterDeathServer -= Death;
        GlobalEventManager.onServerDamageDealt -= Damage;
        TeleporterInteraction.onTeleporterChargedGlobal -= Charged;
    }

    internal bool Has(Trait trait) => State.Has(trait);
    internal void AddEnergy(float amount) => Energy = Mathf.Clamp(Energy + amount, 0f, 100f);

    internal static bool Enemy(CharacterBody self, CharacterBody other) =>
        self && Hostile(self, other) && other.healthComponent && other.healthComponent.alive;

    // Barrels and other props count as enemies to the game, but nobody controls them.
    private static bool Hostile(CharacterBody self, CharacterBody other) =>
        other && other.master && other.teamComponent && self.teamComponent &&
        TeamMask.GetEnemyTeams(self.teamComponent.teamIndex).HasTeam(other.teamComponent.teamIndex);

    internal static int Near(CharacterBody self, float radius) =>
        CharacterBody.readOnlyInstancesList.Count(b => Enemy(self, b) && (b.corePosition - self.corePosition).sqrMagnitude <= radius * radius);

    private void Death(DamageReport report)
    {
        var body = master.GetBody();
        var victim = report.victimBody;
        if (!body || report.attackerBody != body || !Hostile(body, victim)) return;
        State.Kill(victim.isElite, victim.isBoss, victim.isFlying, Near(body, 12f) >= 4);
        AddEnergy(victim.isBoss ? 25f : victim.isElite ? 8f : 4f);
    }

    private void Damage(DamageReport report)
    {
        var body = master.GetBody();
        var source = report.attackerBody;
        if (!body || report.victimBody != body || report.damageDealt <= 0f || !Hostile(body, source)) return;
        float lost = Mathf.Min(report.damageDealt, report.combinedHealthBeforeDamage) / Mathf.Max(1f, body.healthComponent.fullCombinedHealth);
        State.Hit(lost, source.isFlying, (source.corePosition - body.corePosition).sqrMagnitude > 225f, source.isBoss,
            Time.time - lastHit < 1.5f, Near(body, 12f) >= 4);
        AddEnergy(20f * lost);
        lastHit = Time.time;
    }

    private void Charged(TeleporterInteraction teleporter)
    {
        if (master.GetBody() && Run.instance) State.Teleporter(Run.instance.stageClearCount);
    }
}

// Sits on each form's body: remembers the bite combo, listens for the evolution keys and runs the adaptations.
public sealed class ShinCore : MonoBehaviour
{
    internal static KeyCode EvolveKey = KeyCode.V;
    public ShinRig Rig;
    public int Form;
    private CharacterBody body;
    private EntityStateMachine machine;
    private ShinGrowth growth;
    private int combo, applied;
    private bool announced;
    private float comboEnds, nextTarget, nextPulse, nextIntercept, regenUntil, lastHealth;

    internal ShinGrowth Growth => growth ? growth : growth = ShinGrowth.Of(body);

    private void Awake()
    {
        body = GetComponent<CharacterBody>();
        machine = EntityStateMachine.FindByCustomName(gameObject, "Body");
    }

    internal int NextStrike(int count, float lasts)
    {
        if (Time.fixedTime >= comboEnds) combo = 0;
        int strike = combo;
        combo = (combo + 1) % count;
        comboEnds = Time.fixedTime + lasts;
        return strike;
    }

    private bool Listening()
    {
        var user = LocalUserManager.GetFirstLocalUser();
        return user != null && user.cachedBody == body && !user.isUIFocused && !PauseManager.isPaused && body.healthComponent.alive;
    }

    // A controller has one button to spare, D-pad left: it opens the cards, a tap moves to the next one and holding it takes that card.
    internal const float HoldTime = 0.6f;
    internal int Marked { get; private set; }
    internal float Holding { get; private set; }
    private bool wasDown, fresh;

    internal static bool OnPad => LocalUserManager.GetFirstLocalUser()?.eventSystem?.currentInputSource == RoR2.UI.MPEventSystem.InputSource.Gamepad;

    private static bool PadDown()
    {
        var pads = LocalUserManager.GetFirstLocalUser()?.inputPlayer?.controllers.Joysticks;
        if (pads == null) return false;
        foreach (var pad in pads)
            if (pad.GetTemplate<Rewired.IGamepadTemplate>() is { } shape && shape.dPad.left.value) return true;
        return false;
    }

    private void Update()
    {
        if (!Growth) return;
        bool down = PadDown(), pressed = down && !wasDown, released = !down && wasDown;
        wasDown = down;
        if (!Growth.State.Ready)
        {
            announced = false;
            return;
        }
        if (!Listening())
        {
            Holding = 0f;
            return;
        }
        var state = Growth.State;
        if (!announced)
        {
            announced = true;
            ShinSound.Play("ready", gameObject);
        }
        if (state.Choices.Count == 0)
        {
            if (!pressed && !Input.GetKeyDown(EvolveKey)) return;
            state.Offer();
            Marked = 0;
            Holding = 0f;
            // The press that opened the cards must not also pick one.
            fresh = down;
            return;
        }
        if (pressed) fresh = false;
        if (released && !fresh && Holding < HoldTime) Marked = (Marked + 1) % state.Choices.Count;
        Holding = down && !fresh ? Holding + Time.unscaledDeltaTime : 0f;
        int chosen = Holding >= HoldTime ? Marked : -1;
        for (int i = 0; i < state.Choices.Count; i++)
            if (Input.GetKeyDown((KeyCode)((int)KeyCode.Alpha1 + i))) chosen = i;
        if (chosen < 0) return;
        state.Choose(chosen);
        Holding = 0f;
        fresh = down;
        ShinSound.Play("adapt", gameObject);
    }

    private void FixedUpdate()
    {
        if (!Growth || !body.healthComponent.alive) return;
        ApplyTraits();
        if (Form == 4) Growth.AddEnergy(1.6f * Time.fixedDeltaTime);
        if (!machine) return;
        // He chose an adaptation that comes with a new body: change as soon as his feet are on the ground.
        if (Growth.State.Form > Form && body.characterMotor.isGrounded && machine.state is not ShinEvolve && body.hasEffectiveAuthority)
            machine.SetInterruptState(new ShinEvolve(), InterruptPriority.Frozen);
        if (!Growth.SeenEntrance && machine.state is GenericCharacterMain && body.characterMotor.isGrounded)
        {
            Growth.SeenEntrance = true;
            if (Form == 2) Rig.Entrance();
        }
        if (NetworkServer.active && machine.state is not ShinEvolve and not ShinArrive) Adapt();
    }

    // Extra armor while an attack lasts. Kept apart from his adaptations, so that gaining one in the middle of it upsets neither.
    private float guard;
    internal float Guard
    {
        set
        {
            body.baseArmor += value - guard;
            guard = value;
            body.MarkAllStatsDirty();
        }
    }

    private void ApplyTraits()
    {
        if (applied == Growth.State.Count) return;
        applied = Growth.State.Count;
        var plain = BodyCatalog.GetBodyPrefabBodyComponent(body.bodyIndex);
        body.baseArmor = plain.baseArmor + (Growth.Has(Trait.HardenedCarapace) ? 15f : 0f) + guard;
        body.baseRegen = plain.baseRegen + (Growth.Has(Trait.AcceleratedRegeneration) ? 1f : 0f);
        body.MarkAllStatsDirty();
    }

    private void Adapt()
    {
        float now = Time.fixedTime;
        var health = body.healthComponent;
        if (health.health < lastHealth - 0.01f * health.fullHealth) regenUntil = now + 4f;
        if (Growth.Has(Trait.AcceleratedRegeneration) && now < regenUntil)
        {
            health.Heal(health.fullHealth * 0.015f * Time.fixedDeltaTime, default, false);
            Rig.Flare(Trait.AcceleratedRegeneration);
        }
        lastHealth = health.health;

        if (Growth.Has(Trait.DorsalTargeting) && now >= nextTarget)
        {
            nextTarget = now + (Form == 4 ? 1.8f : 2.6f);
            var target = Targets(40f, flying: true).FirstOrDefault();
            if (target)
            {
                ShinBeam.Flash(Rig.BackPoint(), Mark(target), 0.35f * Rig.Scale, 0.35f);
                Rig.Flare(Trait.DorsalTargeting);
                ShinSound.Play("ray", gameObject);
                ShinDamage.Blast(body, Mark(target), 1.5f, Form == 4 ? 2.6f : 1.6f, 0.7f, 200f, atomic: true);
            }
        }
        if (Growth.Has(Trait.ThermalDischarge) && now >= nextPulse && ShinGrowth.Near(body, 9f) >= 4)
        {
            nextPulse = now + 8f;
            Rig.Flare(Trait.ThermalDischarge);
            ShinSpray.Burst(body.footPosition + Vector3.up, SprayKind.Steam, 60, 9f);
            RiftmawArt.DustAt(body.footPosition, RiftmawArt.SlamDust, 2.4f, out _);
            ShinSound.Play("pulse", gameObject);
            Rig.Shake(0.3f, 0.4f, 40f);
            ShinDamage.Blast(body, body.corePosition, 11f, 3.5f, 1f, 1500f, DamageType.IgniteOnHit, atomic: true);
        }
        if (Growth.Has(Trait.AtomicInterception) && now >= nextIntercept)
        {
            nextIntercept = now + 0.2f;
            foreach (var shot in InstanceTracker.GetInstancesList<ProjectileController>())
            {
                if (!shot || !shot.teamFilter || shot.teamFilter.teamIndex == body.teamComponent.teamIndex || shot.cannotBeDeleted
                    || (shot.transform.position - body.corePosition).sqrMagnitude > 14f * 14f) continue;
                nextIntercept = now + (Form == 4 ? 2f : 3.5f);
                ShinBeam.Flash(Rig.BackPoint(), shot.transform.position, 0.25f * Rig.Scale, 0.25f);
                ShinSound.Play("zap", gameObject);
                Rig.Flare(Trait.AtomicInterception);
                Destroy(shot.gameObject);
                break;
            }
        }
    }

    internal IEnumerable<CharacterBody> Targets(float range, bool flying) =>
        CharacterBody.readOnlyInstancesList.Where(b => ShinGrowth.Enemy(body, b) && (!flying || b.isFlying)
                && (b.corePosition - body.corePosition).sqrMagnitude < range * range && (Sees(b.corePosition) || Sees(Above(b))))
            .OrderBy(b => (b.corePosition - body.corePosition).sqrMagnitude * (b.isFlying ? 0.35f : 1f)).ToList();

    // An enemy climbing out of the ground has its middle still buried, so he shoots at the part that shows.
    internal Vector3 Mark(CharacterBody target) => Sees(target.corePosition) ? target.corePosition : Above(target);
    private static Vector3 Above(CharacterBody target) => new(target.corePosition.x, Mathf.Max(target.corePosition.y, target.footPosition.y) + 1f, target.corePosition.z);

    private bool Sees(Vector3 point) =>
        // Without asking for the hit, some terrain reports one where there is nothing. See BlastReach.
        !Physics.Linecast(Rig.BackPoint() + Vector3.up, point, out _, LayerIndex.world.mask, QueryTriggerInteraction.Ignore);
}

internal static class ShinDamage
{
    // Blast filters see a whole enemy, so an attack's shape is tested against each of its hurt boxes.
    private static bool Touches(HealthComponent target, System.Predicate<HurtBox> shape)
    {
        var body = target ? target.body : null;
        if (!body) return false;
        if (!body.hurtBoxGroup || body.hurtBoxGroup.hurtBoxes == null) return body.mainHurtBox && shape(body.mainHurtBox);
        foreach (var box in body.hurtBoxGroup.hurtBoxes)
            if (box && box.collider && shape(box)) return true;
        return false;
    }

    // Every hit he deals goes through here, so Focused Fission can lift atomic damage against bosses.
    internal static int Blast(CharacterBody body, Vector3 center, float radius, float multiplier, float proc, float force,
        DamageType type = DamageType.Generic, bool atomic = false, DamageSource source = DamageSource.NoneSpecified,
        System.Predicate<HurtBox> filter = null, System.Collections.Generic.HashSet<HealthComponent> struck = null,
        bool? critical = null, Vector3 bonus = default, System.Collections.Generic.List<Vector3> points = null)
    {
        bool crit = critical ?? body.RollCrit();
        var growth = ShinGrowth.Of(body);
        if (!atomic || !growth || !growth.Has(Trait.FocusedFission)) return Fire(multiplier, filter);
        return Fire(multiplier * 1.3f, box => Boss(box) && (filter == null || filter(box)))
            + Fire(multiplier, box => !Boss(box) && (filter == null || filter(box)));

        static bool Boss(HurtBox box) => box.healthComponent && box.healthComponent.body && box.healthComponent.body.isBoss;

        int Fire(float scale, System.Predicate<HurtBox> only)
        {
            var result = new BlastAttack
            {
                attacker = body.gameObject,
                inflictor = body.gameObject,
                teamIndex = body.teamComponent.teamIndex,
                // The game only runs a filter callback in this mode; in any other it is silently ignored.
                attackerFiltering = AttackerFiltering.CustomFilter,
                position = center,
                radius = radius,
                baseDamage = body.damage * scale,
                baseForce = force,
                bonusForce = bonus,
                procCoefficient = proc,
                crit = crit,
                damageType = new DamageTypeCombo(type, DamageTypeExtended.Generic, source),
                falloffModel = BlastAttack.FalloffModel.None,
                losType = BlastAttack.LoSType.None,
                filterCallback = new BlastReach(body.healthComponent, center, only == null ? null : target => Touches(target, only)).Allows
            }.Fire();
            for (int i = 0; i < result.hitCount; i++)
            {
                var hurt = result.hitPoints[i].hurtBox;
                if (!hurt) continue;
                struck?.Add(hurt.healthComponent);
                points?.Add(hurt.transform.position);
            }
            return result.hitCount;
        }
    }
}

internal static class ShinHud
{
    private static readonly (string Name, string Text)[] Traits =
    {
        ("Dorsal Targeting", "Beams from your back strike flying enemies on their own."),
        ("Hardened Carapace", "Gain 15 armor."),
        ("Accelerated Regeneration", "Heal quickly for 4s after being hurt."),
        ("Thermal Discharge", "Release a burning pulse when 4 enemies surround you."),
        ("Atomic Interception", "Beams from your back shoot down incoming projectiles."),
        ("Focused Fission", "Atomic attacks deal 30% more damage to bosses.")
    };
    private static GUIStyle label, body, title, small;
    private static readonly Sprite[] icons = new Sprite[6];
    private static readonly Color Purple = new(0.71f, 0.30f, 1f), Panel = new(0.055f, 0.02f, 0.085f, 0.9f), Empty = new(0.055f, 0.02f, 0.085f, 0.45f);

    internal static void Draw()
    {
        if (Event.current.type != EventType.Repaint || !Run.instance || PauseManager.isPaused) return;
        var user = LocalUserManager.GetFirstLocalUser();
        var self = user?.cachedBody;
        if (!self || !self.healthComponent.alive || user.isUIFocused || !self.TryGetComponent<ShinCore>(out var core) || !core.Growth) return;
        var state = core.Growth.State;
        float scale = Mathf.Clamp(Screen.height / 1080f, 0.7f, 1.6f);
        label ??= new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold };
        title ??= new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        body ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperCenter, wordWrap = true };
        small ??= new GUIStyle(GUI.skin.label);
        small.fontSize = Mathf.RoundToInt(11f * scale);
        label.fontSize = Mathf.RoundToInt(13f * scale);
        title.fontSize = Mathf.RoundToInt(17f * scale);
        body.fontSize = Mathf.RoundToInt(14f * scale);
        Color original = GUI.color;

        float x = Screen.width * 0.065f, y = Screen.height * 0.795f, width = 250f * scale;   // clear of the game's own buff icons
        bool nuclear = core.Form == 4;
        float fill = nuclear ? core.Growth.Energy / 100f : (float)(state.Points / Mathf.Max(1, state.Required));
        string text = nuclear ? $"NUCLEAR ENERGY   {Mathf.FloorToInt(core.Growth.Energy)}%" : $"MUTATION   {Mathf.FloorToInt(100f * fill)}%";
        Box(new Rect(x, y, width, 29f * scale), Panel);
        GUI.Label(new Rect(x + 7f * scale, y, width, 23f * scale), text, label);
        Box(new Rect(x + 3f * scale, y + 23f * scale, (width - 6f * scale) * Mathf.Clamp01(fill), 3f * scale),
            state.Ready ? Color.Lerp(Purple, Color.white, 0.5f + 0.5f * Mathf.Sin(Time.time * 6f)) : Purple);

        // The adaptations he carries, with room left for the ones still to come. Holding the scoreboard key names them.
        float slot = 34f * scale, above = y - slot - 5f * scale;
        int taken = 0;
        bool naming = RoR2.UI.HUD.readOnlyInstanceList.Any(hud => hud.localUserViewer == user && hud.scoreboardPanel && hud.scoreboardPanel.activeSelf);
        foreach (var trait in state.Acquired)
        {
            var place = new Rect(x + taken * (slot + 5f * scale), above, slot, slot);
            Picture(place, trait);
            if (naming)
            {
                var row = new Rect(x, above - (4 - taken) * 47f * scale, 380f * scale, 44f * scale);
                Box(row, Panel);
                Picture(new Rect(row.x + 5f * scale, row.y + 5f * scale, slot, slot), trait);
                GUI.Label(new Rect(row.x + 46f * scale, row.y + 1f * scale, row.width, 22f * scale), Traits[(int)trait].Name, label);
                GUI.Label(new Rect(row.x + 46f * scale, row.y + 20f * scale, row.width - 48f * scale, 24f * scale), Traits[(int)trait].Text, small);
            }
            taken++;
        }
        for (int i = taken; i < 4; i++) Box(new Rect(x + i * (slot + 5f * scale), above, slot, slot), Empty);
        y = above - 1f * scale;

        if (state.Ready && state.Choices.Count == 0 && !naming)
        {
            var row = new Rect(x, y - 29f * scale, width, 25f * scale);
            Box(row, Panel);
            row.x += 7f * scale;
            GUI.Label(row, $"[{(ShinCore.OnPad ? "D-pad Left" : ShinCore.EvolveKey)}]  {(nuclear ? "Adapt" : "Evolve")}", label);
        }
        else if (state.Choices.Count > 0)
        {
            float w = 250f * scale, h = 158f * scale, gap = 14f * scale;
            float left = (Screen.width - state.Choices.Count * w - (state.Choices.Count - 1) * gap) * 0.5f, top = Screen.height * 0.64f;
            bool pad = ShinCore.OnPad;
            if (pad)
            {
                var hint = new Rect((Screen.width - 420f * scale) * 0.5f, top - 36f * scale, 420f * scale, 28f * scale);
                Box(hint, Panel);
                GUI.Label(hint, "D-pad Left:  tap for next,  hold to choose", title);
            }
            for (int i = 0; i < state.Choices.Count; i++)
            {
                var (name, about) = Traits[(int)state.Choices[i]];
                var card = new Rect(left + i * (w + gap), top, w, h);
                Box(card, Panel);
                Box(new Rect(card.x, card.y, w, 3f * scale), Purple);
                if (pad && i == core.Marked)
                {
                    // The marked card is framed, and the frame's foot fills while the button is held.
                    foreach (var side in new[] { new Rect(card.x, card.y, w, 3f * scale), new Rect(card.x, card.y, 3f * scale, h), new Rect(card.xMax - 3f * scale, card.y, 3f * scale, h) })
                        Box(side, Color.white);
                    Box(new Rect(card.x, card.yMax - 8f * scale, w, 8f * scale), Empty);
                    Box(new Rect(card.x, card.yMax - 8f * scale, w * Mathf.Clamp01(core.Holding / ShinCore.HoldTime), 8f * scale), Color.white);
                }
                Picture(new Rect(card.x + (w - 48f * scale) * 0.5f, card.y + 12f * scale, 48f * scale, 48f * scale), state.Choices[i]);
                GUI.Label(new Rect(card.x, card.y + 64f * scale, w, 26f * scale), pad ? name : $"[{i + 1}]  {name}", title);
                GUI.Label(new Rect(card.x + 12f * scale, card.y + 94f * scale, w - 24f * scale, h - 98f * scale), about, body);
            }
        }
        GUI.color = original;

        static void Picture(Rect rect, Trait trait)
        {
            var icon = icons[(int)trait] ? icons[(int)trait] : icons[(int)trait] = RiftmawArt.Icon("Shin_" + trait);
            GUI.color = Color.white;
            GUI.DrawTexture(rect, icon.texture);
        }

        static void Box(Rect rect, Color color)
        {
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = Color.white;
        }
    }
}
