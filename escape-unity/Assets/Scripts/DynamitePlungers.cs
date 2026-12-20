using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Blasting sites on the desert roads: a stack of boulders wired with dynamite beside the road, and a
    /// striped pressure plate in the road a little way either side of it. Drive over a plate on your way
    /// PAST the rocks (never towards them) and the charge goes: the boulders come down across the whole
    /// road behind you, a solid wall for twenty seconds. Police caught under it are flung; the rest have
    /// to wait. Then the rubble is cleared and, a minute later, the stack is rebuilt. Seeded.
    /// </summary>
    public class DynamitePlungers : MonoBehaviour
    {
        public const int Sites = 2, BlastBonus = 100, CaughtBonus = 50;
        public const float PlateOut = 16f, WallTime = 20f, RearmTime = 60f, MinSpeed = 6f, MinApart = 220f;
        const float StackOut = 11.5f, HalfRoad = 8.6f, FallTime = 0.55f, PlateHalf = 2.2f;

        enum Phase { Armed, Falling, Wall, Clearing, Spent }

        class Rock
        {
            public Transform T;
            public Vector3 Stacked, Fallen;
            public Quaternion StackedRot, FallenRot;
            public float Size, Arc;
        }

        class Site
        {
            public Vector3 At, Along, Side;         // the middle of the road beside the stack; the way the road runs; towards the stack
            public readonly List<Rock> Rocks = new();
            public readonly List<Transform> Sticks = new();
            public BoxCollider Wall;
            public Phase Phase;
            public float Timer;
        }

        readonly List<Site> _sites = new();

        public IEnumerable<Vector3> Positions { get { foreach (var s in _sites) yield return s.At; } }
        public int Count => _sites.Count;
        public int Blasts { get; private set; }
        /// <summary>How many walls are standing right now.</summary>
        public int WallsUp { get { int n = 0; foreach (var s in _sites) if (s.Phase is Phase.Wall or Phase.Falling) n++; return n; } }

        /// <summary>The rocks the player set off have landed (how many police cars were under them).</summary>
        public event System.Action<int> Blown;

        /// <summary>
        /// Where the sites go: the middle tile of a straight desert road with open desert on both sides (so both
        /// plates sit on straight road too), far from the start, each other and everything in avoid. Seeded.
        /// </summary>
        public static List<(Vector3 at, Vector3 along, Vector3 side)> Place(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid)
        {
            var rng = new System.Random(seed ^ 0x0D1A4317);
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
                    var step = eastWest ? Vector2Int.right : Vector2Int.up;
                    if (world.TileAt(t) != Tile.Road || world.TileAt(t + step) != Tile.Road || world.TileAt(t - step) != Tile.Road
                        || world.IsBridge(t) || world.IsBridge(t + step) || world.IsBridge(t - step))
                        continue;
                    var c = World.TileCenter(t);
                    var across = eastWest ? Vector3.forward : Vector3.right;
                    if (world.DistrictAt(c + across * 20f) != District.Desert || world.DistrictAt(c - across * 20f) != District.Desert
                        || world.IsAirport(c + across * 20f) || world.IsAirport(c - across * 20f)
                        || world.NearRail(c, 24f) || world.IsWater(c, 24f) || Vector3.Distance(c, start) < 120f
                        || keep.Exists(k => Vector3.Distance(new Vector3(k.x, 0f, k.z), c) < 60f))
                        continue;
                    tiles.Add(t);
                }
            for (int i = tiles.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (tiles[i], tiles[j]) = (tiles[j], tiles[i]);
            }
            var spots = new List<(Vector3, Vector3, Vector3)>();
            foreach (var t in tiles)
            {
                if (spots.Count >= Sites)
                    break;
                var c = World.TileCenter(t);
                bool eastWest = t.y % World.Block == 0;
                var across = (eastWest ? Vector3.forward : Vector3.right) * (rng.Next(2) == 0 ? -1f : 1f);
                if (spots.Exists(s => Vector3.Distance(s.Item1, c) < MinApart) || World.IsBlocked(c + across * StackOut, 4f))
                    continue;
                spots.Add((c, eastWest ? Vector3.right : Vector3.forward, across));
            }
            return spots;
        }

        static DynamitePlungers _live;

        /// <summary>For the traffic: is there rubble (or rocks on their way down) across the road just ahead?</summary>
        public static bool ShouldStop(Vector3 pos, Vector3 forward)
        {
            if (_live == null)
                return false;
            foreach (var s in _live._sites)
            {
                if (s.Phase is not (Phase.Falling or Phase.Wall) || Mathf.Abs(Vector3.Dot(forward, s.Along)) < 0.7f
                    || Mathf.Abs(Vector3.Dot(pos - s.At, s.Side)) > HalfRoad)
                    continue;
                float ahead = Vector3.Dot(s.At - pos, forward);
                if (ahead > 1f && ahead < 19f)
                    return true;
            }
            return false;
        }

        void OnDestroy()
        {
            if (_live == this)
                _live = null;
        }

        static readonly Collider[] Under = new Collider[16];

        /// <summary>
        /// The rocks have landed: anything on wheels where the rubble now lies is shoved clear along the road, to
        /// whichever side it was already on (police are flung and counted). Only then does the rubble become solid.
        /// </summary>
        int ClearTheRoad(Site s)
        {
            int caught = 0;
            var seen = new HashSet<Rigidbody>();
            int n = Physics.OverlapBoxNonAlloc(s.At + Vector3.up, new Vector3(HalfRoad + 0.3f, 1.5f, 3.6f), Under, Quaternion.LookRotation(s.Along), Layers.CarMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var body = Under[i].attachedRigidbody;
                if (body == null || !seen.Add(body))
                    continue;
                var rel = body.position - s.At;
                float along = Vector3.Dot(rel, s.Along), sign = along >= 0f ? 1f : -1f;
                // How far out its middle has to be for the whole of it to be clear of the rubble (1.3 m half-thickness):
                // its own half-length along the road, from its colliders. Only ever pushed outwards, and one that is
                // already clear is left alone (and is not "under the rocks").
                float half = 0f;
                foreach (var col in body.GetComponentsInChildren<Collider>())
                {
                    var e = col.bounds.extents;
                    half = Mathf.Max(half, Mathf.Abs(s.Along.x) * e.x + Mathf.Abs(s.Along.z) * e.z);
                }
                float need = 1.3f + half + 0.25f;
                if (Mathf.Abs(along) >= need)
                    continue;
                body.position += s.Along * (sign * need - along);
                if (body.TryGetComponent(out PoliceCar cop) && !cop.Flies && !cop.IsWrecked)
                {
                    cop.Knock(s.Along * (sign * 12f) - s.Side * 3f, 2f);
                    caught++;
                }
                else if (!body.isKinematic)
                    body.linearVelocity = s.Along * (sign * 6f);
            }
            return caught;
        }

        public void Init(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid)
        {
            _live = this;
            int n = 0;
            foreach (var (at, along, side) in Place(world, seed, start, avoid))
            {
                var rng = new System.Random(seed * 13 + n++);
                var site = new Site { At = at, Along = along, Side = side };
                world.ClearScenery(at + side * StackOut, 6f);
                Build(site, rng);
                _sites.Add(site);
            }
        }

        void Build(Site s, System.Random rng)
        {
            var root = new GameObject("BlastSite").transform;
            root.SetParent(transform, false);
            root.position = s.At;
            var greys = new[] { Palette.Hex("8C7B66"), Palette.Hex("7A6A58"), Palette.Hex("9A8A72"), Palette.Hex("6E6052") };
            var stack = s.At + s.Side * StackOut;
            // Nine boulders: stacked three high beside the road now; when the charge goes they land in a line across it.
            for (int i = 0; i < 9; i++)
            {
                float size = Mathf.Lerp(2.3f, 3.3f, (float)rng.NextDouble());
                var go = GameObject.CreatePrimitive(i % 3 == 0 ? PrimitiveType.Sphere : PrimitiveType.Cube);
                Destroy(go.GetComponent<Collider>());
                go.transform.SetParent(root, false);
                go.transform.localScale = new Vector3(size, size * 0.8f, size * 0.9f);
                go.GetComponent<MeshRenderer>().sharedMaterial = Materials.For(greys[i % greys.Length]);
                int layer = i / 4, slot = i % 4;
                var rock = new Rock
                {
                    T = go.transform,
                    Size = size,
                    Stacked = stack + s.Along * ((slot - 1.5f) * 1.7f * (layer == 2 ? 0.3f : 1f)) + s.Side * (((float)rng.NextDouble() - 0.5f) * 1.6f) + Vector3.up * (0.9f + layer * 1.5f),
                    StackedRot = Quaternion.Euler((float)rng.NextDouble() * 360f, (float)rng.NextDouble() * 360f, (float)rng.NextDouble() * 360f),
                    // Across the road from one shoulder to the other, a little ragged.
                    Fallen = s.At + s.Side * Mathf.Lerp(HalfRoad - 0.6f, -HalfRoad + 0.6f, i / 8f) + s.Along * (((float)rng.NextDouble() - 0.5f) * 1.2f) + Vector3.up * (size * 0.33f),
                    FallenRot = Quaternion.Euler((float)rng.NextDouble() * 360f, (float)rng.NextDouble() * 360f, (float)rng.NextDouble() * 360f),
                    Arc = Mathf.Lerp(3f, 7f, (float)rng.NextDouble()),
                };
                s.Rocks.Add(rock);
            }
            // Dynamite strapped to the front of the stack.
            var red = Materials.For(Palette.Hex("D8322A"));
            for (int i = 0; i < 4; i++)
            {
                var stick = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Destroy(stick.GetComponent<Collider>());
                stick.transform.SetParent(root, false);
                stick.transform.position = stack - s.Side * 2.3f + s.Along * ((i - 1.5f) * 0.45f) + Vector3.up * 1.1f;
                stick.transform.localScale = new Vector3(0.32f, 0.6f, 0.32f);
                stick.GetComponent<MeshRenderer>().sharedMaterial = red;
                s.Sticks.Add(stick.transform);
            }
            // The wall the rubble makes (off until it has landed).
            var wall = new GameObject("Rubble");
            wall.transform.SetParent(root, false);
            wall.transform.SetPositionAndRotation(s.At, Quaternion.LookRotation(s.Along));
            wall.layer = World.WallLayer;
            s.Wall = wall.AddComponent<BoxCollider>();
            s.Wall.center = new Vector3(0f, 1.1f, 0f);
            s.Wall.size = new Vector3(HalfRoad * 2f + 0.6f, 2.2f, 2.6f);
            s.Wall.enabled = false;
            // A pressure plate in the road each side, hazard-striped, with a wire back to the stack and a warning sign.
            var yellow = Materials.For(Palette.Hex("F2C230"));
            var black = Materials.For(Palette.Hex("1D1F26"));
            foreach (float e in new[] { -1f, 1f })
            {
                var plate = s.At + s.Along * (e * PlateOut);
                Part(root, PrimitiveType.Cube, plate + Vector3.up * 0.05f, new Vector3(PlateHalf * 2f, 0.06f, PlateHalf * 2f), yellow, Quaternion.LookRotation(s.Along));
                for (int k = -1; k <= 1; k++)
                    Part(root, PrimitiveType.Cube, plate + Vector3.up * 0.07f + s.Along * (k * 1.3f), new Vector3(PlateHalf * 2f, 0.05f, 0.45f), black, Quaternion.LookRotation(s.Along) * Quaternion.Euler(0f, 35f, 0f));
                var wireFrom = plate + s.Side * PlateHalf;
                var wireTo = stack - s.Side * 2.5f;
                var mid = (wireFrom + wireTo) * 0.5f;
                Part(root, PrimitiveType.Cube, mid + Vector3.up * 0.04f, new Vector3(0.12f, 0.05f, Vector3.Distance(wireFrom, wireTo)), black, Quaternion.LookRotation(wireTo - wireFrom));
                // DANGER sign on the shoulder before each plate.
                var post = s.At + s.Along * (e * (PlateOut + 7f)) - s.Side * (HalfRoad + 0.4f);
                Part(root, PrimitiveType.Cube, post + Vector3.up * 1.3f, new Vector3(0.14f, 2.6f, 0.14f), Materials.For(Palette.Hex("8A8F98")), Quaternion.identity);
                Part(root, PrimitiveType.Cube, post + Vector3.up * 2.9f, new Vector3(1.5f, 1.5f, 0.08f), red, Quaternion.LookRotation(s.Along) * Quaternion.Euler(0f, 0f, 45f));
                Part(root, PrimitiveType.Cube, post + Vector3.up * 2.9f - s.Along * (e * 0.06f), new Vector3(0.22f, 0.8f, 0.04f), Materials.For(Palette.White), Quaternion.LookRotation(s.Along));
            }
            Stack(s);
        }

        static void Part(Transform parent, PrimitiveType type, Vector3 world, Vector3 size, Material mat, Quaternion rot)
        {
            var go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(world, rot);
            go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        /// <summary>The boulders back in their stack, the dynamite back on it: armed.</summary>
        static void Stack(Site s)
        {
            foreach (var r in s.Rocks)
            {
                r.T.gameObject.SetActive(true);
                r.T.SetPositionAndRotation(r.Stacked, r.StackedRot);
                r.T.localScale = new Vector3(r.Size, r.Size * 0.8f, r.Size * 0.9f);
            }
            foreach (var stick in s.Sticks)
                stick.gameObject.SetActive(true);
            s.Wall.enabled = false;
            s.Phase = Phase.Armed;
        }

        /// <summary>For tests: site i goes off now, as if the player had crossed a plate.</summary>
        public void DebugBlow(int i)
        {
            if (i >= 0 && i < _sites.Count && _sites[i].Phase == Phase.Armed)
                Blow(_sites[i]);
        }

        void Blow(Site s)
        {
            s.Phase = Phase.Falling;
            s.Timer = FallTime;
            Blasts++;
            foreach (var stick in s.Sticks)
                stick.gameObject.SetActive(false);
            var stack = s.At + s.Side * StackOut;
            Effects.Fire(stack + Vector3.up * 1.5f, -s.Side * 8f + Vector3.up * 5f, 18, 1.6f);
            for (int i = 0; i < 8; i++)
                Effects.DamageSmoke(Vector3.Lerp(stack, s.At - s.Side * HalfRoad, i / 7f) + Vector3.up * 1.2f, 3);
            Effects.Debris(stack + Vector3.up * 2f, Palette.Hex("8C7B66"), 24, -s.Side * 9f + Vector3.up * 7f);
            Effects.Shake(1f);
            Sound.Play(Sfx.Explosion, s.At, 1f, 0.7f);
        }

        public void Tick(float dt, PlayerCar car, IReadOnlyList<PoliceCar> police)
        {
            foreach (var s in _sites)
            {
                switch (s.Phase)
                {
                    case Phase.Armed:
                    {
                        // On a plate, at speed, and heading AWAY from the stack: the rocks come down behind, never in front.
                        if (car == null || car.Flying || car.Hidden || car.IsBoatHull || car.Altitude > 1f || car.Speed < MinSpeed)
                            break;
                        var rel = car.transform.position - s.At;
                        float along = Vector3.Dot(rel, s.Along), across = Vector3.Dot(rel, s.Side);
                        if (Mathf.Abs(Mathf.Abs(along) - PlateOut) > PlateHalf || Mathf.Abs(across) > PlateHalf)
                            break;
                        if (Vector3.Dot(car.Velocity, s.Along) * along <= 0f)
                            break;                                  // coming towards the rocks: this plate does nothing yet
                        Blow(s);
                        break;
                    }

                    case Phase.Falling:
                    {
                        s.Timer -= dt;
                        float k = 1f - Mathf.Clamp01(s.Timer / FallTime);
                        foreach (var r in s.Rocks)
                        {
                            var p = Vector3.Lerp(r.Stacked, r.Fallen, k);
                            p.y += 4f * k * (1f - k) * r.Arc;
                            r.T.SetPositionAndRotation(p, Quaternion.Slerp(r.StackedRot, r.FallenRot, k));
                        }
                        if (s.Timer <= 0f)
                        {
                            s.Phase = Phase.Wall;
                            s.Timer = WallTime;
                            int caught = ClearTheRoad(s);
                            s.Wall.enabled = true;
                            Blown?.Invoke(caught);
                            Effects.Shake(0.5f);
                            Sound.Play(Sfx.ImpactHeavy, s.At, 1f, 0.6f);
                            for (int i = 0; i < 5; i++)
                                Effects.Dust(s.At + s.Side * Mathf.Lerp(-HalfRoad, HalfRoad, i / 4f), Vector3.up);
                        }
                        break;
                    }

                    case Phase.Wall:
                        if ((s.Timer -= dt) <= 0f)
                        {
                            s.Phase = Phase.Clearing;
                            s.Timer = 1f;
                            s.Wall.enabled = false;
                        }
                        break;

                    case Phase.Clearing:
                    {
                        // The rubble crumbles away.
                        s.Timer -= dt;
                        float k = Mathf.Clamp01(s.Timer);
                        foreach (var r in s.Rocks)
                            r.T.localScale = new Vector3(r.Size, r.Size * 0.8f, r.Size * 0.9f) * k;
                        if (s.Timer <= 0f)
                        {
                            foreach (var r in s.Rocks)
                                r.T.gameObject.SetActive(false);
                            s.Phase = Phase.Spent;
                            s.Timer = RearmTime;
                        }
                        break;
                    }

                    case Phase.Spent:
                        // Rebuilt after a while, when the player is not there to see the stack pop back.
                        s.Timer -= dt;
                        if (s.Timer <= 0f && (car == null || Vector3.Distance(car.transform.position, s.At) > 70f))
                            Stack(s);
                        break;
                }
            }
        }
    }
}
