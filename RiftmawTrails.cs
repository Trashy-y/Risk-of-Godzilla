using UnityEngine;
using UnityEngine.Rendering;

namespace Riftmaw;

// Motion streaks for the melee attacks: three raking lines off each hand's claws, a broad arc off the tail tip,
// and short streaks off the feet in a dropkick. Each is a TrailRenderer that only emits during the strike itself.
internal sealed class RiftmawTrails
{
    private static Material material;
    private readonly TrailRenderer[] leftClaws, rightClaws, tail, feet;

    internal RiftmawTrails(RiftmawRig rig)
    {
        material ??= RiftmawArt.Glow("Swing streak", RiftmawArt.BeamTexture());
        leftClaws = Claws(rig, rig.LeftElbow, 16);
        rightClaws = Claws(rig, rig.RightElbow, 17);
        Transform tip = rig.Tail[rig.Tail.Length - 1];
        Transform mid = rig.Tail[rig.Tail.Length / 2];
        tail = new[]
        {
            Trail(Point(tip, rig.TailTipOffset), 0.34f, 1.3f, new Color(0.86f, 0.93f, 1f, 0.6f)),
            Trail(Point(mid, Vector3.zero), 0.26f, 0.9f, new Color(0.8f, 0.88f, 1f, 0.32f))
        };
        feet = new[]
        {
            Trail(Point(rig.LeftAnkle, Vector3.zero), 0.3f, 0.85f, new Color(0.9f, 0.95f, 1f, 0.5f)),
            Trail(Point(rig.RightAnkle, Vector3.zero), 0.3f, 0.85f, new Color(0.9f, 0.95f, 1f, 0.5f))
        };
    }

    internal void Update(KaijuAction action, float phase, bool mirrored, float scale)
    {
        bool rake = action == KaijuAction.Claw && phase > 0.30f && phase < 0.66f;
        bool seize = action == KaijuAction.Bite && phase > 0.34f && phase < RendingClaws.BiteContact + 0.03f;
        Emit(leftClaws, (rake && !mirrored) || seize, scale);
        Emit(rightClaws, (rake && mirrored) || seize, scale);
        Emit(tail, action == KaijuAction.Tail && phase > TailSweep.SpinStart + 0.06f && phase < TailSweep.SpinEnd + 0.04f, scale);
        Emit(feet, action == KaijuAction.Dropkick && phase > FlyingDropkick.LaunchPose + 0.02f
            && phase < FlyingDropkick.ImpactPose - 0.01f, scale);
    }

    private static void Emit(TrailRenderer[] trails, bool on, float scale)
    {
        foreach (var trail in trails)
        {
            if (!trail)
                continue;
            if (on && !trail.emitting)
                trail.Clear();
            trail.emitting = on;
            trail.widthMultiplier = scale * trail.GetComponent<StreakWidth>().Width;
        }
    }

    // Three parallel streaks from the claw tips: the farthest skin vertex the forearm bone carries, spread a little
    // across the hand.
    private static TrailRenderer[] Claws(RiftmawRig rig, Transform elbow, int bone)
    {
        Vector3 tip = ForearmTip(rig.HideRenderer, bone, elbow);
        Vector3 across = Vector3.Cross(tip.normalized, Vector3.up);
        if (across.sqrMagnitude < 0.01f)
            across = Vector3.Cross(tip.normalized, Vector3.forward);
        across = across.normalized * tip.magnitude * 0.18f;
        var color = new Color(0.92f, 0.97f, 1f, 0.7f);
        return new[]
        {
            Trail(Point(elbow, tip - across), 0.26f, 0.3f, color),
            Trail(Point(elbow, tip * 1.03f), 0.26f, 0.36f, color),
            Trail(Point(elbow, tip + across), 0.26f, 0.3f, color)
        };
    }

    private static Vector3 ForearmTip(SkinnedMeshRenderer skin, int bone, Transform elbow)
    {
        Mesh mesh = skin ? skin.sharedMesh : null;
        if (!mesh || !mesh.isReadable)
            return Vector3.down * 0.4f;
        Vector3[] vertices = mesh.vertices;
        BoneWeight[] weights = mesh.boneWeights;
        Matrix4x4 bind = mesh.bindposes[bone];
        Vector3 best = Vector3.down * 0.4f;
        float far = 0f;
        for (int i = 0; i < vertices.Length && i < weights.Length; i++)
        {
            BoneWeight w = weights[i];
            if (!(w.boneIndex0 == bone && w.weight0 > 0.6f))
                continue;
            Vector3 local = bind.MultiplyPoint3x4(vertices[i]);
            if (local.sqrMagnitude > far)
            {
                far = local.sqrMagnitude;
                best = local;
            }
        }
        return best;
    }

    private static Transform Point(Transform parent, Vector3 local)
    {
        var node = new GameObject("Streak").transform;
        node.SetParent(parent, false);
        node.localPosition = local;
        return node;
    }

    private static TrailRenderer Trail(Transform node, float time, float width, Color color)
    {
        if (!material)
            return null;
        var trail = node.gameObject.AddComponent<TrailRenderer>();
        node.gameObject.AddComponent<StreakWidth>().Width = width;
        trail.sharedMaterial = material;
        trail.time = time;
        trail.minVertexDistance = 0.05f;
        trail.widthCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0.05f));
        trail.widthMultiplier = width;
        var fade = new Gradient();
        fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(color, 0.35f), new GradientColorKey(color, 1f) },
            new[] { new GradientAlphaKey(color.a, 0f), new GradientAlphaKey(color.a * 0.6f, 0.4f), new GradientAlphaKey(0f, 1f) });
        trail.colorGradient = fade;
        trail.numCapVertices = 2;
        trail.shadowCastingMode = ShadowCastingMode.Off;
        trail.receiveShadows = false;
        trail.textureMode = LineTextureMode.Stretch;
        trail.emitting = false;
        return trail;
    }

    private sealed class StreakWidth : MonoBehaviour
    {
        internal float Width;
    }
}
