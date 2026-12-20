using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Beehives at the edge of the farm fields: three white box hives in a row on the verge. Clip one and
    /// it goes over and the swarm comes out. Bees do not care for sirens: the swarm makes for the nearest
    /// police car and stays on it for a few seconds, and a driver with a car full of bees swerves all over
    /// the road. With no police about, the swarm hangs over its hive for a while and then drifts off.
    /// The bees never touch the player. Where the hives stand comes from the map's seed.
    /// </summary>
    public class Beehives : MonoBehaviour
    {
        public const int Clusters = 5, PerCluster = 3, StingBonus = 75;
        public const float MinApart = 110f, SwarmRange = 70f, SwarmSpeed = 17f, StingTime = 6f, WaitTime = 9f, MinSpeed = 4f;
        const float VergeOut = 9.6f, Reach = 1.9f, BeesPerSwarm = 22;

        class Hive
        {
            public Transform T;
            public Vector3 At;
            public bool Down;
        }

        class Swarm
        {
            public Transform T;
            public readonly List<Transform> Bees = new();
            public PoliceCar On;                // the car it is after, or on
            public float Life, Sting, Swerve;
            public bool Stinging, Paid;
        }

        readonly List<Hive> _hives = new();
        readonly List<Swarm> _swarms = new();
        Material _beeMat, _stripeMat;

        public int Total => _hives.Count;
        public int Standing { get { int n = 0; foreach (var h in _hives) if (!h.Down) n++; return n; } }
        public int Swarms => _swarms.Count;
        public IEnumerable<Vector3> Positions { get { foreach (var h in _hives) yield return h.At; } }

        /// <summary>The player has knocked a hive over.</summary>
        public event System.Action Released;
        /// <summary>A swarm has reached a police car (once per swarm).</summary>
        public event System.Action<PoliceCar> Stung;

        /// <summary>
        /// Where the clusters stand: on the verge of a farm field beside the middle tile of a straight road, far from the
        /// start, each other and everything in avoid. at: the middle hive. toRoad: from there towards the road. Seeded.
        /// </summary>
        public static List<(Vector3 at, Vector3 toRoad)> Place(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid)
        {
            var rng = new System.Random(seed ^ 0x0BEE5A11);
            var keep = new List<Vector3>();
            if (avoid != null)
                keep.AddRange(avoid);
            var tiles = new List<Vector2Int>();
            for (int y = 2; y < World.MapTiles - 2; y++)
                for (int x = 2; x < World.MapTiles - 2; x++)
                {
                    bool eastWest = y % World.Block == 0, northSouth = x % World.Block == 0;
                    if (eastWest == northSouth || world.TileAt(new Vector2Int(x, y)) != Tile.Road || world.IsBridge(new Vector2Int(x, y)))
                        continue;
                    var c = World.TileCenter(new Vector2Int(x, y));
                    if (world.NearRail(c, 16f) || world.IsWater(c, 16f) || Vector3.Distance(c, start) < 90f
                        || keep.Exists(k => Vector3.Distance(new Vector3(k.x, 0f, k.z), c) < 50f))
                        continue;
                    tiles.Add(new Vector2Int(x, y));
                }
            for (int i = tiles.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (tiles[i], tiles[j]) = (tiles[j], tiles[i]);
            }
            var spots = new List<(Vector3, Vector3)>();
            foreach (var t in tiles)
            {
                if (spots.Count >= Clusters)
                    break;
                var c = World.TileCenter(t);
                bool eastWest = t.y % World.Block == 0;
                var side = (eastWest ? Vector3.forward : Vector3.right) * (rng.Next(2) == 0 ? -1f : 1f);
                var at = c + side * VergeOut;
                if (world.DistrictAt(c + side * 20f) != District.Farm || World.IsBlocked(at, 2.4f) || spots.Exists(s => Vector3.Distance(s.Item1, at) < MinApart))
                    continue;
                spots.Add((at, -side));
            }
            return spots;
        }

        public void Init(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid)
        {
            var white = Materials.For(Palette.Hex("F4F1E6"));
            var roof = Materials.For(Palette.Hex("8A8F98"));
            var dark = Materials.For(Palette.Hex("2A2C33"));
            foreach (var (at, toRoad) in Place(world, seed, start, avoid))
            {
                world.ClearScenery(at, 4.5f);
                var along = Vector3.Cross(Vector3.up, toRoad);
                for (int i = 0; i < PerCluster; i++)
                {
                    var p = at + along * ((i - 1) * 1.7f);
                    var root = new GameObject("Beehive").transform;
                    root.SetParent(transform, false);
                    root.SetPositionAndRotation(p + Vector3.up * 0.15f, Quaternion.LookRotation(toRoad));
                    // Two stacked boxes on little legs, a sloping lid, a dark slot for the bees.
                    Part(root, new Vector3(0f, 0.55f, 0f), new Vector3(1f, 0.55f, 1f), white);
                    Part(root, new Vector3(0f, 1.12f, 0f), new Vector3(1f, 0.55f, 1f), white);
                    Part(root, new Vector3(0f, 1.5f, 0f), new Vector3(1.2f, 0.16f, 1.2f), roof);
                    Part(root, new Vector3(0f, 0.36f, 0.51f), new Vector3(0.5f, 0.08f, 0.04f), dark);
                    foreach (float x in new[] { -1f, 1f })
                        foreach (float z in new[] { -1f, 1f })
                            Part(root, new Vector3(x * 0.4f, 0.13f, z * 0.4f), new Vector3(0.12f, 0.26f, 0.12f), dark);
                    _hives.Add(new Hive { T = root, At = p });
                }
            }
        }

        static Transform Part(Transform parent, Vector3 local, Vector3 size, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go.transform;
        }

        /// <summary>For tests: where the nearest standing hive to p is.</summary>
        public Vector3? NearestStanding(Vector3 p)
        {
            Hive best = null;
            foreach (var h in _hives)
                if (!h.Down && (best == null || (h.At - p).sqrMagnitude < (best.At - p).sqrMagnitude))
                    best = h;
            return best?.At;
        }

        void Release(Hive hive, Vector3 push)
        {
            hive.Down = true;
            push.y = 0f;
            var over = push.sqrMagnitude > 0.1f ? push.normalized : hive.T.forward;
            hive.T.rotation = Quaternion.LookRotation(over) * Quaternion.Euler(86f, 0f, 0f);
            hive.T.position = hive.At + over * 0.6f + Vector3.up * 0.55f;
            Effects.Debris(hive.At + Vector3.up, Palette.Hex("F4F1E6"), 8, over * 3f + Vector3.up * 4f);
            Sound.Play(Sfx.Thud, hive.At, 0.8f, 1.1f);
            // The swarm: a ball of bees over the wreck of the hive.
            _beeMat ??= Materials.Emissive(Palette.Hex("FFD23A"), 1.2f);
            _stripeMat ??= Materials.For(Palette.Hex("1D1F26"));
            var swarm = new Swarm { T = new GameObject("Swarm").transform, Life = WaitTime };
            swarm.T.SetParent(transform, false);
            swarm.T.position = hive.At + Vector3.up * 1.6f;
            for (int i = 0; i < BeesPerSwarm; i++)
            {
                var bee = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Destroy(bee.GetComponent<Collider>());
                bee.transform.SetParent(swarm.T, false);
                bee.transform.localScale = Vector3.one * 0.45f;     // (drawn large: a real bee is nothing from up here)
                var r = bee.GetComponent<MeshRenderer>();
                r.sharedMaterial = i % 4 == 0 ? _stripeMat : _beeMat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                swarm.Bees.Add(bee.transform);
            }
            _swarms.Add(swarm);
            Released?.Invoke();
        }

        public void Tick(float dt, PlayerCar car, IReadOnlyList<PoliceCar> police)
        {
            foreach (var h in _hives)
            {
                if (h.Down || car == null || car.Flying || car.Hidden || car.IsBoatHull || car.Altitude > 1.2f || car.Speed < MinSpeed)
                    continue;
                float dx = h.At.x - car.transform.position.x, dz = h.At.z - car.transform.position.z;
                if (dx * dx + dz * dz < Reach * Reach)
                    Release(h, car.Velocity);
            }
            for (int i = _swarms.Count - 1; i >= 0; i--)
            {
                var s = _swarms[i];
                // The bees themselves: each on its own little orbit round the middle of the swarm.
                float t = Time.time;
                for (int b = 0; b < s.Bees.Count; b++)
                {
                    float a = t * (3f + b % 5) + b * 1.7f, r = 0.8f + (b % 7) * 0.26f;
                    s.Bees[b].localPosition = new Vector3(Mathf.Sin(a) * r, Mathf.Sin(a * 1.3f + b) * 1f, Mathf.Cos(a * 0.9f) * r);
                }
                if (s.Stinging)
                {
                    // On the car: it goes where the car goes, and the driver cannot keep a straight line.
                    if (s.On == null || s.On.IsWrecked || (s.Sting -= dt) <= 0f)
                    {
                        Disperse(i);
                        continue;
                    }
                    s.T.position = s.On.transform.position + Vector3.up * 1.4f;
                    if ((s.Swerve -= dt) <= 0f)
                    {
                        s.Swerve = 1.1f;
                        s.On.Knock(s.On.transform.right * Random.Range(-5f, 5f), 0f);
                    }
                    continue;
                }
                // Looking for a police car: the nearest within range.
                // (Chosen afresh every time: a car that outruns them is dropped for one that comes nearer. Boats and
                // helicopters are left alone - a swarm does nothing to them.)
                {
                    s.On = null;
                    float best = SwarmRange * SwarmRange;
                    if (police != null)
                        foreach (var cop in police)
                        {
                            if (cop == null || cop.Flies || cop.IsBoat || cop.IsWrecked)
                                continue;
                            float d = (cop.transform.position - s.T.position).sqrMagnitude;
                            if (d < best)
                            {
                                best = d;
                                s.On = cop;
                            }
                        }
                }
                if (s.On == null)
                {
                    // Nobody to go for: they hang about for a while, then they are gone.
                    if ((s.Life -= dt) <= 0f)
                        Disperse(i);
                    continue;
                }
                var goal = s.On.transform.position + Vector3.up * 1.4f;
                s.T.position = Vector3.MoveTowards(s.T.position, goal, SwarmSpeed * dt);
                if ((s.T.position - goal).sqrMagnitude < 2.2f * 2.2f)
                {
                    s.Stinging = true;
                    s.Sting = StingTime;
                    s.Swerve = 0f;
                    if (!s.Paid)
                    {
                        s.Paid = true;
                        Stung?.Invoke(s.On);
                    }
                }
                else if ((s.Life -= dt * 0.35f) <= 0f)
                    Disperse(i);                    // (a car they can never catch: they give up in the end)
            }
        }

        void Disperse(int i)
        {
            Destroy(_swarms[i].T.gameObject);
            _swarms.RemoveAt(i);
        }
    }
}
