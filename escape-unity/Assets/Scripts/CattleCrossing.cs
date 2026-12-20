using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Cattle crossings on the farm roads: a small herd grazes in the field on one side, and every so
    /// often ambles across to the field on the other. Cows are solid and in no hurry - a living
    /// roadblock, for you and for the police. Honk and they trot clear. Nothing hurts a cow: they are
    /// part of the scenery that happens to walk. Where the crossings are and when the herds set off
    /// come from the map's seed.
    /// </summary>
    public class CattleCrossing : MonoBehaviour
    {
        public const int Crossings = 2, HerdSize = 6, HoldUpBonus = 50;
        public const float MinApart = 250f, WalkSpeed = 2f, TrotSpeed = 7f, TrotTime = 5f, HonkRange = 36f, MinGraze = 18f, MaxGraze = 34f;
        const float FieldNear = 12.5f, FieldFar = 19f;

        class Cow
        {
            public Transform T;
            public Transform[] Legs;
            public Transform Head;
            public BoxCollider Box;
            public Vector3 Home, Away;          // its patch of grass on each side of the road
            public Vector3 Goal;
            public float Delay, Step;
        }

        class Herd
        {
            public Vector3 At, Along, Side;
            public readonly List<Cow> Cows = new();
            public System.Random Rng;
            public bool OnFarSide, Moving;
            public float Timer, Trot, HeldUp;
            public bool PaidThisCrossing;
        }

        readonly List<Herd> _herds = new();

        public IEnumerable<Vector3> Positions { get { foreach (var h in _herds) yield return h.At; } }
        public int Count => _herds.Count;
        /// <summary>The middle of each herd's two grazing grounds, one each side of its road (the cows are solid and walk between them).</summary>
        public IEnumerable<Vector3> Grazing
        {
            get
            {
                foreach (var h in _herds)
                {
                    yield return h.At + h.Side * ((FieldNear + FieldFar) * 0.5f);
                    yield return h.At - h.Side * ((FieldNear + FieldFar) * 0.5f);
                }
            }
        }
        /// <summary>How many herds have cows on the road right now.</summary>
        public int OnTheRoad { get { int n = 0; foreach (var h in _herds) if (AnyOnRoad(h)) n++; return n; } }

        /// <summary>The police are stuck behind a herd (once per crossing).</summary>
        public event System.Action HeldUpPolice;

        /// <summary>
        /// Where the crossings go: the middle tile of a straight stretch of road with farmland on both sides (not a
        /// bridge, not by the railway), far from the start, from each other and from everything in avoid. Seeded.
        /// </summary>
        public static List<(Vector3 at, Vector3 along)> Place(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid)
        {
            var rng = new System.Random(seed ^ 0x0C0775E5);
            var keep = new List<Vector3>();
            if (avoid != null)
                keep.AddRange(avoid);
            var tiles = new List<Vector2Int>();
            for (int y = 2; y < World.MapTiles - 2; y++)
                for (int x = 2; x < World.MapTiles - 2; x++)
                {
                    bool eastWest = y % World.Block == 0, northSouth = x % World.Block == 0;
                    if (eastWest == northSouth || (eastWest ? x : y) % World.Block != World.Block / 2)
                        continue;
                    var t = new Vector2Int(x, y);
                    if (world.TileAt(t) != Tile.Road || world.IsBridge(t))
                        continue;
                    var c = World.TileCenter(t);
                    var side = eastWest ? Vector3.forward : Vector3.right;
                    if (world.DistrictAt(c + side * 20f) != District.Farm || world.DistrictAt(c - side * 20f) != District.Farm
                        || world.NearRail(c, 26f) || world.IsWater(c, 24f) || Vector3.Distance(c, start) < 120f
                        || keep.Exists(k => Vector3.Distance(new Vector3(k.x, 0f, k.z), c) < 70f))
                        continue;
                    // Grass to stand on, both sides.
                    if (World.IsBlocked(c + side * 15.5f, 5f) || World.IsBlocked(c - side * 15.5f, 5f))
                        continue;
                    tiles.Add(t);
                }
            for (int i = tiles.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (tiles[i], tiles[j]) = (tiles[j], tiles[i]);
            }
            var spots = new List<(Vector3, Vector3)>();
            foreach (var t in tiles)
            {
                if (spots.Count >= Crossings)
                    break;
                var c = World.TileCenter(t);
                if (spots.Exists(s => Vector3.Distance(s.Item1, c) < MinApart))
                    continue;
                spots.Add((c, t.y % World.Block == 0 ? Vector3.right : Vector3.forward));
            }
            return spots;
        }

        static CattleCrossing _live;

        /// <summary>For the traffic: is there a herd on the road just ahead of a car at pos heading forward?</summary>
        public static bool ShouldStop(Vector3 pos, Vector3 forward)
        {
            if (_live == null)
                return false;
            foreach (var h in _live._herds)
            {
                if (!h.Moving || Mathf.Abs(Vector3.Dot(forward, h.Along)) < 0.7f || !OnRoad(h, pos))
                    continue;
                float ahead = Vector3.Dot(h.At - pos, forward);
                if (ahead > 1f && ahead < 19f && AnyOnRoad(h))
                    return true;
            }
            return false;
        }

        void OnDestroy()
        {
            if (_live == this)
                _live = null;
        }

        // The player's car is let through the cows while it is in the air (a jump clears a herd; cows are on the
        // wall layer, which a jumping car would otherwise still hit).
        PlayerCar _airCar;
        Collider[] _airCarColliders;
        bool _letThrough;

        void LetJumpersOver(PlayerCar car)
        {
            if (car != _airCar)
            {
                _airCar = car;
                _airCarColliders = car != null ? car.GetComponentsInChildren<Collider>() : null;
                _letThrough = false;                // (a fresh car collides with everything)
            }
            bool up = car != null && (car.Hopping || car.Flying || car.Altitude > 1.2f);
            if (up == _letThrough || _airCarColliders == null)
                return;
            _letThrough = up;
            foreach (var h in _herds)
                foreach (var cow in h.Cows)
                    foreach (var c in _airCarColliders)
                        if (c != null)
                            Physics.IgnoreCollision(c, cow.Box, up);
        }

        public void Init(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid)
        {
            _live = this;
            int n = 0;
            foreach (var (at, along) in Place(world, seed, start, avoid))
            {
                var herd = new Herd { At = at, Along = along, Side = Vector3.Cross(Vector3.up, along), Rng = new System.Random(seed * 17 + n++) };
                // A gap in the fences and hedges where they cross, and a warning sign each way.
                world.ClearScenery(at + herd.Side * 11f, 6.5f);
                world.ClearScenery(at - herd.Side * 11f, 6.5f);
                foreach (float s in new[] { -1f, 1f })
                    Sign(at + along * (s * 22f) + herd.Side * (s * 8.6f), Quaternion.LookRotation(along * s));
                for (int i = 0; i < HerdSize; i++)
                {
                    float spread = (i - (HerdSize - 1) * 0.5f) * 2.3f;
                    var cow = new Cow
                    {
                        Home = at + herd.Side * Mathf.Lerp(FieldNear, FieldFar, (float)herd.Rng.NextDouble()) + along * spread,
                        Away = at - herd.Side * Mathf.Lerp(FieldNear, FieldFar, (float)herd.Rng.NextDouble()) + along * spread,
                    };
                    BuildCow(cow, herd.Rng);
                    cow.T.position = cow.Home;
                    cow.T.rotation = Quaternion.Euler(0f, (float)herd.Rng.NextDouble() * 360f, 0f);
                    cow.Goal = cow.Home;
                    herd.Cows.Add(cow);
                }
                herd.Timer = Mathf.Lerp(8f, 20f, (float)herd.Rng.NextDouble());
                _herds.Add(herd);
            }
        }

        /// <summary>A yellow diamond on a post, with a black cow-shaped blob on it.</summary>
        void Sign(Vector3 at, Quaternion facing)
        {
            var root = new GameObject("CattleSign").transform;
            root.SetParent(transform, false);
            root.SetPositionAndRotation(at, facing);
            Part(root, PrimitiveType.Cube, new Vector3(0f, 1.3f, 0f), new Vector3(0.14f, 2.6f, 0.14f), Materials.For(Palette.Hex("8A8F98")), Quaternion.identity);
            Part(root, PrimitiveType.Cube, new Vector3(0f, 2.9f, 0f), new Vector3(1.5f, 1.5f, 0.08f), Materials.For(Palette.Hex("F2C230")), Quaternion.Euler(0f, 0f, 45f));
            Part(root, PrimitiveType.Cube, new Vector3(0f, 2.95f, -0.06f), new Vector3(0.8f, 0.42f, 0.04f), Materials.For(Palette.Hex("1D1F26")), Quaternion.identity);
            Part(root, PrimitiveType.Cube, new Vector3(0.38f, 3.15f, -0.06f), new Vector3(0.3f, 0.3f, 0.04f), Materials.For(Palette.Hex("1D1F26")), Quaternion.identity);
        }

        void BuildCow(Cow cow, System.Random rng)
        {
            var root = new GameObject("Cow");
            root.transform.SetParent(transform, false);
            root.layer = World.WallLayer;                     // solid: a car stops against a cow
            var box = root.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, 0.95f, 0.1f);
            box.size = new Vector3(1.15f, 1.9f, 2.5f);
            cow.Box = box;
            bool brown = rng.Next(4) == 0;
            var hide = Materials.For(brown ? Palette.Hex("8A5A3A") : Palette.Hex("F2F0EA"));
            var patch = Materials.For(brown ? Palette.Hex("5E3B24") : Palette.Hex("1D1F26"));
            var pink = Materials.For(Palette.Hex("F0A8B0"));
            var horn = Materials.For(Palette.Hex("E8E0C8"));
            var t = root.transform;
            Part(t, PrimitiveType.Cube, new Vector3(0f, 1.15f, 0f), new Vector3(1f, 0.95f, 2f), hide, Quaternion.identity);
            // Patches, different on every cow.
            for (int i = 0; i < 3; i++)
            {
                float z = Mathf.Lerp(-0.7f, 0.7f, (float)rng.NextDouble());
                float side = rng.Next(2) == 0 ? -1f : 1f;
                Part(t, PrimitiveType.Cube, new Vector3(side * 0.3f, 1.25f + (float)rng.NextDouble() * 0.2f, z), new Vector3(0.45f, 0.5f, 0.6f + (float)rng.NextDouble() * 0.4f), patch, Quaternion.identity);
            }
            Part(t, PrimitiveType.Cube, new Vector3(0f, 0.62f, -0.45f), new Vector3(0.5f, 0.22f, 0.5f), pink, Quaternion.identity);       // udder
            Part(t, PrimitiveType.Cube, new Vector3(0f, 1.1f, -1.08f), new Vector3(0.1f, 0.75f, 0.1f), patch, Quaternion.Euler(-12f, 0f, 0f));  // tail
            cow.Head = new GameObject("Head").transform;
            cow.Head.SetParent(t, false);
            cow.Head.localPosition = new Vector3(0f, 1.45f, 1.05f);
            Part(cow.Head, PrimitiveType.Cube, new Vector3(0f, 0f, 0.3f), new Vector3(0.62f, 0.6f, 0.75f), hide, Quaternion.identity);
            Part(cow.Head, PrimitiveType.Cube, new Vector3(0f, -0.12f, 0.7f), new Vector3(0.5f, 0.32f, 0.12f), pink, Quaternion.identity);
            foreach (float x in new[] { -1f, 1f })
            {
                Part(cow.Head, PrimitiveType.Cube, new Vector3(x * 0.36f, 0.34f, 0.15f), new Vector3(0.12f, 0.3f, 0.12f), horn, Quaternion.Euler(0f, 0f, -x * 30f));
                Part(cow.Head, PrimitiveType.Cube, new Vector3(x * 0.42f, 0.12f, 0.1f), new Vector3(0.26f, 0.14f, 0.08f), patch, Quaternion.identity);     // ears
            }
            cow.Legs = new Transform[4];
            for (int i = 0; i < 4; i++)
            {
                var hip = new GameObject("Leg").transform;
                hip.SetParent(t, false);
                hip.localPosition = new Vector3(i % 2 == 0 ? -0.33f : 0.33f, 0.72f, i < 2 ? 0.72f : -0.72f);
                Part(hip, PrimitiveType.Cube, new Vector3(0f, -0.36f, 0f), new Vector3(0.22f, 0.72f, 0.22f), hide, Quaternion.identity);
                Part(hip, PrimitiveType.Cube, new Vector3(0f, -0.66f, 0f), new Vector3(0.24f, 0.14f, 0.24f), patch, Quaternion.identity);      // hoof
                cow.Legs[i] = hip;
            }
            cow.T = t;
        }

        static void Part(Transform parent, PrimitiveType type, Vector3 local, Vector3 size, Material mat, Quaternion rot)
        {
            var go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localRotation = rot;
            go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        static bool OnRoad(Herd h, Vector3 p) => Mathf.Abs(Vector3.Dot(p - h.At, h.Side)) < 8.6f;

        static bool AnyOnRoad(Herd h)
        {
            foreach (var c in h.Cows)
                if (OnRoad(h, c.T.position))
                    return true;
            return false;
        }

        /// <summary>Someone has sounded a horn at at. True if a herd on the road heard it and is trotting clear.</summary>
        public bool Honk(Vector3 at)
        {
            bool heard = false;
            foreach (var h in _herds)
                if (h.Moving && AnyOnRoad(h) && Vector3.Distance(h.At, at) < HonkRange)
                {
                    if (h.Trot <= 0f)
                        Sound.Play(Sfx.BoatHorn, h.At, 0.7f, 1.7f);       // (the nearest thing to a moo in the box)
                    h.Trot = TrotTime;
                    heard = true;
                }
            return heard;
        }

        /// <summary>For tests: the nearest herd to p sets off across the road now. Returns where its crossing is.</summary>
        public Vector3? DebugCrossNearest(Vector3 p)
        {
            Herd best = null;
            foreach (var h in _herds)
                if (!h.Moving && (best == null || (h.At - p).sqrMagnitude < (best.At - p).sqrMagnitude))
                    best = h;
            if (best == null)
                return null;
            best.Timer = 0f;
            return best.At;
        }

        public void Tick(float dt, PlayerCar car, IReadOnlyList<PoliceCar> police)
        {
            LetJumpersOver(car);
            foreach (var h in _herds)
            {
                h.Trot -= dt;
                if (!h.Moving)
                {
                    // Grazing: heads down, a slow chew.
                    foreach (var c in h.Cows)
                        c.Head.localRotation = Quaternion.Euler(38f + Mathf.Sin(Time.time * 2.2f + c.Step) * 6f, 0f, 0f);
                    if ((h.Timer -= dt) > 0f)
                        continue;
                    // Off they go, one after another.
                    h.Moving = true;
                    h.OnFarSide = !h.OnFarSide;
                    h.PaidThisCrossing = false;
                    h.HeldUp = 0f;
                    for (int i = 0; i < h.Cows.Count; i++)
                    {
                        h.Cows[i].Goal = h.OnFarSide ? h.Cows[i].Away : h.Cows[i].Home;
                        h.Cows[i].Delay = i * 1f + (float)h.Rng.NextDouble() * 0.8f;
                    }
                    continue;
                }
                float speed = h.Trot > 0f ? TrotSpeed : WalkSpeed;
                bool allThere = true;
                foreach (var c in h.Cows)
                {
                    if ((c.Delay -= dt * (h.Trot > 0f ? 4f : 1f)) > 0f)
                    {
                        allThere = false;
                        continue;
                    }
                    var to = c.Goal - c.T.position;
                    to.y = 0f;
                    float dist = to.magnitude;
                    if (dist < 0.15f)
                    {
                        foreach (var leg in c.Legs)
                            leg.localRotation = Quaternion.identity;
                        continue;
                    }
                    allThere = false;
                    var dir = to / dist;
                    c.T.position += dir * Mathf.Min(speed * dt, dist);
                    c.T.rotation = Quaternion.RotateTowards(c.T.rotation, Quaternion.LookRotation(dir), 240f * dt);
                    // Legs swing in diagonal pairs; the head nods along.
                    c.Step += speed * dt * 3.2f;
                    for (int i = 0; i < 4; i++)
                        c.Legs[i].localRotation = Quaternion.Euler(Mathf.Sin(c.Step + (i == 0 || i == 3 ? 0f : Mathf.PI)) * 24f, 0f, 0f);
                    c.Head.localRotation = Quaternion.Euler(8f + Mathf.Sin(c.Step * 2f) * 4f, 0f, 0f);
                }
                if (allThere)
                {
                    h.Moving = false;
                    h.Timer = Mathf.Lerp(MinGraze, MaxGraze, (float)h.Rng.NextDouble());
                    continue;
                }
                // Police stuck behind the herd: a second and a half of standing still next to cows on the road.
                if (h.PaidThisCrossing || police == null || !AnyOnRoad(h))
                    continue;
                bool stuck = false;
                foreach (var cop in police)
                {
                    if (cop == null || cop.Flies || cop.IsWrecked || cop.Speed > 2.5f || !OnRoad(h, cop.transform.position)
                        || Mathf.Abs(Vector3.Dot(cop.transform.position - h.At, h.Along)) > 14f)
                        continue;
                    // (Stopped for the player - an arrest - is not stopped for the cows.)
                    if (car != null && Vector3.Distance(cop.transform.position, car.transform.position) < 7f)
                        continue;
                    // A cow has to be right in front of it.
                    foreach (var c in h.Cows)
                    {
                        var to = c.T.position - cop.transform.position;
                        to.y = 0f;
                        if (to.sqrMagnitude < 6f * 6f && Vector3.Dot(to, cop.transform.forward) > 0f)
                        {
                            stuck = true;
                            break;
                        }
                    }
                }
                h.HeldUp = stuck ? h.HeldUp + dt : 0f;
                if (h.HeldUp > 1.5f)
                {
                    h.PaidThisCrossing = true;
                    HeldUpPolice?.Invoke();
                }
            }
        }
    }
}
