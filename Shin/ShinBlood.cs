using UnityEngine;
using UnityEngine.Rendering;
using RoR2;

namespace Riftmaw.Shin;

// The blood that never stops running from the young forms' gills. Clips say when it gushes; the constant drip runs under everything.
// All drops share one mesh and all splats another, so the whole effect costs two draw calls.
internal sealed class ShinBlood
{
    private const int MaxDrops = 1500, MaxSplats = 900, Rim = 8;
    private const float Stay = 8f, Dry = 1.6f;

    private struct Drop { internal Vector3 At, Speed, Ground, Up; internal float Size, Die; internal bool Lands, Live; }
    private struct Splat { internal Vector3 At, Along, Across; internal float Born, Size, Long; internal bool Live; }

    private readonly ShinRig rig;
    private readonly ShinModel model;
    private readonly Vector3[] last, gillSpeed;
    private readonly Vector3[] ropeSpeed;
    private Vector3 lastMouth, mouthSpeed;
    private readonly Drop[] drops = new Drop[MaxDrops];
    private readonly Splat[] splats = new Splat[MaxSplats];
    private int nextDrop, nextSplat;
    private float gillOwed, mouthOwed, rowOwed, woundOwed;
    private bool primed;
    private Vector3 place;
    private float scale = 1f;
    private readonly bool real;
    private readonly GameObject holder;
    private readonly Mesh dropMesh, splatMesh;
    private readonly Vector3[] dropPoints = new Vector3[MaxDrops * Points], dropNormals = new Vector3[MaxDrops * Points];
    private readonly Vector3[] splatPoints = new Vector3[MaxSplats * (Rim + 1)], splatNormals = new Vector3[MaxSplats * (Rim + 1)];
    private readonly Vector2[] circle = new Vector2[Rim], hexagon = new Vector2[Sides];
    private const int Sides = 6, Points = 2 * Sides + 2;

    // When it really pours, blood holds together: a flat rope from every slit, side by side, so close that they hang like a curtain.
    private struct Link { internal Vector3 At, Speed, Side, Ground, Up; internal float Thick, Die; internal bool Lands, Live, Marks; }
    private struct Gush { internal float Amount, Outward, Forward; }
    private const int Links = 40, Mouths = 2;
    private const float LinkEvery = 1f / 45f;
    private readonly Link[][] strands;
    private readonly int[] newest;
    private readonly bool[] flowing;
    private readonly Mesh strandMesh;
    private readonly Vector3[] strandPoints, strandNormals;
    private float linkOwed;
    private int linked;
    private static Material wet, pooled, thickly;

    internal ShinBlood(ShinRig rig)
    {
        this.rig = rig;
        real = rig.Body;
        model = rig.Model;
        last = new Vector3[model.Gills.Length];
        gillSpeed = new Vector3[model.Gills.Length];
        if (!wet)
        {
            wet = RiftmawArt.Material("Shin blood", new Color(0.46f, 0.018f, 0.012f), new Color(0.055f, 0.001f, 0.001f));
            wet.SetFloat("_Smoothness", 0.8f);
            // In bulk it is nearly black, and too thick to glitter.
            thickly = RiftmawArt.Material("Shin blood rope", new Color(0.36f, 0.012f, 0.010f), new Color(0.050f, 0.001f, 0.001f));
            thickly.SetFloat("_Smoothness", 0.3f);
            pooled = RiftmawArt.Material("Shin blood pool", new Color(0.40f, 0.012f, 0.010f), new Color(0.045f, 0.001f, 0.001f));
            pooled.SetFloat("_Smoothness", 0.55f);
        }
        for (int i = 0; i < Rim; i++)
            circle[i] = new Vector2(Mathf.Cos(i * Mathf.PI * 2f / Rim), Mathf.Sin(i * Mathf.PI * 2f / Rim));

        for (int i = 0; i < Sides; i++)
            hexagon[i] = new Vector2(Mathf.Cos(i * Mathf.PI * 2f / Sides), Mathf.Sin(i * Mathf.PI * 2f / Sides));

        holder = new GameObject("Shin Blood") { layer = rig.gameObject.layer };
        // A drop is a teardrop: blunt leading tip, two rings, then a tail drawn out behind it.
        var faces = new int[MaxDrops * Sides * 12];
        int f = 0;
        for (int d = 0; d < MaxDrops; d++)
            for (int i = 0; i < Sides; i++)
            {
                int v = d * Points, next = (i + 1) % Sides, front = v + 1, rear = front + Sides, tail = rear + Sides;
                foreach (int corner in new[] { v, front + i, front + next, front + i, rear + i, rear + next, front + i, rear + next, front + next, rear + i, tail, rear + next })
                    faces[f++] = corner;
            }
        dropMesh = Build("Drops", dropPoints, dropNormals, faces, wet, ShadowCastingMode.On);
        faces = new int[MaxSplats * Rim * 3];
        for (int s = 0; s < MaxSplats; s++)
            for (int i = 0; i < Rim; i++)
            {
                int at = (s * Rim + i) * 3, first = s * (Rim + 1);
                faces[at] = first;
                faces[at + 1] = first + 1 + i;
                faces[at + 2] = first + 1 + (i + 1) % Rim;
            }
        int ropes = last.Length + Mouths, rings = Links + 1;
        ropeSpeed = new Vector3[ropes];
        strands = new Link[ropes][];
        for (int i = 0; i < ropes; i++) strands[i] = new Link[Links];
        newest = new int[ropes];
        flowing = new bool[ropes];
        strandPoints = new Vector3[ropes * rings * Sides];
        strandNormals = new Vector3[strandPoints.Length];
        var skin = new int[ropes * Links * Sides * 6];
        f = 0;
        for (int s = 0; s < ropes; s++)
            for (int k = 0; k < Links; k++)
                for (int i = 0; i < Sides; i++)
                {
                    int v = (s * rings + k) * Sides, next = (i + 1) % Sides;
                    foreach (int corner in new[] { v + i, v + Sides + i, v + next, v + next, v + Sides + i, v + Sides + next }) skin[f++] = corner;
                }
        strandMesh = Build("Curtain", strandPoints, strandNormals, skin, thickly, ShadowCastingMode.On);
        splatMesh = Build("Pool", splatPoints, splatNormals, faces, pooled, ShadowCastingMode.Off);
    }

    private Mesh Build(string name, Vector3[] points, Vector3[] normals, int[] faces, Material material, ShadowCastingMode shadows)
    {
        var mesh = new Mesh { name = "Shin " + name, vertices = points, normals = normals, triangles = faces };
        mesh.MarkDynamic();
        var child = RiftmawArt.Node(holder.transform, name, Vector3.zero).gameObject;
        child.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = child.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = shadows;
        return mesh;
    }

    // He is gone, but what he spilled stays until it dries.
    internal void Leave()
    {
        System.Array.Clear(flowing, 0, flowing.Length);
        if (holder && real && holder.scene.isLoaded && rig.gameObject.scene.isLoaded) holder.AddComponent<Stain>().Blood = this;
        else Dispose();
    }

    private sealed class Stain : MonoBehaviour
    {
        internal ShinBlood Blood;
        private float age;

        private void LateUpdate()
        {
            age += Time.deltaTime;
            if (age > Stay + 2.5f) Destroy(gameObject);
            else Blood.Settle(Time.deltaTime);
        }

        private void OnDestroy() => Blood.Dispose();
    }

    internal void Dispose()
    {
        if (holder) Object.Destroy(holder);
        Object.Destroy(dropMesh);
        Object.Destroy(strandMesh);
        Object.Destroy(splatMesh);
    }

    // Being hurt opens him up a little more.
    internal void Wound(float strength) => woundOwed += Mathf.Lerp(20f, 130f, strength);

    // A wide pool soaking out from one spot.
    internal void Puddle(Vector3 at, float radius)
    {
        for (int i = 0; i < 90; i++)
        {
            Vector2 spread = Random.insideUnitCircle * radius;
            if (!Below(at + new Vector3(spread.x, 2.5f, spread.y), 6f, out Vector3 ground, out Vector3 up)) continue;
            Vector3 along = Vector3.Cross(up, Random.onUnitSphere).normalized;
            splats[nextSplat] = new Splat
            {
                At = ground + up * Random.Range(0.012f, 0.035f),
                Along = along,
                Across = Vector3.Cross(up, along),
                Born = Time.time + Random.value * 0.5f,
                Size = Random.Range(0.22f, 0.5f) * rig.Scale,
                Long = Random.Range(1f, 1.5f),
                Live = true
            };
            nextSplat = (nextSplat + 1) % MaxSplats;
        }
    }

    internal void Update(float dt)
    {
        Track(dt);
        bool seen = !rig.Skin || rig.Skin.isVisible;
        if (seen) Bleed(dt);
        place = rig.transform.position;
        scale = rig.Scale;
        Settle(dt);
    }

    private void Settle(float dt)
    {
        MoveDrops(dt);
        DrawDrops();
        MoveStrands(dt);
        DrawStrands();
        DrawSplats();
    }

    // A spray in every direction from one wound.
    internal void Spurt(Vector3 from, int count, float speed)
    {
        for (int g = 0; count > 0; g++, count -= 12)
        {
            Vector3 way = Random.onUnitSphere;
            way.y = Mathf.Abs(way.y) * 0.8f;
            Vector3 mean = way * (speed * rig.Scale * Random.Range(0.5f, 1.1f));
            bool lands = Ground(from, mean, out Vector3 ground, out Vector3 up);
            for (int i = Mathf.Min(count, 12); i > 0; i--)
            {
                drops[nextDrop] = new Drop
                {
                    At = from + Random.insideUnitSphere * (0.08f * rig.Scale), Speed = mean + Random.insideUnitSphere * (0.35f * speed),
                    Size = Random.Range(0.012f, 0.030f) * rig.Scale, Ground = ground, Up = up, Lands = lands, Die = Time.time + 2.5f, Live = true
                };
                nextDrop = (nextDrop + 1) % MaxDrops;
            }
        }
    }

    private void Track(float dt)
    {
        float limit = 4.2f * rig.Scale;
        Vector3 Speed(Vector3 now, Vector3 before) => primed ? Vector3.ClampMagnitude((now - before) / dt, limit) : Vector3.zero;
        for (int i = 0; i < last.Length; i++)
        {
            Vector3 now = rig.At(model.Gills[i]);
            gillSpeed[i] = Speed(now, last[i]);
            last[i] = now;
        }
        Vector3 mouth = rig.MouthPoint;
        mouthSpeed = Speed(mouth, lastMouth);
        lastMouth = mouth;
        primed = true;
    }

    private void Bleed(float dt)
    {
        var clip = rig.Current ?? rig.Clip("Idle");
        // The drip: a few drops at a time from one slit, then another.
        gillOwed += 420f * clip.GillDrip * dt;
        mouthOwed += 420f * clip.MouthDrip * dt;
        if (gillOwed >= 5f) { gillOwed -= 5f; Pour(false, 5, 0.12f, 0f, 1f); }
        if (mouthOwed >= 4f) { mouthOwed -= 4f; Pour(true, 4, 0.05f, 0.05f, 1f); }
        if (woundOwed > 0f)
        {
            int burst = Mathf.CeilToInt(Mathf.Min(woundOwed, 700f * dt));
            woundOwed -= burst;
            Pour(false, burst, 1.1f, 0.2f, 1f);
        }
        if (rig.Current == null)
        {
            Flow(default, default, dt);
            return;
        }
        float time = rig.CurrentTime;
        Gush gills = default, mouth = default;
        foreach (var row in clip.Blood)
        {
            if (time < row.From || time > row.To) continue;
            float beat = 0.72f + 0.28f * Mathf.Sin(time * 2f * Mathf.PI * 3.2f);
            rowOwed += 620f * Mathf.Pow(row.Amount, 0.85f) * beat * dt;
            int count = (int)rowOwed;
            rowOwed -= count;
            Pour(row.Mouth, count, row.Outward, row.Forward, row.Amount > 2.5f ? 1.35f : 1f);
            if (row.Amount < 1.25f) continue;
            var gush = new Gush { Amount = row.Amount * beat, Outward = row.Outward, Forward = row.Forward };
            if (row.Mouth) mouth = gush;
            else gills = gush;
        }
        Flow(gills, mouth, dt);
    }

    private void Pour(bool mouth, int count, float outward, float forward, float size)
    {
        // Split a gush across several slits; each group shares one look at the ground below.
        int groups = mouth ? 1 : Mathf.Clamp(count / 6, 1, 5);
        for (int g = 0; g < groups; g++)
        {
            int share = count / groups + (g < count % groups ? 1 : 0);
            if (share == 0) continue;
            Vector3 from, speed, away;
            if (mouth)
            {
                from = lastMouth;
                speed = mouthSpeed;
                away = rig.Bones[model.Lip.Bone].TransformDirection(new Vector3(0f, -0.35f, 1f)).normalized;
            }
            else
            {
                int slit = Random.Range(0, last.Length);
                from = last[slit];
                speed = gillSpeed[slit];
                away = rig.Bones[model.Gills[slit].Bone].TransformDirection(model.Gills[slit].Outward).normalized;
            }
            Vector3 ahead = mouth ? away : (rig.transform.forward + Vector3.up * (0.12f + rig.Rise));
            float scale = rig.Scale;
            Vector3 mean = 0.75f * speed + (away * (outward * 0.8f) + ahead * (forward * 0.72f)) * scale;
            bool lands = Ground(from, mean, out Vector3 ground, out Vector3 up);
            float spread = (0.07f + 0.06f * (outward + forward)) * scale;
            for (int i = 0; i < share; i++)
            {
                Vector3 push = away * (outward * Random.Range(0.4f, 1.2f)) + ahead * (forward * Random.Range(0.35f, 1.1f));
                drops[nextDrop] = new Drop
                {
                    At = from + Random.insideUnitSphere * (0.04f * scale),
                    Speed = 0.75f * speed + push * scale + Random.insideUnitSphere * (spread * 1.7f),
                    Size = Random.Range(0.011f, 0.027f) * size * scale,
                    Ground = ground,
                    Up = up,
                    Lands = lands,
                    Die = Time.time + 2.5f,
                    Live = true
                };
                nextDrop = (nextDrop + 1) % MaxDrops;
            }
        }
    }

    private void Flow(in Gush gills, in Gush mouth, float dt)
    {
        linkOwed = Mathf.Min(linkOwed + dt, 4f * LinkEvery);
        while (linkOwed >= LinkEvery)
        {
            linkOwed -= LinkEvery;
            linked++;
            for (int s = 0; s < strands.Length; s++) Extend(s, s < last.Length ? gills : mouth);
        }
    }

    // The next piece of one rope leaves the wound.
    private void Extend(int s, in Gush gush)
    {
        bool fromMouth = s >= last.Length, flows = gush.Amount > 0f;
        if (!flows && !flowing[s]) return;
        float scale = rig.Scale, now = Time.time, seed = s * 3.7f;
        Vector3 from, speed, away, side;
        if (fromMouth)
        {
            side = rig.transform.right;
            from = lastMouth + side * ((s - last.Length - 0.5f) * 0.16f * scale);
            speed = mouthSpeed;
            away = rig.Bones[model.Lip.Bone].TransformDirection(new Vector3(0f, -0.35f, 1f)).normalized;
        }
        else
        {
            from = last[s];
            speed = gillSpeed[s];
            away = rig.Bones[model.Gills[s].Bone].TransformDirection(model.Gills[s].Outward).normalized;
            side = last[s + 1 < last.Length ? s + 1 : s] - last[s > 0 ? s - 1 : s];
            side = side.sqrMagnitude > 0.0001f ? side.normalized : rig.transform.up;
        }
        Vector3 ahead = fromMouth ? away : rig.transform.forward + Vector3.up * (0.12f + rig.Rise);
        // Slow swells rather than jitter, so that neighbouring pieces stay together.
        float push = 0.62f + 0.65f * Mathf.PerlinNoise(now * 3.1f, seed);
        // It follows the swing of his neck, not every tremble of it.
        speed.y *= 0.4f;
        ropeSpeed[s] = Vector3.Lerp(ropeSpeed[s], speed, 0.16f);
        Vector3 leave = 0.6f * ropeSpeed[s] + (away * (gush.Outward * 0.8f) + ahead * (gush.Forward * 0.72f)) * (push * scale)
            + side * ((Mathf.PerlinNoise(now * 2.3f, seed + 40f) - 0.5f) * (0.5f + 0.25f * (gush.Outward + gush.Forward)) * scale);
        // It tears here and there, and a thin flow is mostly tears.
        float full = Mathf.InverseLerp(1.2f, 5f, gush.Amount);
        // Thrown round by a swing it flies apart, or it would wind itself about him in hoops.
        full -= 1.5f * Mathf.InverseLerp(0.7f, 2.4f, ropeSpeed[s].magnitude / scale);
        float whole = Mathf.Clamp01((Mathf.PerlinNoise(now * 6.5f, seed + 80f) - Mathf.LerpUnclamped(0.46f, 0.20f, full)) * 3.2f);
        float thick = flows && flowing[s] ? (Mathf.Lerp(0.008f, 0.020f, full) + 0.013f * Mathf.Sqrt(gush.Amount)) * scale * whole * (0.75f + 0.5f * Mathf.PerlinNoise(now * 9f, seed)) : 0f;
        bool lands = Ground(from, leave, out Vector3 ground, out Vector3 up);
        newest[s] = (newest[s] + 1) % Links;
        strands[s][newest[s]] = new Link { At = from, Speed = leave, Side = side, Ground = ground, Up = up, Thick = thick, Die = now + 2.2f, Lands = lands, Live = true, Marks = thick > 0f && (linked + s) % 3 == 0 };
        flowing[s] = flows;
    }

    private void MoveStrands(float dt)
    {
        foreach (var strand in strands)
            for (int i = 0; i < Links; i++)
            {
                ref var link = ref strand[i];
                if (!link.Live) continue;
                link.Speed.y -= 9.8f * dt;
                link.At += link.Speed * dt;
                bool down = link.Lands && Vector3.Dot(link.At - link.Ground, link.Up) <= 0f;
                if (!down && Time.time <= link.Die) continue;
                link.Live = false;
                float thick = link.Thick;
                link.Thick = 0f;
                if (!down || !link.Marks) continue;
                Vector3 along = Vector3.ProjectOnPlane(link.Speed, link.Up);
                float slide = along.magnitude;
                along = slide > 0.05f ? along / slide : Vector3.Cross(link.Up, Vector3.right).normalized;
                splats[nextSplat] = new Splat
                {
                    At = link.At - link.Up * Vector3.Dot(link.At - link.Ground, link.Up) + link.Up * Random.Range(0.012f, 0.032f),
                    Along = along, Across = Vector3.Cross(link.Up, along), Born = Time.time,
                    Size = thick * Random.Range(3.5f, 7f), Long = 1f + Mathf.Min(1.8f, 0.25f * slide), Live = true
                };
                nextSplat = (nextSplat + 1) % MaxSplats;
            }
    }

    private readonly Vector3[] line = new Vector3[Links + 1];
    private readonly float[] girth = new float[Links + 1];

    private void DrawStrands()
    {
        for (int s = 0; s < strands.Length; s++)
        {
            var strand = strands[s];
            int v = s * (Links + 1) * Sides;
            // The rope starts in the wound itself, however long ago its newest piece left.
            ref var first = ref strand[newest[s]];
            Vector3 root = !flowing[s] ? first.At : s < last.Length ? last[s] : lastMouth + first.Side * ((s - last.Length - 0.5f) * 0.16f * scale);
            line[0] = root;
            girth[0] = first.Thick;
            for (int k = 0; k < Links; k++)
            {
                ref var link = ref strand[(newest[s] - k + Links) % Links];
                line[k + 1] = link.At;
                girth[k + 1] = link.Thick;
            }
            // Rounded off twice over, so that it hangs in curves and tears into points.
            for (int pass = 0; pass < 2; pass++)
            {
                Vector3 at = line[0];
                float wide = girth[0];
                for (int k = 1; k < Links; k++)
                {
                    Vector3 mine = line[k];
                    float own = girth[k];
                    // A dead piece lies wherever it fell; pulling the living towards it would stretch them across the ground.
                    if (own > 0f && wide > 0f && girth[k + 1] > 0f) line[k] = 0.25f * at + 0.5f * mine + 0.25f * line[k + 1];
                    girth[k] = Mathf.Min(0.25f * wide + 0.5f * own + 0.25f * girth[k + 1], own * 2f);
                    at = mine;
                    wide = own;
                }
            }
            for (int k = 0; k <= Links; k++)
                Ring(v + k * Sides, line[k], line[Mathf.Min(k + 1, Links)], line[Mathf.Max(k - 1, 0)], strand[(newest[s] - Mathf.Max(k - 1, 0) + Links) % Links].Side, girth[k]);
        }
        Upload(strandMesh, strandPoints, strandNormals);

        void Ring(int v, Vector3 at, Vector3 next, Vector3 previous, Vector3 side, float thick)
        {
            Vector3 way = next - previous;
            Vector3 wide = Vector3.ProjectOnPlane(side, way);
            wide = wide.sqrMagnitude > 0.0001f ? wide.normalized : Vector3.right;
            Vector3 flat = Vector3.Cross(way.sqrMagnitude > 0.000001f ? way.normalized : Vector3.up, wide);
            for (int i = 0; i < Sides; i++)
            {
                strandPoints[v + i] = at + wide * (hexagon[i].x * thick * 1.9f) + flat * (hexagon[i].y * thick * 0.9f);
                strandNormals[v + i] = (wide * (hexagon[i].x * 0.7f) + flat * hexagon[i].y).normalized;
            }
        }
    }

    private bool Ground(Vector3 from, Vector3 speed, out Vector3 ground, out Vector3 up)
    {
        float height = Mathf.Max(0.1f, from.y - rig.transform.position.y);
        float time = (speed.y + Mathf.Sqrt(Mathf.Max(0f, speed.y * speed.y + 2f * 9.8f * height))) / 9.8f;
        Vector3 over = from + new Vector3(speed.x, 0f, speed.z) * time;
        if (Below(new Vector3(over.x, Mathf.Max(from.y, rig.transform.position.y) + 0.6f, over.z), 40f, out ground, out up)) return true;
        ground = rig.transform.position;
        up = Vector3.up;
        return !rig.Body;           // the character select stage has no floor collider; use the one he stands on
    }

    // Where blood falling from here comes to rest. It floats on water: on the bed below, the water's own color would hide it.
    private static bool Below(Vector3 from, float reach, out Vector3 ground, out Vector3 up)
    {
        bool lands = Physics.Raycast(from, Vector3.down, out var floor, reach, LayerIndex.world.mask, QueryTriggerInteraction.Ignore);
        ground = floor.point;
        up = floor.normal;
        if (!Physics.Raycast(from, Vector3.down, out var water, lands ? floor.distance : reach, LayerIndex.water.mask, QueryTriggerInteraction.Collide)) return lands;
        ground = water.point;
        up = Vector3.up;
        // A flat water sheet is drawn a little below the volume that marks it.
        if (water.collider.TryGetComponent<MeshRenderer>(out var sheet) && sheet.bounds.size.y < 0.2f) ground.y = Mathf.Min(ground.y, sheet.bounds.max.y + 0.03f);
        if (!lands || ground.y > floor.point.y) return true;
        ground = floor.point;
        up = floor.normal;
        return true;
    }

    private void MoveDrops(float dt)
    {
        for (int i = 0; i < MaxDrops; i++)
        {
            ref var drop = ref drops[i];
            if (!drop.Live) continue;
            drop.Speed.y -= 9.8f * dt;
            drop.At += drop.Speed * dt;
            if (Time.time > drop.Die) { drop.Live = false; continue; }
            if (!drop.Lands || Vector3.Dot(drop.At - drop.Ground, drop.Up) > 0f) continue;
            drop.Live = false;
            Vector3 along = Vector3.ProjectOnPlane(drop.Speed, drop.Up);
            float slide = along.magnitude;
            along = slide > 0.05f ? along / slide : Vector3.Cross(drop.Up, Vector3.right).normalized;
            splats[nextSplat] = new Splat
            {
                At = drop.At - drop.Up * Vector3.Dot(drop.At - drop.Ground, drop.Up) + drop.Up * Random.Range(0.012f, 0.032f),
                Along = along,
                Across = Vector3.Cross(drop.Up, along),
                Born = Time.time,
                Size = drop.Size * Random.Range(3f, 7f),
                Long = 1f + Mathf.Min(1.6f, 0.22f * slide),
                Live = true
            };
            nextSplat = (nextSplat + 1) % MaxSplats;
        }
    }

    private void DrawDrops()
    {
        for (int i = 0; i < MaxDrops; i++)
        {
            int v = i * Points;
            ref var drop = ref drops[i];
            if (!drop.Live)
            {
                for (int k = 0; k < Points; k++) dropPoints[v + k] = Vector3.zero;
                continue;
            }
            float pace = drop.Speed.magnitude;
            Vector3 d = pace > 0.01f ? drop.Speed / pace : Vector3.down;
            Vector3 a = Vector3.Cross(d, new Vector3(0.31f, 0.08f, 0.95f)).normalized, b = Vector3.Cross(d, a);
            float tail = Mathf.Min(drop.Size * (1.2f + 0.45f * pace), 0.12f * scale);
            dropPoints[v] = drop.At + d * drop.Size;
            dropNormals[v] = d;
            for (int k = 0; k < Sides; k++)
            {
                Vector3 side = a * hexagon[k].x + b * hexagon[k].y;
                dropPoints[v + 1 + k] = drop.At + d * (0.55f * drop.Size) + side * (0.8f * drop.Size);
                dropNormals[v + 1 + k] = (side + d * 0.7f).normalized;
                dropPoints[v + 1 + Sides + k] = drop.At - d * (0.25f * drop.Size) + side * (0.9f * drop.Size);
                dropNormals[v + 1 + Sides + k] = (side - d * 0.3f).normalized;
            }
            dropPoints[v + Points - 1] = drop.At - d * tail;
            dropNormals[v + Points - 1] = -d;
        }
        Upload(dropMesh, dropPoints, dropNormals);
    }

    private void DrawSplats()
    {
        float now = Time.time;
        for (int i = 0; i < MaxSplats; i++)
        {
            int v = i * (Rim + 1);
            ref var splat = ref splats[i];
            float age = Mathf.Max(0f, now - splat.Born);
            if (splat.Live && age > Stay) splat.Live = false;
            if (!splat.Live)
            {
                for (int k = 0; k <= Rim; k++) splatPoints[v + k] = Vector3.zero;
                continue;
            }
            float size = splat.Size * (0.55f + 0.45f * Mathf.Min(1f, age / 0.25f)) * (1f + 0.5f * Mathf.Min(1f, age / 2f)) * Mathf.Min(1f, (Stay - age) / Dry);
            Vector3 x = splat.Along * (size * splat.Long), y = splat.Across * size, up = Vector3.Cross(splat.Along, splat.Across);
            splatPoints[v] = splat.At;
            splatNormals[v] = up;
            for (int k = 0; k < Rim; k++)
            {
                splatPoints[v + 1 + k] = splat.At + x * circle[k].x + y * circle[k].y;
                splatNormals[v + 1 + k] = up;
            }
        }
        Upload(splatMesh, splatPoints, splatNormals);
    }

    private void Upload(Mesh mesh, Vector3[] points, Vector3[] normals)
    {
        mesh.vertices = points;
        mesh.normals = normals;
        mesh.bounds = new Bounds(place, Vector3.one * 90f);
    }
}
