using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using EntityStates;
using KinematicCharacterController;
using R2API;
using RoR2;
using RoR2.ContentManagement;
using RoR2.Skills;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Riftmaw.Shin;

internal static class ShinContent
{
    private sealed class Shape
    {
        internal float Health, HealthPerLevel, Damage, Armor, Speed, Size, Height, Radius, Mass, Reach, CameraBack, CameraUp;
        internal string Head, Chest;
    }

    // His clips are already paced for his weight, so every form attacks at 1.0 and attack speed items scale that.
    private static readonly Dictionary<int, Shape> Forms = new()
    {
        [2] = new Shape { Health = 160f, HealthPerLevel = 48f, Damage = 11f, Armor = 10f, Speed = 5.6f, Size = 1.35f, Height = 2.3f, Radius = 0.9f,
            Mass = 220f, Reach = 4.5f, CameraBack = -13.5f, CameraUp = 1.3f, Head = "head", Chest = "spine1" },
        [3] = new Shape { Health = 200f, HealthPerLevel = 50f, Damage = 13f, Armor = 20f, Speed = 4.8f, Size = 1.25f, Height = 3.2f, Radius = 0.95f,
            Mass = 320f, Reach = 5.5f, CameraBack = -15.5f, CameraUp = 1.9f, Head = "head", Chest = "spine2" },
        [4] = new Shape { Health = 240f, HealthPerLevel = 54f, Damage = 16f, Armor = 20f, Speed = 4.2f, Size = 1.3f, Height = 4.6f, Radius = 1.25f,
            Mass = 600f, Reach = 7.5f, CameraBack = -21f, CameraUp = 3.0f, Head = "head", Chest = "spine1" }
    };

    private const string Prefix = "RIFTMAW_SHIN_";
    private static readonly FieldInfo SkillFamilyField = typeof(GenericSkill).GetField("_skillFamily", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
    private static readonly FieldInfo PairsField = typeof(ChildLocator).GetField("transformPairs", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

    internal static float Size(int form) => Forms[form].Size;
    internal static string BodyName(int form) => $"ShinForm{form}Body";

    private static readonly Dictionary<string, string> Text = new()
    {
        ["NAME"] = "Shin Godzilla",
        ["SUBTITLE"] = "A God Incarnate",
        ["DESCRIPTION"] = "Shin Godzilla is an organism in constant pain that evolves through three forms during a run.<style=cSub>\r\n\r\n"
            + "< ! > Kills, damage taken, bosses and teleporters fill the Mutation gauge. When it is full, evolve and choose an adaptation.\r\n\r\n"
            + "< ! > The adaptations you are offered lean toward whatever has been hurting you.\r\n\r\n"
            + "< ! > Your second form is fast but fragile. Slide through crowds and leave them standing in your blood.\r\n\r\n"
            + "< ! > In your fourth form the gauge becomes Nuclear Energy. Lash enemies with your tail to refill it for Atomic Breath.</style>",
        ["SKIN"] = "Shin Godzilla",
        ["LORE"] = "<style=cMono>// XENOBIOLOGY DIVISION - SPECIMEN 0 - WORKING NOTES //</style>\r\n\r\n"
            + "Entry 1. Recovered tissue sample from the shoreline. The blood is still hot. It has been hot for nine hours. "
            + "The container it came in has been replaced twice.\r\n\r\n"
            + "Entry 2. Sequenced the sample. Its genome is eight times the length of ours and none of it is idle. "
            + "Asked for a second machine, because I did not believe the first.\r\n\r\n"
            + "Entry 5. Field team made visual contact. It crawls. It bleeds from the neck when it moves and it does not stop moving. "
            + "They said it looked like it was in pain. They asked if they should put it down.\r\n\r\n"
            + "Entry 6. They tried. The rounds went in. By evening the footage shows plating where the wounds had been.\r\n\r\n"
            + "Entry 9. It stood up today. Nobody taught it to. It fell on its chest, split open, and something taller got out of what was left.\r\n\r\n"
            + "Entry 11. I have been writing \"it is adapting to the planet.\" That is wrong, and I have gone back and struck it out. "
            + "It is adapting to whatever hurts it. We should think carefully about what we do next.\r\n\r\n"
            + "Entry 12. The tail sample has begun to grow fingers.\r\n\r\n"
            + "<style=cMono>// NOTES END //</style>",
        ["OUTRO"] = "..and so it left, still changing.",
        ["FAILURE"] = "..and so it froze, its last shape unfinished.",
        ["PASSIVE_NAME"] = "Perfect Organism",
        ["PASSIVE_DESC"] = "Kills, damage taken, bosses and teleporters build <style=cIsUtility>Mutation</style>. When it is full, <style=cIsUtility>evolve</style> into your next form and choose <style=cIsUtility>1 of 3 adaptations</style>. You keep up to 4.",
        ["PASSIVE4_DESC"] = "Kills, tail hits and damage taken build <style=cIsUtility>Nuclear Energy</style>, which also recovers slowly. Finishing a teleporter grants another <style=cIsUtility>adaptation</style>, up to 4.",
        ["BITE_NAME"] = "Snapping Bite",
        ["BITE_DESC"] = "Snap twice for <style=cIsDamage>220% damage</style>, then lunge into a chomp for <style=cIsDamage>420% damage</style>. Aim up to snap at <style=cIsUtility>flying</style> enemies.",
        ["GILL_NAME"] = "Gill Burst",
        ["GILL_DESC"] = "<style=cIsDamage>Burning</style>. Spray scalding blood from your gills for <style=cIsDamage>6x90% damage</style>. It leaves a pool that <style=cIsUtility>slows</style> enemies and deals <style=cIsDamage>120% damage per second</style>. Aim up to spray <style=cIsUtility>flying</style> enemies.",
        ["SLIDE_NAME"] = "Belly Slide",
        ["SLIDE_DESC"] = "Kick off and plough forward on your belly, dealing <style=cIsDamage>450% damage</style> to everything you hit.",
        ["THROES_NAME"] = "Death Throes",
        ["THROES_DESC"] = "<style=cIsUtility>Stunning</style>. Thrash wildly for <style=cIsDamage>3x300% damage</style>, then slam down for <style=cIsDamage>650% damage</style>.",
        ["MAUL_NAME"] = "Lurching Maul",
        ["MAUL_DESC"] = "Swing your body left and right for <style=cIsDamage>320% damage</style>, then slam down jaws first for <style=cIsDamage>600% damage</style>. Aim up to snap at <style=cIsUtility>flying</style> enemies.",
        ["WHIP_NAME"] = "Tail Whip",
        ["WHIP_DESC"] = "<style=cIsUtility>Stunning</style>. Crack your tail down in a long line for <style=cIsDamage>650% damage</style>. It also hits <style=cIsUtility>flying</style> enemies above the line.",
        ["COLLAPSE_NAME"] = "Collapse",
        ["COLLAPSE_DESC"] = "<style=cIsUtility>Stunning</style>. Throw yourself forward and crash down for <style=cIsDamage>600% damage</style> around you.",
        ["MELT_NAME"] = "Meltdown",
        ["MELT_DESC"] = "<style=cIsDamage>Burning</style>. Vent steam for <style=cIsDamage>100% damage</style> per hit, then cough up a wavering blast for <style=cIsDamage>220% damage</style> per hit. <style=cIsHealth>Costs 8% of your current health</style>.",
        ["LASH_NAME"] = "Tail Lash",
        ["LASH_DESC"] = "Sweep your tail twice for <style=cIsDamage>400% damage</style>, then stab down for <style=cIsDamage>760% damage</style>. Hits restore <style=cIsUtility>Nuclear Energy</style>.",
        ["BARRAGE_NAME"] = "Dorsal Barrage",
        ["BARRAGE_DESC"] = "Fire 4 volleys of beams from your back that seek up to 4 enemies for <style=cIsDamage>200% damage</style> each. Prefers <style=cIsUtility>flying</style> enemies.",
        ["MARCH_NAME"] = "Unstoppable March",
        ["MARCH_DESC"] = "Stride forward for 5s with <style=cIsUtility>60 armor</style> and <style=cIsUtility>no knockback</style>. Every step shakes the ground for <style=cIsDamage>200% damage</style>.",
        ["BREATH_NAME"] = "Atomic Breath",
        ["BREATH_DESC"] = "Pour out smoke, then fire, then a piercing beam for <style=cIsDamage>160% damage</style> per hit. Hold to keep firing. Gain <style=cIsUtility>40 armor</style> throughout. Needs <style=cIsUtility>25% Nuclear Energy</style> and drains it."
    };

    internal static void ApplyLanguage()
    {
        var language = Language.currentLanguage;
        if (language == null) return;
        foreach (var entry in Text) language.SetStringByToken(Prefix + entry.Key, entry.Value);
    }

    internal static IEnumerator Load(ContentPack pack, GameObject source)
    {
        var bodies = new GameObject[3];
        for (int form = 2; form <= 4; form++)
        {
            var body = bodies[form - 2] = CreateBody(source, form);
            var skills = body.GetComponent<SkillLocator>();
            skills.passiveSkill = new SkillLocator.PassiveSkill
            {
                enabled = true,
                skillNameToken = Prefix + "PASSIVE_NAME",
                skillDescriptionToken = Prefix + (form == 4 ? "PASSIVE4_DESC" : "PASSIVE_DESC"),
                icon = RiftmawArt.Icon("Shin_Passive")
            };
            if (form == 2)
            {
                Equip<SnappingBite>(pack, skills.primary, "BITE", 0f);
                Equip<GillBurst>(pack, skills.secondary, "GILL", 5f);
                Equip<BellySlide>(pack, skills.utility, "SLIDE", 5f);
                Equip<DeathThroes>(pack, skills.special, "THROES", 10f);
            }
            else if (form == 3)
            {
                Equip<LurchingMaul>(pack, skills.primary, "MAUL", 0f);
                Equip<TailWhip>(pack, skills.secondary, "WHIP", 6f);
                Equip<Collapse>(pack, skills.utility, "COLLAPSE", 7f);
                Equip<Meltdown>(pack, skills.special, "MELT", 12f);
            }
            else
            {
                Equip<TailLash>(pack, skills.primary, "LASH", 0f);
                Equip<DorsalBarrage>(pack, skills.secondary, "BARRAGE", 8f);
                Equip<UnstoppableMarch>(pack, skills.utility, "MARCH", 10f);
                Equip<ShinAtomicBreath>(pack, skills.special, "BREATH", 3f);
            }
            var model = body.GetComponent<ModelLocator>().modelTransform.gameObject;
            yield return AddSkin(model, model.GetComponentInChildren<ShinRig>(true), form);
        }

        ShinSound.Load();
        RoR2Application.onLoad = (System.Action)System.Delegate.Combine(RoR2Application.onLoad, new System.Action(ShinSound.Load));
        ShinScene.Get(2);
        ShinScene.Get(3);
        yield return null;
        var display = CreateDisplay();
        yield return AddSkin(display, display.GetComponentInChildren<ShinRig>(true), 2);
        var survivor = ScriptableObject.CreateInstance<SurvivorDef>();
        ((ScriptableObject)survivor).name = "ShinGodzilla";
        survivor.cachedName = "ShinGodzilla";
        survivor.bodyPrefab = bodies[0];
        survivor.displayPrefab = display;
        survivor.displayNameToken = Prefix + "NAME";
        survivor.descriptionToken = Prefix + "DESCRIPTION";
        survivor.outroFlavorToken = Prefix + "OUTRO";
        survivor.mainEndingEscapeFailureFlavorToken = Prefix + "FAILURE";
        survivor.primaryColor = new Color(0.62f, 0.24f, 0.86f);
        survivor.desiredSortPosition = 91f;

        pack.bodyPrefabs.Add(bodies);
        pack.survivorDefs.Add(new[] { survivor });
        pack.entityStateTypes.Add(new[]
        {
            typeof(SnappingBite), typeof(GillBurst), typeof(BellySlide), typeof(DeathThroes), typeof(LurchingMaul), typeof(TailWhip), typeof(Collapse),
            typeof(Meltdown), typeof(TailLash), typeof(DorsalBarrage), typeof(UnstoppableMarch), typeof(ShinAtomicBreath), typeof(ShinEvolve), typeof(ShinArrive)
        });
        ApplyLanguage();
    }

    private static GameObject CreateBody(GameObject source, int form)
    {
        var shape = Forms[form];
        var prefab = source.InstantiateClone(BodyName(form));
        var body = prefab.GetComponent<CharacterBody>();
        body.baseNameToken = Prefix + "NAME";
        body.subtitleNameToken = Prefix + "SUBTITLE";
        body.baseMaxHealth = shape.Health;
        body.levelMaxHealth = shape.HealthPerLevel;
        body.baseDamage = shape.Damage;
        body.levelDamage = shape.Damage * 0.2f;
        body.baseArmor = shape.Armor;
        body.baseMoveSpeed = shape.Speed;
        body.baseAcceleration = form == 2 ? 45f : form == 3 ? 34f : 26f;
        body.sprintingSpeedMultiplier = 1.45f;
        body.portraitIcon = RiftmawArt.Icon("Shin_Portrait" + form).texture;

        prefab.GetComponent<CharacterMotor>().mass = shape.Mass;
        prefab.GetComponent<CharacterDirection>().turnSpeed *= form == 2 ? 0.7f : form == 3 ? 0.5f : 0.35f;
        prefab.GetComponent<Interactor>().maxInteractionDistance = shape.Reach;
        var capsule = prefab.GetComponent<CapsuleCollider>();
        float floor = capsule.center.y - capsule.height * 0.5f, growth = shape.Height / capsule.height;
        prefab.GetComponent<KinematicCharacterMotor>().SetCapsuleDimensions(shape.Radius, shape.Height, floor + shape.Height * 0.5f);
        var eye = body.aimOriginTransform.localPosition;
        body.aimOriginTransform.localPosition = new Vector3(eye.x, floor + shape.Height * 0.82f, eye.z);

        var cameraTarget = prefab.GetComponent<CameraTargetParams>();
        cameraTarget.cameraParams = Object.Instantiate(cameraTarget.cameraParams);
        var view = cameraTarget.cameraParams.data;
        view.idealLocalCameraPos = new Vector3(form == 4 ? 2.4f : 1.4f, 0.8f, shape.CameraBack);
        view.pivotVerticalOffset = shape.CameraUp;
        cameraTarget.cameraParams.data = view;

        // The commando's skeleton stays (hurt boxes and effects hang from it) but nothing of him is drawn.
        var locator = prefab.GetComponent<ModelLocator>();
        locator.normalizeToFloor = form == 2;
        var model = locator.modelTransform;
        model.localScale *= growth;
        var oldSkin = model.GetComponent<ModelSkinController>();
        if (oldSkin) Object.DestroyImmediate(oldSkin);
        foreach (var renderer in model.GetComponentsInChildren<Renderer>(true)) Object.DestroyImmediate(renderer);

        var rig = ShinModel.Get(form).Create(model, shape.Size);
        rig.Body = body;
        var core = prefab.AddComponent<ShinCore>();
        core.Rig = rig;
        core.Form = form;

        var looks = model.GetComponent<CharacterModel>();
        looks.itemDisplayRuleSet = ShinItems.For(form, looks.itemDisplayRuleSet);
        var children = model.GetComponent<ChildLocator>();
        var pairs = (ChildLocator.NameTransformPair[])((ChildLocator.NameTransformPair[])PairsField.GetValue(children)).Clone();
        for (int i = 0; i < pairs.Length; i++)
        {
            string bone = pairs[i].name switch { "Head" or "HeadCenter" => shape.Head, "Chest" => shape.Chest, "Pelvis" or "Stomach" => "pelvis", _ => null };
            if (bone != null) pairs[i].transform = Array.Find(rig.Bones, b => b.name == bone);
        }
        // Items hang from his own bones, by name.
        PairsField.SetValue(children, pairs.Concat(rig.Bones.Select(b => new ChildLocator.NameTransformPair { name = b.name, transform = b })).ToArray());

        if (form > 2)
            EntityStateMachine.FindByCustomName(prefab, "Body").initialStateType = new SerializableEntityStateType(typeof(ShinArrive));
        return prefab;
    }

    private static GameObject CreateDisplay()
    {
        var holder = new GameObject("ShinDisplaySource");
        holder.SetActive(false);
        Object.DontDestroyOnLoad(holder);
        var stage = RiftmawArt.Node(holder.transform, "Shin Display", Vector3.zero);
        var rig = ShinModel.Get(2).Create(stage, 0.62f);
        rig.transform.localRotation = Quaternion.Euler(0f, 28f, 0f);
        rig.transform.localPosition = new Vector3(0f, 0f, -0.2f);
        Lamp("Key", new Vector3(1.7f, 2.4f, 2.6f), new Color(1f, 0.88f, 0.8f), 5f, 8f);
        Lamp("Fill", new Vector3(-1.8f, 1.2f, 1.8f), new Color(0.75f, 0.78f, 1f), 2.4f, 7f);
        Lamp("Rim", new Vector3(0.4f, 2.4f, -2f), new Color(0.75f, 0.45f, 1f), 4f, 7f);
        var framing = stage.gameObject.AddComponent<ModelPanelParameters>();
        framing.focusPointTransform = RiftmawArt.Node(stage, "Focus", new Vector3(0f, 0.8f, 0f));
        framing.cameraPositionTransform = RiftmawArt.Node(stage, "Camera", new Vector3(3.1f, 1.9f, 4.8f));
        framing.minDistance = 3f;
        framing.maxDistance = 9f;
        return stage.gameObject;

        void Lamp(string name, Vector3 position, Color color, float intensity, float range)
        {
            var light = RiftmawArt.Node(stage, name, position).gameObject.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = color;
            light.range = range;
            light.intensity = intensity;
            light.renderMode = LightRenderMode.ForcePixel;
            light.shadows = LightShadows.None;
        }
    }

    private static IEnumerator AddSkin(GameObject model, ShinRig rig, int form)
    {
        var controller = model.AddComponent<ModelSkinController>();
        var skin = ScriptableObject.CreateInstance<SkinDef>();
        skin.name = $"ShinForm{form}" + (rig.Body ? "" : "Display");
        skin.nameToken = Prefix + "SKIN";
        skin.icon = RiftmawArt.Icon("Shin_Portrait" + form);
        skin.rootObject = model;
        skin.skinDefParams = ScriptableObject.CreateInstance<SkinDefParams>();
        skin.skinDefParams.rendererInfos = new[]
        {
            new CharacterModel.RendererInfo
            {
                renderer = rig.Skin,
                defaultMaterial = rig.Skin.sharedMaterial,
                defaultShadowCastingMode = rig.Skin.shadowCastingMode
            }
        };
        skin.skinDefParams.gameObjectActivations = new[] { new SkinDefParams.GameObjectActivation { gameObject = rig.gameObject, shouldActivate = true } };
        skin.skinDefParams.meshReplacements = Array.Empty<SkinDefParams.MeshReplacement>();
        model.GetComponent<CharacterModel>().baseRendererInfos = skin.skinDefParams.rendererInfos;
        yield return skin.BakeAsync();
        controller.skins = new[] { skin };
    }

    private static void Equip<T>(ContentPack pack, GenericSkill slot, string key, float cooldown) where T : EntityState
    {
        SkillDef definition = typeof(T) == typeof(ShinAtomicBreath) ? ScriptableObject.CreateInstance<NuclearSkillDef>() : ScriptableObject.CreateInstance<SkillDef>();
        ((ScriptableObject)definition).name = "Shin" + typeof(T).Name;
        definition.skillName = typeof(T).Name;
        definition.skillNameToken = Prefix + key + "_NAME";
        definition.skillDescriptionToken = Prefix + key + "_DESC";
        definition.icon = RiftmawArt.Icon("Shin_" + key);
        definition.activationStateMachineName = "Body";
        definition.activationState = new SerializableEntityStateType(typeof(T));
        definition.interruptPriority = InterruptPriority.Skill;
        definition.baseMaxStock = 1;
        definition.requiredStock = 1;
        definition.rechargeStock = 1;
        definition.stockToConsume = cooldown > 0f ? 1 : 0;
        definition.baseRechargeInterval = cooldown;
        definition.beginSkillCooldownOnSkillEnd = cooldown > 0f;
        definition.mustKeyPress = cooldown > 0f;
        definition.cancelSprintingOnActivation = true;
        definition.fullRestockOnAssign = true;
        definition.isCombatSkill = true;
        var family = ScriptableObject.CreateInstance<SkillFamily>();
        ((ScriptableObject)family).name = $"Shin{typeof(T).Name}Family";
        family.variants = new[] { new SkillFamily.Variant { skillDef = definition, viewableNode = new ViewablesCatalog.Node(definition.skillNameToken, false) } };
        SkillFamilyField.SetValue(slot, family);
        pack.skillFamilies.Add(new[] { family });
        pack.skillDefs.Add(new[] { definition });
    }
}
