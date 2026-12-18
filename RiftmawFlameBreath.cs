using RoR2;
using UnityEngine;

namespace Riftmaw;

internal sealed class RiftmawFlameBreath
{
    private const int StreamCount = 48;
    private const int ImpactCount = 16;
    // 2014's breath is a blue plasma flame: deep blue at the fringe, pale blue inside. The puffs are additive,
    // so the dense middle of the stream burns to blue-white.
    private static readonly Color FlameFringe = new(0.13f, 0.45f, 1f);
    private static readonly Color HotFlame = new(0.58f, 0.86f, 1f);
    private static readonly Color KingFringe = new(0.07f, 0.34f, 1f);
    private static readonly Color KingFlame = new(0.25f, 0.71f, 1f);
    private static readonly Color EvolvedFringe = new(0.95f, 0.07f, 0.47f);
    private static readonly Color EvolvedFlame = new(1f, 0.43f, 0.79f);
    private static Sprite flameSprite;
    private readonly Transform mouth, root;
    private readonly SpriteRenderer[] stream = new SpriteRenderer[StreamCount];
    private readonly SpriteRenderer[] wash = new SpriteRenderer[ImpactCount];
    private readonly Light mouthLight, impactLight;
    private readonly Material glow;
    private Camera camera;

    internal RiftmawFlameBreath(Transform parent, Transform mouth)
    {
        this.mouth = mouth;
        root = RiftmawArt.Node(parent, "Atomic Flame Stream", Vector3.zero);
        if (!flameSprite)
            flameSprite = MakeFlameSprite();
        glow = RiftmawArt.Glow("Atomic flame glow", flameSprite.texture);
        for (int i = 0; i < stream.Length; i++)
            stream[i] = NewPuff("Flowing atomic fire");
        for (int i = 0; i < wash.Length; i++)
            wash[i] = NewPuff("Impact wash");
        mouthLight = NewLight("Throat light");
        impactLight = NewLight("Impact light");
        Hide();
    }

    internal void Hide()
    {
        root.gameObject.SetActive(false);
        foreach (SpriteRenderer puff in stream)
            puff.enabled = false;
        foreach (SpriteRenderer puff in wash)
            puff.enabled = false;
        mouthLight.enabled = impactLight.enabled = false;
    }

    internal void Exhale(float phase, Vector3 forward)
    {
        root.gameObject.SetActive(true);
        for (int i = 0; i < 5; i++)
        {
            float t = Mathf.Clamp01(phase * 1.45f - i * 0.11f);
            Vector3 flow = forward + Vector3.up * (0.24f + t);
            DrawPuff(stream[i], mouth.position + flow * (1.25f * t), flow,
                new Color(0.62f, 0.78f, 0.86f), 0.26f + t, 0.52f + t, 0.26f * Mathf.Sin(t * Mathf.PI));
        }
    }

    internal void Charge(float phase)
    {
        root.gameObject.SetActive(true);
        float glow = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.64f, 0.99f, phase));
        SetLight(mouthLight, mouth.position, 1.35f, 1.55f * glow * glow);
    }

    internal void Fire(Vector3 end, Vector3 normal, float heat, float phase, float elapsed, GodzillaSkin skin = GodzillaSkin.Original)
    {
        root.gameObject.SetActive(true);
        if (!camera)
            camera = LocalUserManager.GetFirstLocalUser()?.cameraRigController?.sceneCam;
        if ((end - mouth.position).sqrMagnitude < 0.0016f)
        {
            Hide();
            return;
        }
        // The flame pours out from back in the throat, so the open mouth glows all the way in.
        Vector3 origin = RiftmawArt.ThroatPoint(mouth.position, mouth.parent.position, (end - mouth.position).normalized);
        Vector3 delta = end - origin;
        float distance = delta.magnitude;

        Vector3 forward = delta / distance;
        Vector3 right = Vector3.Cross(Mathf.Abs(forward.y) > 0.96f ? Vector3.forward : Vector3.up, forward).normalized;
        Vector3 up = Vector3.Cross(forward, right);
        float reach = Mathf.Clamp01(elapsed * 545f / distance);
        float release = 1f - 0.84f * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.82f, 1f, phase));
        float charge = Mathf.Clamp01(heat);
        float power = Mathf.Lerp(0.72f, 1.38f, charge);
        float brightness = Mathf.Lerp(0.66f, 1f, charge);
        var (fringe, hot) = skin switch
        {
            GodzillaSkin.Evolved => (EvolvedFringe, EvolvedFlame),
            GodzillaSkin.KingOfTheMonsters => (KingFringe, KingFlame),
            _ => (FlameFringe, HotFlame)
        };
        bool original = skin == GodzillaSkin.Original;

        // Hold the first few tongues of flame in the mouth while the rest travel downrange.
        const int muzzleCount = 5;
        for (int i = 0; i < stream.Length; i++)
        {
            bool muzzle = i < muzzleCount;
            bool outer = i >= (StreamCount + muzzleCount) / 2;
            float t = muzzle ? Mathf.Min(0.82f, (0.13f + 0.28f * i) / distance)
                : Mathf.Repeat((i - muzzleCount + 0.4f) / ((StreamCount - muzzleCount) / 2f) + elapsed * 0.83f, 1f);
            float along = t * distance;
            float plume = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 12f, along));
            float turbulence = 0.73f + 0.27f * Mathf.Sin(i * 4.77f + elapsed * 23f - along * 0.29f);
            // 2014's flame is a slim, flickering sheath of pale blue round the white-hot jet.
            float flicker = original ? Mathf.Lerp(0.7f, 1.1f, Mathf.PerlinNoise(i * 1.37f, elapsed * 13f)) : 1f;
            float lick = original ? 0.55f : 1f;
            float radius = (0.19f + 0.99f * plume) * power * (outer ? 1f : 0.51f) * (original ? 0.62f : 1f);
            float curl = i * 2.39996f + elapsed * 8.4f - along * 0.62f;
            Vector3 eddy = right * Mathf.Cos(curl) + up * Mathf.Sin(curl);
            Vector3 center = origin + forward * along + eddy * radius * turbulence * lick * (outer ? 0.72f : 0.24f);
            float embers = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.16f, 1f, t));
            float front = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(reach - 0.04f, reach + 0.025f, t));
            float opacity = release * front * turbulence * flicker * Mathf.Lerp(0.67f, 1f, embers) * brightness;
            Color tint = outer ? fringe : Color.Lerp(fringe, hot, 0.83f + 0.17f * embers);
            float length = muzzle ? 0.52f + 0.18f * i : Mathf.Min(0.46f + 1.4f * plume + distance * 0.052f, 5.6f);
            DrawPuff(stream[i], center, forward + eddy * (outer ? 0.34f : 0.18f) * lick, tint,
                radius * (outer ? 2.6f : 3.25f), length,
                opacity * (outer ? 0.40f : 1f) * (original ? 1.1f : 0.84f));
        }

        if (original)
        {
            SetLight(mouthLight, mouth.position + forward * 0.20f, 2.4f + 1.4f * charge, (2.2f + 2.2f * charge) * release);
            DrawImpact(end, normal, elapsed, reach, release, power);
        }
    }

    private void DrawImpact(Vector3 end, Vector3 normal, float elapsed, float reach, float release, float power)
    {
        bool hit = normal.sqrMagnitude > 0.25f && reach >= 1f;
        // Where the jet lands it bursts into a big billowing cloud of pale blue fire that lights everything round it.
        SetLight(impactLight, end + normal * 0.8f, 5.5f + 3f * power, hit ? 3.6f * power * release : 0f);
        Vector3 tangent = Vector3.Cross(Mathf.Abs(normal.y) > 0.96f ? Vector3.forward : Vector3.up, normal).normalized;
        Vector3 bitangent = Vector3.Cross(normal, tangent);
        for (int i = 0; i < wash.Length; i++)
        {
            float age = Mathf.Repeat(elapsed * (1.9f + i % 3 * 0.22f) + i * 0.618f, 1f);
            float angle = i * 2.39996f + elapsed * 1.85f;
            Vector3 flow = tangent * Mathf.Cos(angle) + bitangent * Mathf.Sin(angle) + normal * (0.5f + i % 4 * 0.25f);
            float opacity = hit ? Mathf.Sin(Mathf.Min(1f, age * 3f) * Mathf.PI * 0.5f) * (1f - age) * release * 0.9f : 0f;
            DrawPuff(wash[i], end + normal * 0.3f + flow * age * 4.2f * power, flow,
                Color.Lerp(HotFlame, FlameFringe, age * 0.75f), (1.4f + 3.4f * age) * power, (1.8f + 3.6f * age) * power, opacity);
        }
    }

    private void DrawPuff(SpriteRenderer puff, Vector3 position, Vector3 flow, Color tint,
        float width, float length, float opacity)
    {
        puff.enabled = opacity > 0.01f;
        if (!puff.enabled)
            return;
        Vector3 cameraForward = camera ? camera.transform.forward : -mouth.right;
        Vector3 inPlane = Vector3.ProjectOnPlane(flow.normalized, cameraForward);
        float side = inPlane.magnitude;
        Vector3 upright = side > 0.03f ? inPlane : camera ? camera.transform.up : Vector3.up;
        puff.transform.SetPositionAndRotation(position, Quaternion.LookRotation(cameraForward, upright));
        puff.transform.localScale = new Vector3(width, Mathf.Lerp(width, length, side), 1f) / root.lossyScale.x;
        // Additive puffs stack up, so each one is fainter than an alpha-blended puff would be.
        tint.a = opacity * (glow ? 0.6f : 1f);
        puff.color = tint;
    }

    private SpriteRenderer NewPuff(string name)
    {
        var renderer = RiftmawArt.Node(root, name, Vector3.zero).gameObject.AddComponent<SpriteRenderer>();
        renderer.sprite = flameSprite;
        if (glow)
            renderer.sharedMaterial = glow;
        renderer.enabled = false;
        return renderer;
    }

    private Light NewLight(string name)
    {
        var light = RiftmawArt.Node(root, name, Vector3.zero).gameObject.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = Color.Lerp(HotFlame, FlameFringe, 0.25f);
        light.shadows = LightShadows.None;
        light.enabled = false;
        return light;
    }

    private static void SetLight(Light light, Vector3 position, float range, float intensity)
    {
        light.enabled = intensity > 0.005f;
        light.transform.position = position;
        light.range = range;
        light.intensity = intensity;
    }

    private static Sprite MakeFlameSprite()
    {
        const int size = 96;
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            Vector2 uv = new Vector2(x, y) / (size - 1f) * 2f - Vector2.one;
            float noise = Mathf.PerlinNoise(uv.x * 2.7f + 6.4f, uv.y * 3.9f + 19.2f);
            float falloff = Mathf.Clamp01(1f - uv.magnitude);
            byte alpha = (byte)Mathf.RoundToInt(255f * Mathf.Pow(falloff, 1.72f) * Mathf.Lerp(0.42f, 1f, noise));
            pixels[y * size + x] = new Color32(255, 255, 255, alpha);
        }
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            name = "Soft atomic flame",
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), size, 0, SpriteMeshType.FullRect);
    }
}
