using RoR2;
using UnityEngine;

namespace Riftmaw.Shin;

// Keeps his feet where he puts them. The clips say when a foot is down; from that moment it is pinned to the spot of ground it
// landed on, and the leg bends to reach it, whatever the body does above: turning, slowing down, crossing a slope.
internal sealed class ShinLegs
{
    private sealed class Leg
    {
        internal Transform Thigh, Shin, Foot, Toe;
        internal float Floor;
        internal bool Down;
        internal Vector3 Spot, Offset;
        // A catch-up step, for when he has turned or been pushed too far over a standing foot.
        internal float Stepping = -1f;
        internal Vector3 From;
        internal float Ground;
        internal Vector3 Goal;
    }

    // In metres on his unscaled model.
    private const float Touching = 0.035f, Loose = 0.34f, Limit = 0.55f, StepTime = 0.34f, Slope = 0.9f;
    private readonly Transform root, body;
    private readonly Leg[] legs = new Leg[2];
    private float weight, sunk;

    internal ShinLegs(Transform root, Transform[] bones, ShinModel model)
    {
        this.root = root;
        body = System.Array.Find(bones, b => b.name is "root" or "bip_root") ?? bones[0];
        for (int i = 0; i < 2; i++)
        {
            string side = i == 0 ? ".L" : ".R";
            var leg = legs[i] = new Leg { Thigh = Find("thigh"), Shin = Find("shin"), Foot = Find("foot"), Toe = Find("toe") };
            leg.Floor = model.Heads[System.Array.IndexOf(bones, leg.Toe)].y;

            Transform Find(string part) => System.Array.Find(bones, b => b.name == part + side || b.name == "bip_" + part + side);
        }
    }

    // heading: how far his travel points away from where he faces, in degrees; the steps are swung round to follow it.
    // stepping: the walk moves his feet by itself, so a foot left behind does not need a catch-up step.
    internal void Update(float dt, bool hold, float heading, bool stepping)
    {
        weight = Mathf.MoveTowards(weight, hold ? 1f : 0f, dt * (hold ? 6f : 9f));
        if (weight <= 0f)
        {
            foreach (var leg in legs)
            {
                leg.Down = false;
                leg.Stepping = -1f;
                leg.Offset = Vector3.zero;
            }
            sunk = 0f;
            return;
        }
        float scale = root.lossyScale.y;
        Vector3 up = root.up;
        Quaternion swing = Quaternion.AngleAxis(heading, up);
        Vector3 middle = (legs[0].Thigh.position + legs[1].Thigh.position) * 0.5f;
        for (int i = 0; i < 2; i++)
        {
            var leg = legs[i];
            Vector3 toe = leg.Toe.position;
            if (Mathf.Abs(heading) > 1f)
            {
                // Only the fore-and-aft reach of the step turns with him; his stance keeps its width.
                float ahead = Vector3.Dot(toe - middle, root.forward);
                toe += swing * root.forward * ahead - root.forward * ahead;
            }
            float height = root.InverseTransformPoint(toe).y - leg.Floor;
            float ground = 0f;
            if (Physics.Raycast(toe + up * (1.3f * scale), -up, out var hit, 2.8f * scale, LayerIndex.world.mask, QueryTriggerInteraction.Ignore))
                ground = Mathf.Clamp(root.InverseTransformPoint(hit.point).y, -Slope, Slope);
            // Quick enough to keep up with any hill he climbs, and still a step rather than a snap at a ledge.
            leg.Ground = Mathf.MoveTowards(leg.Ground, ground, dt * 8f);
            Vector3 wish = toe + up * (leg.Ground * scale);

            bool down = height < Touching;
            if (down && !leg.Down) leg.Spot = wish + Flat(leg.Offset);
            leg.Down = down;
            if (down)
            {
                Vector3 behind = Flat(leg.Spot - wish);
                float far = behind.magnitude / scale;
                if (far > 3f) leg.Spot = wish;
                else if (leg.Stepping < 0f && !stepping && far > Loose && legs[1 - i].Stepping < 0f)
                {
                    leg.Stepping = 0f;
                    leg.From = leg.Spot;
                }
                else if (stepping && far > Limit) leg.Spot -= behind * (1f - Limit / far);
                if (leg.Stepping >= 0f)
                {
                    leg.Stepping += dt / StepTime;
                    float t = Mathf.Clamp01(leg.Stepping);
                    leg.Spot = Vector3.Lerp(leg.From, wish, Mathf.SmoothStep(0f, 1f, t));
                    leg.Offset = Flat(leg.Spot - wish) + up * (Mathf.Sin(t * Mathf.PI) * 0.22f * scale);
                    if (t >= 1f) leg.Stepping = -1f;
                }
                else leg.Offset = Flat(leg.Spot - wish);
            }
            else
            {
                leg.Stepping = -1f;
                leg.Offset *= Mathf.Exp(-dt * 11f);
            }
            leg.Goal = wish + leg.Offset;
        }
        // Across a slope his hips sink until the lower foot can reach the ground.
        sunk = Mathf.Lerp(sunk, Mathf.Clamp(Mathf.Min(legs[0].Ground, legs[1].Ground) * 0.8f, -0.65f, 0f), 1f - Mathf.Exp(-dt * 6f));
        body.position += up * (sunk * scale * weight);
        foreach (var leg in legs) Reach(leg, leg.Goal - leg.Toe.position);

        Vector3 Flat(Vector3 v) => Vector3.ProjectOnPlane(v, up);
    }

    // Bends hip and knee so the foot moves by the given amount; the foot itself keeps its angle.
    private void Reach(Leg leg, Vector3 shift)
    {
        shift *= weight;
        if (shift.sqrMagnitude < 1e-6f) return;
        Vector3 hip = leg.Thigh.position, knee = leg.Shin.position, ankle = leg.Foot.position, goal = ankle + shift;
        Quaternion sole = leg.Foot.rotation;
        float upper = Vector3.Distance(hip, knee), lower = Vector3.Distance(knee, ankle);
        Vector3 line = goal - hip;
        float length = Mathf.Clamp(line.magnitude, Mathf.Abs(upper - lower) * 1.05f + 0.01f, (upper + lower) * 0.998f);
        line.Normalize();
        goal = hip + line * length;
        Vector3 bend = Quaternion.FromToRotation(ankle - hip, line) * Vector3.ProjectOnPlane(knee - hip, ankle - hip);
        bend = Vector3.ProjectOnPlane(bend, line).normalized;
        float along = (upper * upper - lower * lower + length * length) / (2f * length);
        Vector3 bent = hip + line * along + bend * Mathf.Sqrt(Mathf.Max(0f, upper * upper - along * along));
        leg.Thigh.rotation = Quaternion.FromToRotation(knee - hip, bent - hip) * leg.Thigh.rotation;
        leg.Shin.rotation = Quaternion.FromToRotation(leg.Foot.position - bent, goal - bent) * leg.Shin.rotation;
        leg.Foot.rotation = sole;
    }
}
