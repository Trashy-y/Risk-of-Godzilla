using UnityEngine;

namespace Riftmaw;

internal sealed class RiftmawBreathFx
{
    private const float Circle = 2f * Mathf.PI;
    private const int BeamPoints = 23;
    // 2014: a blue-white plasma. 2019: a deep electric-blue glow round a searing white-cyan core.
    // Evolved: a magenta glow round a hot pink-white core. The layers are additive, so the core burns to white.
    private static readonly Color Blue = new(0.10f, 0.42f, 1f);
    private static readonly Color Cyan = new(0.30f, 0.78f, 1f);
    private static readonly Color White = new(0.86f, 0.96f, 1f);
    private static readonly Color KingBlue = new(0.04f, 0.22f, 1f);
    private static readonly Color KingCyan = new(0.12f, 0.62f, 1f);
    private static readonly Color KingCore = new(0.80f, 0.95f, 1f);
    private static readonly Color EvolvedHalo = new(0.78f, 0.03f, 0.62f);
    private static readonly Color EvolvedSheath = new(1f, 0.20f, 0.62f);
    private static readonly Color EvolvedCore = new(1f, 0.82f, 0.94f);
    private readonly Transform mouth, head;
    private readonly GameObject root;
    private readonly Material flowing, soft;
    private readonly LineRenderer halo, sheath, core;
    private readonly LineRenderer[] arcs = new LineRenderer[3];
    private readonly LineRenderer[] sparks = new LineRenderer[12];
    private readonly LineRenderer[] rings = new LineRenderer[2];
    private readonly Vector3[] centerline = new Vector3[BeamPoints];
    private readonly Light mouthLight, impactLight;

    internal RiftmawBreathFx(Transform parent, Transform mouth, Transform head)
    {
        this.mouth = mouth;
        this.head = head;
        root = RiftmawArt.Node(parent, "Atomic Breath Effects", Vector3.zero).gameObject;
        flowing = RiftmawArt.Glow("Atomic beam plasma", RiftmawArt.BeamTexture());
        soft = RiftmawArt.Glow("Atomic beam sparks", RiftmawArt.BeamTexture());
        halo = Ribbon("Blue halo", Blue, BeamPoints, flowing);
        sheath = Ribbon("Ion sheath", Cyan, BeamPoints, flowing);
        core = Ribbon("White core", White, BeamPoints, flowing);
        var taper = new AnimationCurve(new Keyframe(0f, 0.33f), new Keyframe(0.085f, 1f),
            new Keyframe(0.83f, 0.86f), new Keyframe(1f, 0.48f));
        halo.widthCurve = sheath.widthCurve = core.widthCurve = taper;
        for (int i = 0; i < arcs.Length; i++)
            arcs[i] = Ribbon($"Filament {i + 1}", i == 0 ? White : Cyan, BeamPoints, flowing);
        for (int i = 0; i < sparks.Length; i++)
            sparks[i] = Ribbon($"Spark {i + 1}", i % 3 == 0 ? White : Blue, 3, soft);
        for (int i = 0; i < rings.Length; i++)
        {
            rings[i] = Ribbon($"Shock ring {i + 1}", Cyan, 28, soft);
            rings[i].loop = true;
        }
        mouthLight = PointLight("Charge Light");
        impactLight = PointLight("Impact Light");
        root.SetActive(false);
    }

    internal void Hide() => root.SetActive(false);

    internal void Inhale(float phase, GodzillaSkin skin)
    {
        root.SetActive(true);
        halo.enabled = sheath.enabled = core.enabled = false;
        rings[0].enabled = rings[1].enabled = impactLight.enabled = false;
        var (fringe, plasma, _) = Palette(skin);
        float pull = Mathf.SmoothStep(0f, 1f, phase);
        float opacity = Mathf.SmoothStep(0f, 1f, phase * 4f);
        Vector3 origin = mouth.position + head.forward * 0.05f;
        SetLight(mouthLight, origin, 2f + pull * 3f, opacity * (0.7f + 3.5f * pull), plasma, skin);

        // A wide funnel closes around the jaws. Accelerate the streaks inward as the throat lights up.
        Vector3 Flow(float angle, float distance)
        {
            float d = distance * (0.58f - 0.33f * pull);
            return origin + head.forward * (2.3f * d)
                + Around(head.right, head.up, angle + distance * 1.55f) * (0.06f + 1.25f * d);
        }
        for (int i = 0; i < arcs.Length; i++)
        {
            var arc = arcs[i];
            arc.enabled = true;
            SetAppearance(arc, fringe, (0.13f + 0.10f * pull) * Spread, opacity * 0.38f);
            for (int j = 0; j < BeamPoints; j++)
                arc.SetPosition(j, Flow(i * Circle / arcs.Length + phase * 3f, j / (BeamPoints - 1f)));
        }
        for (int i = 0; i < sparks.Length; i++)
        {
            var spark = sparks[i];
            spark.enabled = true;
            float t = Mathf.Repeat(i * 0.618f + phase * (1.1f + phase + i % 3 * 0.12f), 1f);
            float angle = i * 2.4f + phase * 2f;
            SetAppearance(spark, i % 4 == 0 ? plasma : fringe, 0.095f * Spread, 0.54f * opacity * Mathf.Sin(t * Mathf.PI));
            for (int j = 0; j < 3; j++)
                spark.SetPosition(j, Flow(angle, 1f - t + j * 0.12f));
        }
    }

    internal void Charge(float phase, float heat, GodzillaSkin skin)
    {
        root.SetActive(true);
        halo.enabled = sheath.enabled = core.enabled = false;
        rings[0].enabled = rings[1].enabled = false;
        impactLight.enabled = false;
        float time = Time.time;
        float build = Mathf.SmoothStep(0f, 1f, phase);
        float pulse = build * (0.77f + 0.23f * Mathf.Sin(time * 38f));
        Vector3 forward = head.forward;
        Vector3 right = head.right;
        Vector3 up = head.up;
        Vector3 origin = mouth.position + forward * 0.17f;
        var (fringe, plasma, hot) = Palette(skin);
        SetLight(mouthLight, origin, 2.1f + build * 3.1f, pulse * (2.1f + heat), plasma, skin);
        for (int i = 0; i < arcs.Length; i++)
        {
            LineRenderer arc = arcs[i];
            arc.enabled = build > 0.16f;
            if (!arc.enabled) continue;
            SetAppearance(arc, plasma, (0.025f + 0.044f * build) * Spread, pulse * 0.8f);
            for (int p = 0; p < BeamPoints; p++)
            {
                float t = p / (BeamPoints - 1f);
                float angle = time * 17f + i * Circle / arcs.Length + t * 2.85f;
                float radius = (0.13f + t * 0.32f) * (0.55f + build);
                arc.SetPosition(p, origin + Around(right, up, angle) * radius - forward * t * 0.23f);
            }
        }
        for (int i = 0; i < sparks.Length; i++)
        {
            LineRenderer spark = sparks[i];
            spark.enabled = build > 0.07f;
            if (!spark.enabled) continue;
            float t = Mathf.Repeat(time * (2.4f + i % 3 * 0.16f) + i * 0.618f, 1f);
            Vector3 radial = Around(right, up, i * 2.39996f + time * 4f);
            Vector3 vector = radial * (0.65f + i % 4 * 0.15f) + forward * (0.20f - i % 5 * 0.18f);
            Vector3 tip = origin + vector * (1f - t) * (1.35f - build * 0.58f);
            Color tint = i % 3 == 0 ? hot : fringe;
            SetAppearance(spark, tint, (0.023f + 0.020f * pulse) * Spread,
                pulse * Mathf.Sin(t * Mathf.PI));
            spark.SetPosition(0, tip + vector * 0.16f);
            spark.SetPosition(1, tip + vector * 0.06f);
            spark.SetPosition(2, tip);
        }
    }

    internal void Fire(Vector3 endpoint, Vector3 normal, float heat, float phase, float elapsed, GodzillaSkin skin,
        bool skyward = false, bool jet = false, bool blast = false)
    {
        root.SetActive(true);
        Vector3 mouthPoint = mouth.position;
        Vector3 aim = endpoint - mouthPoint;
        if (aim.magnitude < 0.04f)
        {
            Hide();
            return;
        }

        // The beam starts back in the throat, so the open mouth is lit all the way in. The head hides the
        // part inside it.
        Vector3 origin = RiftmawArt.ThroatPoint(mouthPoint, head.position, aim.normalized);
        Vector3 delta = endpoint - origin;
        float distance = delta.magnitude;
        Vector3 forward = delta / distance;
        BeamPlane(forward, out Vector3 right, out Vector3 up);
        float time = Time.time;
        float ignition = Mathf.Exp(-elapsed * 19f);
        float release = 1f - 0.55f * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.86f, 1f, phase));
        float surge = (0.76f + 0.24f * Mathf.Sin(elapsed * 51f)) * release;
        // More Heat makes a thicker, brighter beam. The skyward beam at full Heat is bigger still.
        float charge = Mathf.Clamp01(heat);
        float brightness = Mathf.Lerp(0.62f, 1f, charge) * (skyward ? 1.15f : 1f);
        float width = Mathf.Lerp(0.62f, 1.42f, charge) * (skyward ? (skin == GodzillaSkin.Original ? 1.2f : 1.75f) : 1f) * release * (1f + ignition * 0.80f);
        var (fringe, plasma, hot) = Palette(skin);
        bool original = skin == GodzillaSkin.Original;
        // The plasma streams outward along the beam.
        if (flowing)
            flowing.mainTextureOffset = new Vector2(-elapsed * 9f, 0f);
        // The 2014 jet is narrow at the mouth and opens up a little towards the target.
        ShapeBeam(distance, blast ? 1.14f : jet ? 1.25f : original ? 0.48f : skyward ? 1.35f : 0.95f);
        float spread = Spread;
        // The blast is one short pressure pulse. Hold the core together until cutoff.
        if (blast)
        {
            width = Mathf.Lerp(0.94f, 1.64f, charge) * (0.58f + 0.5f * Mathf.SmoothStep(0f, 1f, elapsed / 0.09f)) * release;
            brightness = Mathf.Lerp(0.89f, 1f, charge);
            surge = release;
        }
        SetAppearance(halo, fringe, (jet ? 0.62f : original ? 1.68f : 0.83f) * width * spread, (0.30f + surge * 0.16f) * brightness);
        SetAppearance(sheath, plasma, (blast ? 0.98f : jet ? 0.32f : original ? 0.95f : 0.48f) * width * spread, (0.53f + surge * 0.23f) * brightness);
        SetAppearance(core, blast ? Color.Lerp(hot, Color.white, 0.7f) : hot, (blast ? 0.57f : jet ? 0.24f : original ? 0.35f : 0.16f) * width * spread, (0.87f + surge * 0.13f) * brightness);
        for (int p = 0; p < BeamPoints; p++)
        {
            float t = p / (BeamPoints - 1f);
            float envelope = Mathf.Sin(t * Mathf.PI);
            Vector3 wavering = Around(right, up, t * 16f - time * 25f) * (envelope * (blast ? 0.025f : jet ? 0.055f : 0.13f) * width);
            centerline[p] = origin + delta * t + wavering;
        }
        SetBeamPath(halo);
        SetBeamPath(sheath);
        SetBeamPath(core);

        for (int i = 0; i < arcs.Length; i++)
        {
            LineRenderer arc = arcs[i];
            // Low Heat crackles with one filament; each extra one joins as the Heat rises.
            // The 2014 jet stays a straight line: one faint, tight filament with a slow twist.
            arc.enabled = jet ? i == 0 : i == 0 || charge >= i * 0.34f;
            if (!arc.enabled)
                continue;
            SetAppearance(arc, i == 0 ? hot : plasma, (i == 0 ? 0.068f : 0.12f) * width * spread,
                (0.44f + 0.48f * surge) * brightness * (jet ? 0.45f : 1f));
            for (int p = 0; p < BeamPoints; p++)
            {
                float t = p / (BeamPoints - 1f);
                float angle = t * (Circle * (jet ? 0.9f : 3.2f)) - elapsed * (jet ? 9f : 32f) + i * Circle / arcs.Length;
                float envelope = Mathf.Sin(t * Mathf.PI);
                float jitter = jet ? 1f : 0.80f + 0.20f * Mathf.Sin(p * 4.87f + i * 6.3f + time * 57f);
                float radius = envelope * jitter * width * Mathf.Min(blast ? 0.31f : jet ? 0.07f : original ? 0.82f : 0.48f, distance * 0.15f);
                arc.SetPosition(p, centerline[p] + Around(right, up, angle) * radius);
            }
        }
        SetLight(mouthLight, mouthPoint + forward * 0.3f, 4.1f + ignition * 2f + width * 1.5f,
            (1.7f + width * 1.8f) * brightness, plasma, skin);
        // A beam fired into open sky bursts in the clouds overhead.
        if (skyward && normal.sqrMagnitude < 0.25f)
            DrawImpact(endpoint, Vector3.down, elapsed * 0.55f, surge, width * 7f, skin);
        else
            DrawImpact(endpoint, normal, elapsed, surge, width, skin);
    }

    // The beam swells to full width a couple of meters out of the mouth, however long it is,
    // then either thins out or keeps broadening towards the end.
    private void ShapeBeam(float distance, float endWidth)
    {
        float full = Mathf.Clamp(2.4f / distance, 0.01f, 0.3f);
        var taper = new AnimationCurve(new Keyframe(0f, 0.55f), new Keyframe(full, 1f),
            new Keyframe(Mathf.Max(full + 0.01f, 0.83f), Mathf.Lerp(1f, endWidth, 0.6f)), new Keyframe(1f, endWidth));
        halo.widthCurve = sheath.widthCurve = core.widthCurve = taper;
    }

    private void DrawImpact(Vector3 end, Vector3 normal, float elapsed, float surge, float width, GodzillaSkin skin)
    {
        bool hit = normal.sqrMagnitude > 0.25f;
        impactLight.enabled = hit;
        if (!hit)
        {
            foreach (LineRenderer ring in rings) ring.enabled = false;
            foreach (LineRenderer spark in sparks) spark.enabled = false;
            return;
        }

        BeamPlane(normal, out Vector3 right, out Vector3 up);
        Vector3 origin = end + normal * 0.14f;
        var (fringe, plasma, hot) = Palette(skin);
        SetLight(impactLight, origin + normal * 0.4f, 3.0f + width * 1.75f, 1.1f + surge * 2f, plasma, skin);
        for (int i = 0; i < rings.Length; i++)
        {
            LineRenderer ring = rings[i];
            ring.enabled = true;
            float t = Mathf.Repeat(elapsed * 3.9f + i * 0.5f, 1f);
            float radius = (0.20f + t * 1.42f) * width;
            Color tint = i == 0 ? plasma : fringe;
            SetAppearance(ring, tint, 0.064f * width * Spread, (1f - t) * (0.62f + 0.30f * surge));
            for (int p = 0; p < ring.positionCount; p++)
                ring.SetPosition(p, origin + normal * 0.07f + Around(right, up, p * Circle / ring.positionCount) * radius);
        }
        for (int i = 0; i < sparks.Length; i++)
        {
            LineRenderer spark = sparks[i];
            spark.enabled = true;
            float tick = elapsed * (4.0f + i % 3 * 0.21f) + i * 0.618f;
            float t = Mathf.Repeat(tick, 1f);
            float angle = i * 2.39996f + Mathf.Floor(tick) * 0.63f;
            Vector3 ray = Around(right, up, angle) * (1f + i % 3 * 0.38f) + normal * (0.4f + i % 4 * 0.22f);
            Vector3 tip = origin + ray * (t * width);
            Color tint = i % 3 == 0 ? hot : plasma;
            SetAppearance(spark, tint, 0.048f * width * Spread, (1f - t) * 0.89f);
            spark.SetPosition(0, tip - ray * Mathf.Min(t, 0.22f) * width);
            spark.SetPosition(1, tip - ray * Mathf.Min(t, 0.10f) * width);
            spark.SetPosition(2, tip);
        }
    }

    private void SetBeamPath(LineRenderer line)
    {
        line.enabled = true;
        line.SetPositions(centerline);
    }

    private LineRenderer Ribbon(string name, Color color, int points, Material glow)
    {
        LineRenderer line = RiftmawArt.Line(root.transform, name, color, 1f);
        line.positionCount = points;
        line.numCornerVertices = 0;
        line.numCapVertices = 1;
        if (glow)
        {
            line.sharedMaterial = glow;
            line.textureMode = glow == flowing ? LineTextureMode.Tile : LineTextureMode.Stretch;
            line.numCapVertices = 0;
        }
        return line;
    }

    // With the soft glow the visible edge sits well inside the ribbon, so ribbons are drawn wider to match.
    private float Spread => flowing ? 1.7f : 1f;

    private Light PointLight(string name)
    {
        Light point = RiftmawArt.Node(root.transform, name, Vector3.zero).gameObject.AddComponent<Light>();
        point.type = LightType.Point;
        point.shadows = LightShadows.None;
        point.enabled = false;
        return point;
    }

    private static (Color Fringe, Color Plasma, Color Core) Palette(GodzillaSkin skin) => skin switch
    {
        GodzillaSkin.Evolved => (EvolvedHalo, EvolvedSheath, EvolvedCore),
        GodzillaSkin.KingOfTheMonsters => (KingBlue, KingCyan, KingCore),
        _ => (Blue, Cyan, White)
    };

    private static void SetLight(Light point, Vector3 position, float range, float intensity, Color plasma, GodzillaSkin skin)
    {
        point.enabled = true;
        point.transform.position = position;
        point.range = range;
        point.intensity = intensity;
        point.color = skin == GodzillaSkin.Original ? new Color(0.21f, 0.62f, 1f) : plasma;
    }

    private static void SetAppearance(LineRenderer line, Color color, float width, float opacity)
    {
        color.a = Mathf.Clamp01(opacity);
        line.widthMultiplier = width;
        line.startColor = color;
        line.endColor = new Color(color.r, color.g, color.b, color.a * 0.65f);
    }

    private static void BeamPlane(Vector3 direction, out Vector3 right, out Vector3 up)
    {
        Vector3 axis = Mathf.Abs(direction.y) < 0.95f ? Vector3.up : Vector3.forward;
        right = Vector3.Cross(axis, direction).normalized;
        up = Vector3.Cross(direction, right);
    }

    private static Vector3 Around(Vector3 right, Vector3 up, float angle) =>
        right * Mathf.Cos(angle) + up * Mathf.Sin(angle);
}
