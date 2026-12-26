using System;
using System.Collections.Generic;
using RoR2;
using UnityEngine;

namespace Riftmaw;

// Decides whom one blast may hit. The game checks cover with a single ray per enemy, so a bump in the ground could shield
// anything as low as a beetle from a tail or a stomp. Here an enemy is only behind cover when every part of it is.
internal sealed class BlastReach
{
    private readonly HealthComponent self;
    private readonly Vector3 center;
    private readonly Func<HealthComponent, bool> rule;
    // The game asks once for every hurt box, but the answer is for the whole enemy.
    private readonly Dictionary<HealthComponent, bool> answers = new();

    internal BlastReach(HealthComponent self, Vector3 center, Func<HealthComponent, bool> rule)
    {
        this.self = self;
        this.center = center;
        this.rule = rule;
    }

    internal bool Allows(BlastAttack.BlastAttackFilterStruct target)
    {
        var victim = target.healthComponent;
        if (!victim || victim == self || !victim.body) return false;
        if (!answers.TryGetValue(victim, out bool allowed))
            answers[victim] = allowed = (rule == null || rule(victim)) && Exposed(victim.body);
        return allowed;
    }

    private bool Exposed(CharacterBody body)
    {
        if (Sees(body.corePosition)) return true;
        var group = body.hurtBoxGroup;
        if (!group || group.hurtBoxes == null) return false;
        foreach (var box in group.hurtBoxes)
        {
            if (!box || !box.collider) continue;
            var bounds = box.collider.bounds;
            if (Sees(box.collider.ClosestPoint(center)) || Sees(new Vector3(bounds.center.x, bounds.max.y, bounds.center.z))) return true;
        }
        return false;
    }

    // Asks what the line hit even though it is not used: without that, some terrain (Abandoned Aqueduct) reports hits on nothing.
    private bool Sees(Vector3 point) => !Physics.Linecast(center, point, out _, LayerIndex.world.mask, QueryTriggerInteraction.Ignore);
}
