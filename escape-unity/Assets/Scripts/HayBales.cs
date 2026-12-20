using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Round hay bales on the verges of the farm roads. Knock one with the car and it rolls off the way the
    /// car was going, a little faster than the car, slowing as it goes - a bowling ball as tall as the car.
    /// A police car it meets while it is still rolling fast is bowled aside; one that drives into a slow or
    /// stopped bale gets a windscreen full of straw. Walls, traffic and water are the end of a bale (a new
    /// one is put out later). Nothing here is a physics body: the bale is moved by this script, and it never
    /// hurts the player. Where the bales stand comes from the map seed.
    /// </summary>
    public class HayBales : MonoBehaviour
    {
        public const int Count = 6, KickBonus = 15, StrikeBonus = 75, StrawBonus = 40;
        public const float MinApart = 110f, Radius = 1.4f, Width = 2.4f, Verge = 9.8f, Decel = 4f, MinKick = 10f, MaxKick = 34f, StrikeSpeed = 8f, KickSpeed = 4f;

        static readonly Color Straw = Palette.Hex("E3C25A"), Dark = Palette.Hex("A9862F");

        class Bale
        {
            public Vector3 Home, HomeDir, Pos, Dir;
            public float Speed, Angle, Timer, Idle;
            public bool Gone, Kicked;
            public Transform Root, Roll;
            public readonly HashSet<int> Bowled = new();
        }

        readonly List<Bale> _bales = new();
        static readonly Collider[] Hits = new Collider[12];
        World _world;

        public int Total => _bales.Count;
        public int Kicks { get; private set; }
        public int Strikes { get; private set; }
        public IEnumerable<Vector3> Positions { get { foreach (var b in _bales) yield return b.Home; } }
        public Vector3 Home(int i) => _bales[i].Home;
        public Vector3 HomeDirection(int i) => _bales[i].HomeDir;
        public Vector3 Position(int i) => _bales[i].Pos;
        public float Speed(int i) => _bales[i].Speed;
        public bool Gone(int i) => _bales[i].Gone;

        /// <summary>The player has knocked a bale (true: for the first time since it was put out - the knock that pays).</summary>
        public event System.Action<bool> Kicked;
        /// <summary>A bale the player set rolling has met a police car (true: bowled aside; false: a faceful of straw).</summary>
        public event System.Action<PoliceCar, bool> Strike;

        /// <summary>How far a bale knocked at this speed rolls before it stops by itself.</summary>
        public static float RollDistance(float speed) => speed * speed / (2f * Decel);

        /// <summary>How fast a bale leaves a car going this fast.</summary>
        public static float KickFor(float carSpeed) => Mathf.Clamp(carSpeed + 5f, MinKick, MaxKick);

        /// <summary>
        /// Where the bales stand: on the verge of a straight farm road (farmland on that side, not a bridge, not by
        /// the railway or water), clear ground, far from the start, from each other and from everything in avoid.
        /// along: the way the road runs (the way the bale is set to roll). Seeded.
        /// </summary>
        public static List<(Vector3 at, Vector3 along)> Place(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid)
        {
            var rng = new System.Random(seed ^ 0x4A1BA1E);
            var keep = new List<Vector3>();
            if (avoid != null)
                keep.AddRange(avoid);
            var spots = new List<(Vector3, Vector3)>();
            var tiles = new List<Vector2Int>();
            for (int y = 2; y < World.MapTiles - 2; y++)
                for (int x = 2; x < World.MapTiles - 2; x++)
                {
                    bool eastWest = y % World.Block == 0, northSouth = x % World.Block == 0;
                    var t = new Vector2Int(x, y);
                    if (eastWest == northSouth || world.TileAt(t) != Tile.Road || world.IsBridge(t))
                        continue;
                    tiles.Add(t);
                }
            for (int i = tiles.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (tiles[i], tiles[j]) = (tiles[j], tiles[i]);
            }
            foreach (var t in tiles)
            {
                if (spots.Count >= Count)
                    break;
                bool eastWest = t.y % World.Block == 0;
                var c = World.TileCenter(t);
                var side = (eastWest ? Vector3.forward : Vector3.right) * (rng.Next(2) == 0 ? -1f : 1f);
                var at = c + side * Verge;
                if (world.DistrictAt(c + side * 20f) != District.Farm || world.NearRail(at, 14f) || world.IsWater(at, 10f) || Vector3.Distance(at, start) < 100f
                    || World.IsBlocked(at, Radius + 1.2f)
                    || keep.Exists(k => Vector3.Distance(new Vector3(k.x, 0f, k.z), at) < 36f)
                    || spots.Exists(s => Vector3.Distance(s.Item1, at) < MinApart))
                    continue;
                spots.Add((at, (eastWest ? Vector3.right : Vector3.forward) * (rng.Next(2) == 0 ? -1f : 1f)));
            }
            return spots;
        }

        public void Init(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid)
        {
            _world = world;
            var straw = Materials.For(Straw);
            var dark = Materials.For(Dark);
            foreach (var (at, along) in Place(world, seed, start, avoid))
            {
                world.ClearScenery(at, Radius + 1.5f);
                var b = new Bale { Home = at, HomeDir = along, Pos = at, Dir = along };
                b.Root = new GameObject("HayBale").transform;
                b.Root.SetParent(transform, false);
                b.Roll = new GameObject("Roll").transform;
                b.Roll.SetParent(b.Root, false);
                b.Roll.localPosition = Vector3.up * Radius;
                // The bale: a fat roll of straw lying on its side (its axis across the way it rolls), two bands of twine,
                // a darker spiral end each side, and three seams along it so that it can be seen to turn.
                Part(b.Roll, PrimitiveType.Cylinder, Vector3.zero, new Vector3(Radius * 2f, Width * 0.5f, Radius * 2f), straw, Quaternion.Euler(0f, 0f, 90f));
                foreach (float x in new[] { -0.5f, 0.5f })
                    Part(b.Roll, PrimitiveType.Cylinder, new Vector3(x, 0f, 0f), new Vector3(Radius * 2f + 0.06f, 0.05f, Radius * 2f + 0.06f), dark, Quaternion.Euler(0f, 0f, 90f));
                foreach (float x in new[] { -1f, 1f })
                {
                    Part(b.Roll, PrimitiveType.Cylinder, new Vector3(x * (Width * 0.5f + 0.01f), 0f, 0f), new Vector3(Radius * 1.3f, 0.01f, Radius * 1.3f), dark, Quaternion.Euler(0f, 0f, 90f));
                    Part(b.Roll, PrimitiveType.Cylinder, new Vector3(x * (Width * 0.5f + 0.02f), 0.2f, 0.1f), new Vector3(Radius * 0.6f, 0.01f, Radius * 0.6f), straw, Quaternion.Euler(0f, 0f, 90f));
                }
                for (int k = 0; k < 3; k++)
                {
                    var q = Quaternion.Euler(k * 120f, 0f, 0f);
                    Part(b.Roll, PrimitiveType.Cube, q * (Vector3.up * Radius), new Vector3(Width, 0.08f, 0.3f), dark, q);
                }
                _bales.Add(b);
                Show(b);
            }
        }

        static void Part(Transform parent, PrimitiveType type, Vector3 local, Vector3 size, Material mat, Quaternion rot)
        {
            var go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localRotation = rot;
            go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        static void Show(Bale b)
        {
            b.Root.SetPositionAndRotation(b.Pos, Quaternion.LookRotation(b.Dir));
            b.Roll.localRotation = Quaternion.Euler(b.Angle, 0f, 0f);
        }

        void Burst(Bale b, Vector3 velocity)
        {
            Effects.Debris(b.Pos + Vector3.up * Radius, Straw, 14, velocity);
            Effects.Dust(b.Pos, velocity);
            Effects.Dust(b.Pos + Vector3.up, Vector3.up * 2f);
            Sound.Play(Sfx.Thud, b.Pos, 0.7f, 0.8f);
            Remove(b);
        }

        static void Remove(Bale b)
        {
            b.Gone = true;
            b.Speed = 0f;
            b.Timer = 60f;
            b.Root.gameObject.SetActive(false);
        }

        static void SendHome(Bale b)
        {
            b.Gone = b.Kicked = false;
            b.Pos = b.Home;
            b.Dir = b.HomeDir;
            b.Speed = b.Idle = 0f;
            b.Bowled.Clear();
            b.Root.gameObject.SetActive(true);
            Show(b);
        }

        /// <summary>where: where the player is, in a car or on foot (so that nothing is put back while they stand and watch).</summary>
        public void Tick(float dt, PlayerCar car, Vector3? where)
        {
            foreach (var b in _bales)
            {
                var player = car != null ? car.transform.position : Vector3.positiveInfinity;
                float away = where.HasValue ? Flat(where.Value - b.Pos).magnitude : float.MaxValue;
                float fromHome = where.HasValue ? Flat(where.Value - b.Home).magnitude : float.MaxValue;
                if (b.Gone)
                {
                    // A new bale is put out when nobody is there to see it.
                    if ((b.Timer -= dt) <= 0f && fromHome > 80f)
                        SendHome(b);
                    continue;
                }
                // The player knocks it: off it goes the way the car is going, a little faster than the car.
                if (car != null && !car.Flying && !car.Hidden && !car.IsBoatHull && car.Altitude < Radius * 1.5f && car.Speed >= KickSpeed && away < 5f)
                {
                    var dir = Flat(car.Velocity).normalized;
                    var rel = Flat(b.Pos - player);
                    float ahead = Vector3.Dot(rel, dir), across = Mathf.Abs(Vector3.Dot(rel, Vector3.Cross(Vector3.up, dir)));
                    bool faster = b.Speed <= 0f || Vector3.Dot(b.Dir, dir) * b.Speed < car.Speed;
                    if (ahead > 0f && ahead < Radius + 2.2f && across < Width * 0.5f + 1f && faster)
                    {
                        bool first = !b.Kicked;                 // (the knock that pays: the first since it was put out)
                        b.Dir = dir;
                        b.Speed = KickFor(car.Speed);
                        b.Kicked = true;
                        b.Idle = 0f;
                        Kicks++;
                        Effects.Dust(b.Pos, dir * 3f);
                        Sound.Play(Sfx.Thud, b.Pos, 0.6f, 1.2f);
                        Kicked?.Invoke(first);
                    }
                }
                bool rolling = b.Speed > 0f;
                if (rolling)
                {
                    var next = b.Pos + b.Dir * (b.Speed * dt);
                    if (_world.IsWater(next))
                    {
                        Effects.Splash(next, 1.2f);
                        Sound.Play(Sfx.Splash, next, 0.8f);
                        Remove(b);
                        continue;
                    }
                    if (World.IsBlocked(next + b.Dir * Radius * 0.6f, Radius * 0.7f))
                    {
                        Burst(b, b.Dir * b.Speed * 0.3f);       // into a wall: straw everywhere
                        continue;
                    }
                    if (Railway.Instance != null && Railway.Instance.TrainOver(next, Radius))
                    {
                        Burst(b, b.Dir * b.Speed * 0.2f);       // under a passing train
                        continue;
                    }
                    b.Pos = next;
                    b.Angle += b.Speed * dt / Radius * Mathf.Rad2Deg;
                    b.Speed = Mathf.Max(0f, b.Speed - Decel * dt);
                    if (b.Speed <= 0f)
                        b.Bowled.Clear();           // (only once it has stopped can it bowl the same police car again: a car
                                                    // pushing it along behind a police car would otherwise be paid every frame)
                    Show(b);
                    if (Random.value < dt * 10f)
                        Effects.Dust(b.Pos, b.Dir * 2f);
                }
                else if ((b.Pos - b.Home).sqrMagnitude > 9f && (b.Idle += dt) > 45f && away > 100f && fromHome > 100f)
                {
                    SendHome(b);        // (left lying about somewhere: tidied away when nobody is looking)
                    continue;
                }
                if (!rolling && away > 130f)
                    continue;
                // Other cars. A fast bale bowls a police car aside; a police car that drives into a slow one bursts it
                // over itself; traffic is the end of a bale.
                int n = Physics.OverlapSphereNonAlloc(b.Pos + Vector3.up * Radius, Radius + 0.2f, Hits, Layers.CarMask, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < n; i++)
                {
                    var body = Hits[i].attachedRigidbody;
                    if (body == null || car != null && body == car.Rb || !body.TryGetComponent(out Car hit))
                        continue;
                    if (hit is PoliceCar cop)
                    {
                        if (cop.Flies || cop.IsWrecked)
                            continue;
                        if (b.Speed >= StrikeSpeed)
                        {
                            if (!b.Bowled.Add(cop.GetHashCode()))
                                continue;
                            cop.Knock(b.Dir * Mathf.Max(9f, b.Speed * 0.6f), 1.5f);
                            b.Speed *= 0.55f;
                            Sound.Play(Sfx.ImpactHeavy, b.Pos, 0.8f, 0.9f);
                            Strikes++;
                            if (b.Kicked)
                                Strike?.Invoke(cop, true);
                            continue;
                        }
                        if (cop.Speed < 5f)
                        {
                            b.Speed = 0f;                        // rolled gently up against a car that is hardly moving
                            continue;
                        }
                        cop.Knock(cop.transform.right * (Random.value < 0.5f ? -4f : 4f), 0.5f);
                        if (b.Kicked)
                            Strike?.Invoke(cop, false);
                        Burst(b, body.linearVelocity * 0.4f);
                        break;
                    }
                    if (b.Speed < 2f && body.linearVelocity.magnitude < 2f)
                        continue;
                    hit.Bump(2f);
                    Burst(b, (b.Dir * b.Speed + body.linearVelocity) * 0.3f);
                    break;
                }
            }
        }
    }
}
