using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx;
using EntityStates;
using KinematicCharacterController;
using R2API;
using RoR2;
using RoR2.ContentManagement;
using RoR2.Skills;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Riftmaw;

[BepInPlugin(Guid, "Godzilla", "0.32.0")]
[BepInDependency(PrefabAPI.PluginGUID)]
public sealed class RiftmawPlugin : BaseUnityPlugin
{
    internal const string Guid = "com.riftmaw.survivor";

    private PlaytestLog playtestLog;
    private Evolution.MutationPreview mutationPreview;

    private void Awake()
    {
        if (Config.Bind("Playtest", "MutationPreview", false, "Solo evolution progress and choices only. No stat changes.").Value)
            mutationPreview = new Evolution.MutationPreview();
        Shin.ShinCore.EvolveKey = Config.Bind("Shin Godzilla", "EvolveKey", KeyCode.V, "Opens the evolution choice when the Mutation gauge is full. Pick with 1, 2 or 3.").Value;
        ContentManager.collectContentPackProviders += add => add(new RiftmawContent());
        Language.onCurrentLanguageChanged += RiftmawContent.ApplyLanguage;
        if (Config.Bind("Playtest", "CombatLog", false, "Log solo combat events for Godzilla in the BepInEx log.").Value)
            playtestLog = new PlaytestLog(Logger);
    }

    private void Update() => mutationPreview?.Update();

    private void OnDestroy()
    {
        mutationPreview?.Dispose();
        playtestLog?.Dispose();
    }

    private GUIStyle heatLabel;

    private void OnGUI()
    {
        mutationPreview?.Draw();
        Shin.ShinHud.Draw();
        if (Event.current.type != EventType.Repaint || !Run.instance || PauseManager.isPaused)
            return;

        var user = LocalUserManager.GetFirstLocalUser();
        var body = user?.cachedBody;
        if (!body || !body.healthComponent.alive || user.isUIFocused ||
            !body.TryGetComponent<Reactor>(out var reactor))
            return;

        float scale = Mathf.Clamp(Screen.height / 1080f, 0.7f, 1.6f);
        float width = 218f * scale;
        float x = Screen.width * 0.065f;
        float y = Screen.height * 0.795f;   // clear of the game's own buff icons
        Color original = GUI.color;
        GUI.color = new Color(0.025f, 0.065f, 0.08f, 0.9f);
        GUI.DrawTexture(new Rect(x, y, width, 29f * scale), Texture2D.whiteTexture);
        GUI.color = Color.white;
        heatLabel ??= new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold };
        heatLabel.fontSize = Mathf.RoundToInt(13f * scale);
        GUI.Label(new Rect(x + 7f * scale, y, width, 23f * scale), $"REACTOR HEAT   {Mathf.FloorToInt(reactor.Heat)}%", heatLabel);
        GUI.color = Color.Lerp(new Color(0.15f, 0.56f, 0.79f), new Color(0.67f, 0.91f, 1f), reactor.Heat / 100f);
        GUI.DrawTexture(new Rect(x + 3f * scale, y + 23f * scale, (width - 6f * scale) * reactor.Heat / 100f, 3f * scale), Texture2D.whiteTexture);
        GUI.color = original;
    }
}

internal sealed class RiftmawContent : IContentPackProvider
{
    internal const float BaseMoveSpeed = 4.9f;
    internal const float SizeIncrease = 1.10f;
    private readonly ContentPack pack = new();
    private static readonly FieldInfo SkillFamilyField = typeof(GenericSkill).GetField("_skillFamily", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
    private const string Prefix = "RIFTMAW_";
    private static readonly string QuickShotText = "<style=cIsUtility>Tap:</style> Fire a piercing burst for "
        + $"<style=cIsDamage>3 x {AtomicBreath.DamagePerTick * 100f:0}% damage</style> without spending Heat. {AtomicBreath.QuickCooldown:0.0}s cooldown.\r\n";
    private static readonly Dictionary<string, string> Text = new()
    {
        ["NAME"] = "Godzilla",
        ["SUBTITLE"] = "King of the Monsters",
        ["DESCRIPTION"] = "Godzilla is a slow, durable brawler who builds Reactor Heat in close combat. Save it for a devastating atomic attack.<style=cSub>\r\n\r\n"
            + "< ! > Finish your claw combo with a bite. Aim up to catch low-flying enemies.\r\n\r\n"
            + "< ! > Let enemies close in, then use Tail Sweep to build Heat from up to five targets.\r\n\r\n"
            + "< ! > Tap your Special to pick off distant threats. Heat never decays, so you can save it for a boss.\r\n\r\n"
            + "< ! > At full Heat, hold Atomic Breath to scorch the area around you, or equip Atomic Blast to detonate a distant target.</style>",
        ["SKIN"] = "Godzilla 2014",
        ["SKIN_2019"] = "Godzilla 2019",
        ["SKIN_2024"] = "Godzilla 2024 Evolved",
        ["LORE"] = "<style=cMono>// SEISMIC SURVEY LOG - UES SAFE TRAVELS, ORBITAL RELAY 4 //</style>\r\n\r\n"
            + "Day 1. Routine crust scan of the landing zone. Readings stable. One anomaly at 11 kilometers depth: a heat source "
            + "where there should be cold rock. Flagged as instrument drift.\r\n\r\n"
            + "Day 3. The anomaly has moved. Four kilometers north and two kilometers up. Instrument drift does not move.\r\n\r\n"
            + "Day 4. Pulse detected. Regular, roughly forty seconds apart. Thermal output rises with every one. "
            + "Command asks if it is volcanic. I told them volcanoes do not have a heartbeat.\r\n\r\n"
            + "Day 6. Ground teams report tremors along the coast and every native creature in the region moving inland at once. "
            + "Nothing is chasing them. They are getting out of the way.\r\n\r\n"
            + "Day 7. It surfaced at 03:12 ship time. Relay cameras caught the sea boiling and the cliffs coming apart, "
            + "then a column of blue light straight up through the cloud layer. The light reached orbit. Relay 3 went dark.\r\n\r\n"
            + "Day 8. It is walking toward the largest concentration of hostile life on the planet. Our survivors are in its path. "
            + "Recommend we stop calling it a hazard.\r\n\r\n"
            + "We do not know what it wants. But I have watched the thermal readout for a week now, and every time something down there "
            + "gets bigger, so does it.\r\n\r\n"
            + "<style=cMono>// END LOG //</style>",
        ["OUTRO"] = "..and so it left, the light beneath its shell fading to embers.",
        ["FAILURE"] = "..and so it vanished, leaving one last tremor in the stone.",
        ["PASSIVE_NAME"] = "Reactor Heat",
        ["PASSIVE_DESC"] = "Claws, bites, tail strikes and utility hits build <style=cIsUtility>Reactor Heat</style>. Heat never decays. Hold your Special to spend it all. At <style=cIsUtility>100% Heat</style>, your Special gains a new effect.",
        ["CLAW_NAME"] = "Rending Claws",
        ["CLAW_DESC"] = "Slash twice for <style=cIsDamage>230% damage</style> per hit. Finish with a lunging bite for <style=cIsDamage>440% damage</style> and extra Heat. Aim up to bite low-flying enemies.",
        ["TAIL_NAME"] = "Tail Sweep",
        ["TAIL_DESC"] = "Spin and whip nearby enemies away for <style=cIsDamage>425% damage</style>. Each enemy hit builds Heat, up to <style=cIsUtility>5 enemies</style>.",
        ["STOMP_NAME"] = "Seismic Stomp",
        ["STOMP_DESC"] = "Stomp forward for <style=cIsDamage>560% damage</style>, <style=cIsUtility>stunning</style> enemies around and above you for 1s. Use in midair to dive straight down.",
        ["BEAM_NAME"] = "Atomic Breath",
        ["BEAM_DESC"] = QuickShotText
            + $"<style=cIsUtility>Hold:</style> Spend Heat to channel a piercing beam for <style=cIsDamage>{AtomicBreath.DamagePerTick * 100f:0}–{AtomicBreath.MaxDamagePerTick * 100f:0}% damage per hit</style>. More Heat extends the beam from 1.2s to 3.8s. Move at {AtomicBreath.AimedMoveFraction * 100f:0}% speed.\r\n"
            + $"<style=cIsUtility>100% Heat:</style> Fire skyward for <style=cIsDamage>{AtomicBreath.SkywardDamage * 100f:0}% damage per pulse</style> within {AtomicBreath.SkywardRadius:0}m of you. Aim at least 20° up when you start charging to keep the aimed beam.",
        ["BLAST_NAME"] = "Atomic Blast",
        ["BLAST_DESC"] = QuickShotText
            + $"<style=cIsUtility>Hold:</style> Brace for {AtomicBlast.CastTime:0.0}s and spend Heat to detonate your target for <style=cIsDamage>{AtomicBlast.MinimumDamage * 100f:0}–{AtomicBlast.PartialHeatCeiling * 100f:0}% damage</style>. You are invulnerable while firing.\r\n"
            + $"<style=cIsUtility>100% Heat:</style> Deal <style=cIsDamage>{AtomicBlast.FullHeatDamage * 100f:0}% damage</style> within {AtomicBlast.FullHeatRadius:0}m of impact and knock enemies back with a shockwave. Invulnerability starts {AtomicBlast.FullHeatGuardLead:0.0}s before firing.",
        ["KICK_NAME"] = "Flying Dropkick",
        ["KICK_DESC"] = "Launch feet-first in your movement direction. Rebound off an enemy or slam into the ground, dealing <style=cIsDamage>640% damage</style> and <style=cIsUtility>stunning</style> nearby enemies for 1s."
    };

    public string identifier => RiftmawPlugin.Guid;

    internal static void ApplyLanguage()
    {
        var language = Language.currentLanguage;
        if (language == null)
            return;
        foreach (var entry in Text)
            language.SetStringByToken(Prefix + entry.Key, entry.Value);
        Shin.ShinContent.ApplyLanguage();
    }

    public IEnumerator LoadStaticContentAsync(LoadStaticContentAsyncArgs args)
    {
        var sourceRequest = UnityEngine.AddressableAssets.Addressables.LoadAssetAsync<GameObject>("RoR2/Base/Commando/CommandoBody.prefab");
        yield return sourceRequest;
        GameObject source = sourceRequest.Result;
        if (!source)
            throw new InvalidOperationException("Riftmaw could not load its movement rig.");

        var footDust = UnityEngine.AddressableAssets.Addressables.LoadAssetAsync<GameObject>(
            "RoR2/Base/Common/VFX/Footstep/GenericLargeFootstepDust.prefab");
        var slamDust = UnityEngine.AddressableAssets.Addressables.LoadAssetAsync<GameObject>(
            "RoR2/Base/Common/VFX/Footstep/GenericHugeFootstepDust.prefab");
        yield return footDust;
        yield return slamDust;
        RiftmawArt.FootDust = footDust.Result;
        RiftmawArt.SlamDust = slamDust.Result;
        // Hit flashes borrowed from the game's own melee survivors. Missing ones are simply skipped.
        var slashFlash = UnityEngine.AddressableAssets.Addressables.LoadAssetAsync<GameObject>(
            "RoR2/Base/Common/VFX/OmniImpactVFXSlash.prefab");
        var heavyFlash = UnityEngine.AddressableAssets.Addressables.LoadAssetAsync<GameObject>(
            "RoR2/Base/Common/VFX/OmniImpactVFXLarge.prefab");
        var kickBlast = UnityEngine.AddressableAssets.Addressables.LoadAssetAsync<GameObject>(
            "RoR2/Base/Loader/LoaderGroundSlam.prefab");
        yield return slashFlash;
        yield return heavyFlash;
        yield return kickBlast;
        RiftmawArt.SlashFlash = slashFlash.Result;
        RiftmawArt.HeavyFlash = heavyFlash.Result;
        RiftmawArt.KickBlast = kickBlast.Result;
        UnityEngine.Debug.Log($"Riftmaw effects: slash={(bool)RiftmawArt.SlashFlash} heavy={(bool)RiftmawArt.HeavyFlash} kick={(bool)RiftmawArt.KickBlast}");

        var prefab = source.InstantiateClone("RiftmawBody");
        var body = prefab.GetComponent<CharacterBody>();
        body.baseNameToken = Prefix + "NAME";
        body.subtitleNameToken = Prefix + "SUBTITLE";
        body.baseMaxHealth = 240f;
        body.levelMaxHealth = 48f;
        body.baseArmor = 15f;
        body.baseMoveSpeed = BaseMoveSpeed;
        body.baseAcceleration = 50f;
        body.sprintingSpeedMultiplier = 1.58f;
        body.baseDamage = 15f;
        body.levelDamage = 3f;
        body.portraitIcon = RiftmawArt.Icon("Portrait").texture;

        var motor = prefab.GetComponent<CharacterMotor>();
        motor.mass *= 1.80f;
        prefab.GetComponent<CharacterDirection>().turnSpeed *= 0.85f;
        var groundMotor = prefab.GetComponent<KinematicCharacterMotor>();
        var capsule = prefab.GetComponent<CapsuleCollider>();
        float expandedHeight = capsule.height * 1.18f * SizeIncrease;
        float expandedCenter = capsule.center.y + (expandedHeight - capsule.height) * 0.5f;
        groundMotor.SetCapsuleDimensions(capsule.radius * 1.19f, expandedHeight, expandedCenter);
        body.aimOriginTransform.localPosition += Vector3.up * 0.36f;

        var cameraTarget = prefab.GetComponent<CameraTargetParams>();
        cameraTarget.cameraParams = Object.Instantiate(cameraTarget.cameraParams);
        var cameraData = cameraTarget.cameraParams.data;
        cameraData.idealLocalCameraPos = new Vector3(1.04f, 0.84f, -11.40f);
        cameraData.pivotVerticalOffset = 2.18f;
        cameraTarget.cameraParams.data = cameraData;

        var model = prefab.GetComponent<ModelLocator>().modelTransform;
        model.localScale *= 1.18f * SizeIncrease;
        var oldSkin = model.GetComponent<ModelSkinController>();
        if (oldSkin)
            Object.DestroyImmediate(oldSkin);
        foreach (var renderer in model.GetComponentsInChildren<Renderer>(true))
            Object.DestroyImmediate(renderer);

        var reactor = prefab.AddComponent<Reactor>();
        var rig = RiftmawArt.Create(model);
        rig.Body = body;
        reactor.Rig = rig;
        RiftmawItemDisplays.Apply(model, rig);

        var display = RiftmawArt.CreateDisplay();
        var skinIcons = new[] { RiftmawArt.Icon("Skin0"), RiftmawArt.Icon("Skin1"), RiftmawArt.Icon("Skin2") };
        yield return RegisterSkins(model.gameObject, rig, skinIcons);
        yield return RegisterSkins(display, display.GetComponentInChildren<RiftmawRig>(true), skinIcons);

        var survivor = ScriptableObject.CreateInstance<SurvivorDef>();
        ((ScriptableObject)survivor).name = "Riftmaw";
        survivor.cachedName = "Godzilla";
        survivor.bodyPrefab = prefab;
        survivor.displayPrefab = display;
        survivor.displayNameToken = Prefix + "NAME";
        survivor.descriptionToken = Prefix + "DESCRIPTION";
        survivor.outroFlavorToken = Prefix + "OUTRO";
        survivor.mainEndingEscapeFailureFlavorToken = Prefix + "FAILURE";
        survivor.primaryColor = new Color(0.36f, 0.78f, 0.96f);
        survivor.desiredSortPosition = 90f;

        var skills = prefab.GetComponent<SkillLocator>();
        skills.passiveSkill = new SkillLocator.PassiveSkill
        {
            enabled = true,
            skillNameToken = Prefix + "PASSIVE_NAME",
            skillDescriptionToken = Prefix + "PASSIVE_DESC",
            icon = RiftmawArt.Icon("Passive")
        };
        Equip<RendingClaws>(skills.primary, "CLAW", 0f);
        Equip<TailSweep>(skills.secondary, "TAIL", 5f);
        var utility = Equip<SeismicStomp>(skills.utility, "STOMP", 8f);
        Equip<FlyingDropkick>(skills.utility, "KICK", 9f, utility);
        var special = Equip<AtomicBreathInput>(skills.special, "BEAM", AtomicBreath.RegularCooldown);
        Equip<AtomicBlastInput>(skills.special, "BLAST", AtomicBlast.Cooldown, special);

        pack.bodyPrefabs.Add(new[] { prefab });
        pack.survivorDefs.Add(new[] { survivor });
        pack.entityStateTypes.Add(new[] { typeof(RendingClaws), typeof(TailSweep), typeof(SeismicStomp), typeof(AtomicBreathInput), typeof(AtomicBreath),
            typeof(FlyingDropkick), typeof(AtomicBlastInput), typeof(AtomicBlast) });
        GodzillaVoice.Prepare();
        yield return Shin.ShinContent.Load(pack, source);
        ApplyLanguage();
        args.ReportProgress(1f);
    }

    private static Material PaleLobbyMaterial(Material source)
    {
        var material = new Material(source) { name = source.name + " (lobby)" };
        Color shade = new Color(PaleLobbyShade, PaleLobbyShade, PaleLobbyShade, 1f);
        material.color = source.color * shade;
        if (material.HasProperty("_EmColor"))
            material.SetColor("_EmColor", source.GetColor("_EmColor") * shade);
        return material;
    }

    private const float PaleLobbyShade = 0.62f;

    private static IEnumerator RegisterSkins(GameObject model, RiftmawRig rig, Sprite[] icons)
    {
        var controller = model.AddComponent<ModelSkinController>();
        var characterModel = model.GetComponent<CharacterModel>();
        var renderers = rig.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        controller.skins = new SkinDef[icons.Length];
        for (int i = 0; i < controller.skins.Length; i++)
        {
            var style = (GodzillaSkin)i;
            var skin = ScriptableObject.CreateInstance<SkinDef>();
            (skin.name, skin.nameToken) = style switch
            {
                GodzillaSkin.Evolved => ("Godzilla2024Evolved", Prefix + "SKIN_2024"),
                GodzillaSkin.KingOfTheMonsters => ("Godzilla2019", Prefix + "SKIN_2019"),
                _ => ("RiftmawBasaltback", Prefix + "SKIN")
            };
            skin.icon = icons[i];
            skin.rootObject = model;
            skin.skinDefParams = ScriptableObject.CreateInstance<SkinDefParams>();
            skin.skinDefParams.rendererInfos = renderers.Select(renderer =>
            {
                var material = RiftmawModel.SkinMaterial(renderer.sharedMaterial, style);
                if (!rig.Body && (renderer == rig.HideRenderer || renderer == rig.FaceRenderer))
                    material = RiftmawArt.PreviewMaterial(material);
                // The 2014 hide is the palest of the three and glares in the dim character select room.
                if (!rig.Body && style == GodzillaSkin.Original)
                    material = PaleLobbyMaterial(material);
                return new CharacterModel.RendererInfo
                {
                    renderer = renderer,
                    defaultMaterial = material,
                    defaultShadowCastingMode = renderer.shadowCastingMode
                };
            }).ToArray();
            skin.skinDefParams.meshReplacements = RiftmawModel.SkinMeshes(rig, style);
            skin.skinDefParams.gameObjectActivations = new[]
            {
                new SkinDefParams.GameObjectActivation { gameObject = rig.gameObject, shouldActivate = true }
            };
            if (style == GodzillaSkin.Original)
                characterModel.baseRendererInfos = skin.skinDefParams.rendererInfos;
            yield return skin.BakeAsync();
            controller.skins[i] = skin;
        }
    }

    private sealed class AtomicBreathSkillDef : SkillDef
    {
        public override float GetRechargeRate(GenericSkill skill) =>
            skill.stateMachine && skill.stateMachine.state is AtomicBreath ? 0f : base.GetRechargeRate(skill);
    }

    private SkillFamily Equip<T>(GenericSkill slot, string key, float cooldown, SkillFamily family = null) where T : EntityState
    {
        bool tapOrHold = typeof(T) == typeof(AtomicBreathInput) || typeof(T) == typeof(AtomicBlastInput);
        SkillDef definition = tapOrHold
            ? ScriptableObject.CreateInstance<AtomicBreathSkillDef>()
            : ScriptableObject.CreateInstance<SkillDef>();
        string skillName = typeof(T) == typeof(AtomicBreathInput) ? nameof(AtomicBreath)
            : typeof(T) == typeof(AtomicBlastInput) ? nameof(AtomicBlast) : typeof(T).Name;
        string assetName = $"Riftmaw{skillName}";
        ((ScriptableObject)definition).name = assetName;
        definition.skillName = skillName;
        definition.skillNameToken = Prefix + key + "_NAME";
        definition.skillDescriptionToken = Prefix + key + "_DESC";
        definition.icon = RiftmawArt.Icon(key);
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

        var variant = new SkillFamily.Variant
        {
            skillDef = definition,
            viewableNode = new ViewablesCatalog.Node(definition.skillNameToken, false)
        };
        if (!family)
        {
            family = ScriptableObject.CreateInstance<SkillFamily>();
            ((ScriptableObject)family).name = assetName + "Family";
            family.variants = new[] { variant };
            SkillFamilyField.SetValue(slot, family);
            pack.skillFamilies.Add(new[] { family });
        }
        else
            family.variants = family.variants.Append(variant).ToArray();
        pack.skillDefs.Add(new[] { definition });
        return family;
    }

    public IEnumerator GenerateContentPackAsync(GetContentPackAsyncArgs args)
    {
        ContentPack.Copy(pack, args.output);
        args.ReportProgress(1f);
        yield break;
    }

    public IEnumerator FinalizeAsync(FinalizeAsyncArgs args)
    {
        args.ReportProgress(1f);
        yield break;
    }
}
