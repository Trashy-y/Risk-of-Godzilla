using System.Collections.Generic;
using RoR2;
using UnityEngine;

namespace Riftmaw;

// Godzilla's body is cloned from Commando, whose item display rules and attach points belong to Commando's
// hidden skeleton. This moves every attach point onto Godzilla's own bones and carries each of Commando's
// item placements across: an item keeps its place relative to the matching body part, stretched to
// Godzilla's proportions, and then follows his animation.
internal static class RiftmawItemDisplays
{
    // An attach point on Godzilla: the bone it follows, how far Commando's offsets from the matching bone
    // stretch, how much items there grow, and a shift (in the rig's space) from Godzilla's bone to where
    // the matching Commando bone would sit on his body.
    internal struct Part
    {
        internal System.Func<RiftmawRig, Transform> Bone;
        // The far end of the body part; items slide along the line toward it, then out to the hide.
        internal System.Func<RiftmawRig, Vector3> End;
        internal float Stretch, Grow, Surface;
        internal Vector3 Shift;

        internal Part(System.Func<RiftmawRig, Transform> bone, System.Func<RiftmawRig, Vector3> end = null, float stretch = 1.2f,
            float grow = 1.8f, float surface = 1f, Vector3 shift = default)
        {
            Bone = bone;
            End = end;
            Stretch = stretch;
            Grow = grow;
            Surface = surface;
            Shift = shift;
        }
    }

    internal static readonly Dictionary<string, Part> Parts = new()
    {
        ["Head"] = new(rig => rig.Head, null, 0.8f, 1.15f, 0f, new Vector3(0f, -0.07f, 0.2f)),
        ["HeadCenter"] = new(rig => rig.Head, null, 0.8f, 1.15f, 0f, new Vector3(0f, 0.11f, 0.2f)),
        ["Chest"] = new(rig => rig.Chest, rig => rig.Head.position),
        ["Stomach"] = new(rig => rig.Torso, rig => rig.Chest.position),
        ["Pelvis"] = new(rig => rig.Torso, rig => rig.Chest.position),
        ["UpperArmL"] = new(rig => rig.LeftArm, rig => rig.LeftElbow.position),
        ["UpperArmR"] = new(rig => rig.RightArm, rig => rig.RightElbow.position),
        ["LowerArmL"] = new(rig => rig.LeftElbow, rig => Hand(rig, rig.LeftElbow)),
        ["LowerArmR"] = new(rig => rig.RightElbow, rig => Hand(rig, rig.RightElbow)),
        ["HandL"] = new(rig => rig.LeftElbow, rig => Hand(rig, rig.LeftElbow), shift: new Vector3(0f, -0.22f, 0.05f)),
        ["HandR"] = new(rig => rig.RightElbow, rig => Hand(rig, rig.RightElbow), shift: new Vector3(0f, -0.22f, 0.05f)),
        ["ThighL"] = new(rig => rig.LeftHip, rig => rig.LeftKnee.position, grow: 1.5f),
        ["ThighR"] = new(rig => rig.RightHip, rig => rig.RightKnee.position, grow: 1.5f),
        ["CalfL"] = new(rig => rig.LeftKnee, rig => rig.LeftAnkle.position, grow: 1.5f),
        ["CalfR"] = new(rig => rig.RightKnee, rig => rig.RightAnkle.position, grow: 1.5f),
        ["FootL"] = new(rig => rig.LeftAnkle, grow: 1.5f),
        ["FootR"] = new(rig => rig.RightAnkle, grow: 1.5f),
    };

    // Commando attach points with no Godzilla counterpart of their own: his guns, muzzles, and jets.
    private static string PartFor(string child)
    {
        if (Parts.ContainsKey(child))
            return child;
        if (child.StartsWith("Gun") || child.StartsWith("Muzzle") || child.StartsWith("ReloadFX") || child.StartsWith("Finger"))
            return child.EndsWith("L") || child.EndsWith("Left") ? "HandL" : child.EndsWith("R") || child.EndsWith("Right") ? "HandR" : "Chest";
        return child is "Base" or "Root" ? "Pelvis" : "Chest";
    }

    // Godzilla's hands have no bones of their own: they end the forearm, below the elbow.
    private static Vector3 Hand(RiftmawRig rig, Transform elbow) => elbow.position + rig.transform.TransformVector(new Vector3(0f, -0.25f, 0.05f));

    // Attach points Commando doesn't have, for placements written for Godzilla alone.
    private static readonly Dictionary<string, System.Func<RiftmawRig, Transform>> Extra = new()
    {
        ["Jaw"] = rig => rig.Jaw,
        ["TailBase"] = rig => rig.Tail[0],
        ["TailMid"] = rig => rig.Tail[4],
        ["TailTip"] = rig => rig.Tail[rig.Tail.Length - 1],
    };

    // Hand-placed items, by item or equipment name, in the order of Commando's rules for that item. They replace
    // the carried-over placements where Godzilla's shape differs too much from Commando's, such as his long head.
    internal struct Placement
    {
        internal string Child;
        internal Vector3 Position, Angles, Scale;

        internal Placement(string child, Vector3 position, Vector3 angles, float scale) : this(child, position, angles, Vector3.one * scale)
        {
        }

        internal Placement(string child, Vector3 position, Vector3 angles, Vector3 scale)
        {
            Child = child;
            Position = position;
            Angles = angles;
            Scale = scale;
        }
    }

    internal static readonly Dictionary<string, Placement[]> Placements = new()
    {
        ["CritGlasses"] = new[] { new Placement("Head", new Vector3(0.07f, 0.19f, 0.42f), Vector3.zero, 0.4f) },
        // Commando wears the bear on his back, where Godzilla's dorsal plates bury it; it rides on his chest instead.
        ["Bear"] = new[] { new Placement("Chest", new Vector3(-0.22f, 0.12f, 0.37f), Vector3.zero, 0.45f) },
        ["BearVoid"] = new[] { new Placement("Chest", new Vector3(-0.22f, 0.12f, 0.37f), Vector3.zero, 0.45f) },
        ["Syringe"] = new[] { new Placement("ThighR", new Vector3(0.12f, -0.12f, 0.077f), new Vector3(271f, 144f, 95f), 0.19f) },
        ["Tooth"] = new[]
        {
            new Placement("Chest", new Vector3(0f, 0.49f, 0.18f), new Vector3(320f, 180f, 0f), new Vector3(1.25f, 0.17f, 1.25f)),
            new Placement("Chest", new Vector3(0f, 0.34f, 0.5f), new Vector3(310f, 0f, 0f), 2.5f),
            new Placement("Chest", new Vector3(0.13f, 0.38f, 0.47f), new Vector3(310f, 0f, 37f), 2.5f),
            new Placement("Chest", new Vector3(-0.13f, 0.38f, 0.47f), new Vector3(310f, 0f, 331f), 2.5f),
            new Placement("Chest", new Vector3(-0.27f, 0.45f, 0.25f), new Vector3(49f, 182f, 31f), 2.5f),
            new Placement("Chest", new Vector3(0.27f, 0.45f, 0.25f), new Vector3(56f, 199f, 339f), 2.5f),
        },
    };

    // A Commando placement in world space at the moment the body prefab was built, with the bone it hung from.
    internal struct Source
    {
        internal int Group;
        internal ItemDisplayRule Rule;
        internal string Child;
        internal Vector3 BonePosition, Position, Scale;
        internal Quaternion Rotation;
    }

    private static readonly System.Reflection.FieldInfo PairsField = typeof(ChildLocator).GetField("transformPairs",
        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
    private static ChildLocator.NameTransformPair[] Pairs(ChildLocator locator) => (ChildLocator.NameTransformPair[])PairsField.GetValue(locator);

    internal static readonly List<Source> Sources = new();
    private static ItemDisplayRuleSet.KeyAssetRuleGroup[] sourceGroups;
    internal static ItemDisplayRuleSet RuleSet;
    internal static RiftmawRig RestRig;

    internal static void Apply(Transform model, RiftmawRig rig)
    {
        var characterModel = model.GetComponent<CharacterModel>();
        var locator = model.GetComponent<ChildLocator>();
        var source = characterModel.itemDisplayRuleSet;
        if (!locator || !source)
        {
            Debug.LogWarning("Riftmaw: no Commando item displays to carry over.");
            return;
        }

        var commando = new Dictionary<string, Transform>();
        foreach (var pair in Pairs(locator))
            if (pair.transform && !commando.ContainsKey(pair.name))
                commando[pair.name] = pair.transform;

        sourceGroups = source.keyAssetRuleGroups;
        Sources.Clear();
        for (int g = 0; g < sourceGroups.Length; g++)
        {
            var rules = sourceGroups[g].displayRuleGroup.rules;
            if (rules == null)
                continue;
            foreach (var rule in rules)
            {
                if (rule.ruleType != ItemDisplayRuleType.ParentedPrefab || !commando.TryGetValue(rule.childName ?? "", out var from))
                    continue;
                Sources.Add(new Source
                {
                    Group = g,
                    Rule = rule,
                    Child = PartFor(rule.childName),
                    BonePosition = from.position,
                    Position = from.TransformPoint(rule.localPos),
                    Rotation = from.rotation * Quaternion.Euler(rule.localAngles),
                    Scale = Vector3.Scale(from.lossyScale, rule.localScale)
                });
            }
        }

        var pairs = new List<ChildLocator.NameTransformPair>();
        foreach (var pair in Pairs(locator))
        {
            var target = Parts.TryGetValue(pair.name, out var part) ? part.Bone(rig) : pair.transform;
            pairs.Add(new ChildLocator.NameTransformPair { name = pair.name, transform = target });
        }
        foreach (var extra in Extra)
            if (!commando.ContainsKey(extra.Key))
                pairs.Add(new ChildLocator.NameTransformPair { name = extra.Key, transform = extra.Value(rig) });
        PairsField.SetValue(locator, pairs.ToArray());

        RestRig = rig;
        RuleSet = ScriptableObject.CreateInstance<ItemDisplayRuleSet>();
        RuleSet.name = "idrsGodzilla";
        Build();
        characterModel.itemDisplayRuleSet = RuleSet;
        Debug.Log($"Riftmaw: carried {RuleSet.keyAssetRuleGroups.Length} item displays onto Godzilla's bones.");
    }

    private static Vector3[] skinPoints;

    // How far the hide is from a point inside the body in a direction: the hide is a closed shell, so the
    // nearest of its vertices along a thin ray is where that ray leaves the body.
    private static float SkinDistance(Vector3 from, Vector3 direction)
    {
        if (skinPoints == null)
        {
            var renderer = RestRig.HideRenderer;
            var vertices = renderer.sharedMesh.vertices;
            var root = renderer.rootBone ? renderer.rootBone : renderer.transform;
            skinPoints = new Vector3[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
                skinPoints[i] = root.TransformPoint(vertices[i]);
        }
        float reach = float.MaxValue;
        float radius = 0.03f * RestRig.transform.lossyScale.y;
        foreach (var point in skinPoints)
        {
            Vector3 toPoint = point - from;
            float along = Vector3.Dot(toPoint, direction);
            if (along > 0f && along < reach && (toPoint - direction * along).sqrMagnitude < radius * radius)
                reach = along;
        }
        return reach == float.MaxValue ? 0f : reach;
    }

    // Places every carried-over item on the rest pose of the body prefab's rig.
    internal static void Build()
    {
        var rules = new List<ItemDisplayRule>[sourceGroups.Length];
        foreach (var source in Sources)
            (rules[source.Group] ??= new List<ItemDisplayRule>()).Add(Move(source, RestRig));
        for (int g = 0; g < rules.Length; g++)
        {
            var key = sourceGroups[g].keyAsset;
            if (rules[g] == null || !key || !Placements.TryGetValue(key.name, out var placements))
                continue;
            for (int i = 0; i < placements.Length && i < rules[g].Count; i++)
            {
                var rule = rules[g][i];
                rule.childName = placements[i].Child;
                rule.localPos = placements[i].Position;
                rule.localAngles = placements[i].Angles;
                rule.localScale = placements[i].Scale;
                rules[g][i] = rule;
            }
        }
        var groups = new List<ItemDisplayRuleSet.KeyAssetRuleGroup>();
        for (int g = 0; g < rules.Length; g++)
        {
            if (rules[g] == null)
                continue;
            var copy = sourceGroups[g];
            copy.displayRuleGroup = new DisplayRuleGroup { rules = rules[g].ToArray() };
            groups.Add(copy);
        }
        RuleSet.keyAssetRuleGroups = groups.ToArray();
    }

    private static ItemDisplayRule Move(Source source, RiftmawRig rig)
    {
        var part = Parts[source.Child];
        var rule = source.Rule;
        rule.childName = source.Child;
        Transform to = part.Bone(rig);
        Vector3 anchor = to.position + rig.transform.TransformVector(part.Shift);
        Vector3 offset = (source.Position - source.BonePosition) * part.Stretch;
        // Godzilla is far bulkier than Commando, so each item slides along the body part as far as it did on
        // Commando, then sits on his hide in the direction it stood out from Commando's bone.
        Vector3 axis = part.End != null ? (part.End(rig) - to.position).normalized : rig.transform.up;
        Vector3 slide = Vector3.Project(offset, axis);
        // An item that hangs straight off the end of the part (a hat, a ring on a fingertip) keeps its own direction.
        if (part.Surface > 0f && (offset - slide).magnitude > 0.25f * offset.magnitude)
        {
            anchor += slide;
            offset -= slide;
        }
        if (part.Surface > 0f && offset.sqrMagnitude > 1e-6f)
        {
            Vector3 direction = offset.normalized;
            float skin = SkinDistance(anchor, direction) * part.Surface;
            if (skin > 0f)
                offset = direction * skin;
        }
        Vector3 placed = anchor + offset;

        rule.localPos = to.InverseTransformPoint(placed);
        rule.localAngles = (Quaternion.Inverse(to.rotation) * source.Rotation).eulerAngles;
        Vector3 boneScale = to.lossyScale;
        rule.localScale = new Vector3(source.Scale.x / boneScale.x, source.Scale.y / boneScale.y, source.Scale.z / boneScale.z) * part.Grow;
        return rule;
    }
}
