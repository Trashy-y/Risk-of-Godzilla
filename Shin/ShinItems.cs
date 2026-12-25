using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using RoR2;
using UnityEngine;

namespace Riftmaw.Shin;

// Where every item sits on each of his bodies. Items.tsv holds one line per piece:
//   form, item, which of Commando's display models for that item, bone, position, angles, scale
// Positions are in the model's own metres from the bone, and at rest every bone's axes match the body's.
internal static class ShinItems
{
    private struct Piece
    {
        internal int Model;
        internal string Bone;
        internal Vector3 Position, Angles, Scale;
    }

    private static ItemDisplayRuleSet source;
    private static readonly Dictionary<int, ItemDisplayRuleSet> Sets = new();

    internal static ItemDisplayRuleSet For(int form, ItemDisplayRuleSet commando)
    {
        source = commando;
        var set = Sets[form] = ScriptableObject.CreateInstance<ItemDisplayRuleSet>();
        set.name = $"idrsShin{form}";
        using var stream = typeof(ShinItems).Assembly.GetManifestResourceStream("Riftmaw.Shin.Items.tsv");
        using var reader = new StreamReader(stream);
        Fill(form, reader);
        return set;
    }

    internal static void Fill(int form, TextReader table)
    {
        var pieces = new Dictionary<string, List<Piece>>();
        for (string line = table.ReadLine(); line != null; line = table.ReadLine())
        {
            var cell = line.Split('\t');
            if (cell.Length < 7 || cell[0] != form.ToString(CultureInfo.InvariantCulture)) continue;
            if (!pieces.TryGetValue(cell[1], out var list)) pieces[cell[1]] = list = new List<Piece>();
            list.Add(new Piece { Model = int.Parse(cell[2], CultureInfo.InvariantCulture), Bone = cell[3], Position = Point(cell[4]), Angles = Point(cell[5]), Scale = Point(cell[6]) });
        }

        var groups = new List<ItemDisplayRuleSet.KeyAssetRuleGroup>();
        foreach (var group in source.keyAssetRuleGroups)
        {
            if (!group.keyAsset || group.displayRuleGroup.rules == null || !pieces.TryGetValue(group.keyAsset.name, out var list)) continue;
            // The other kind of rule hides one of Commando's limbs.
            var models = Array.FindAll(group.displayRuleGroup.rules, rule => rule.ruleType == ItemDisplayRuleType.ParentedPrefab);
            var rules = new List<ItemDisplayRule>();
            foreach (var piece in list)
            {
                if (piece.Model >= models.Length) continue;
                var rule = models[piece.Model];
                rule.childName = piece.Bone;
                rule.localPos = piece.Position;
                rule.localAngles = piece.Angles;
                rule.localScale = piece.Scale;
                rules.Add(rule);
            }
            var copy = group;
            copy.displayRuleGroup = new DisplayRuleGroup { rules = rules.ToArray() };
            groups.Add(copy);
        }
        Sets[form].keyAssetRuleGroups = groups.ToArray();
    }

    private static Vector3 Point(string text)
    {
        var part = text.Split(',');
        float Number(int i) => float.Parse(part[i], CultureInfo.InvariantCulture);
        return part.Length == 1 ? Vector3.one * Number(0) : new Vector3(Number(0), Number(1), Number(2));
    }
}
