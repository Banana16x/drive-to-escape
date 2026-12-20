using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Giant dice: two dice as big as a car - one white, one red - sitting on the grass of a park. Ram one and
    /// it tumbles off across the park the way it was hit and comes to rest showing a number. Roll both (within
    /// a few seconds of each other) and that is a throw: the pips are points, a seven is lucky, a double pays
    /// well and a double six pays a lot. After a throw the dice need a rest - rammed then, they only slide.
    /// They are moved by this script, not physics, hurt nobody and never leave the park. Which park comes from
    /// the map seed; what comes up is chance.
    /// </summary>
    public class GiantDice : MonoBehaviour
    {
        public const int DoubleBonus = 80, DoubleSixBonus = 300, SevenBonus = 40;
        public const float Side = 2.6f, Apart = 5f, Reach = 2.9f, RamSpeed = 6f, MinScoot = 8f, MaxScoot = 16f, Slows = 8f, StopsAt = 1.5f,
            PairWindow = 15f, Rest = 15f, SettleTime = 0.2f, KeepClear = 16f, FromOthers = 5f, FromRoad = 3f, Roam = 7f;

        class Die
        {
            public Vector3 Home, Pos, Dir = Vector3.forward;
            public Transform T;
            public float Speed, Rearm, FreshAt = -99f, Settle = -1f, Spin, Turned;       // Spin: how far it has rolled (for the hop); Turned: how far since To was last set
            public bool Tumbling, Fresh;
            public int Face = 1;
            public Quaternion From, To;
        }

        readonly List<Die> _dice = new();
        readonly List<Vector3> _others = new();
        World _world;
        float _restUntil = -99f;
        bool _confined;         // sharing a park with something else: kept to their own corner of it

        public bool Exists => _dice.Count == 2;
        /// <summary>Where they sit to begin with (the middle of the pair).</summary>
        public Vector3 Home { get; private set; }
        public Vector3 Position(int i) => _dice[i].Pos;
        public int Face(int i) => _dice[i].Face;
        public bool Moving(int i) => _dice[i].Speed > 0f || _dice[i].Settle >= 0f;
        public bool Resting => Time.time < _restUntil;
        public int Throws { get; private set; }
        /// <summary>What comes up next (1-6). Chance, unless a test says otherwise.</summary>
        public System.Func<int> Roller = () => Random.Range(1, 7);

        /// <summary>One die has been rolled and has come to rest showing this; the other is still to roll.</summary>
        public event System.Action<int> Rolled;
        /// <summary>Both have been rolled: a throw.</summary>
        public event System.Action<int, int> Thrown;

        /// <summary>What a throw pays: the pips, or more for a seven, a double, a double six.</summary>
        public static int PrizeFor(int a, int b) => a == 6 && b == 6 ? DoubleSixBonus : a == b ? DoubleBonus : a + b == 7 ? SevenBonus : a + b;

        /// <summary>What to call a throw.</summary>
        public static string Call(int a, int b) =>
            a == 6 && b == 6 ? "DOUBLE SIX!" : a == 1 && b == 1 ? "SNAKE EYES!" : a == b ? "A DOUBLE!  TWO " + Name(a) : a + b == 7 ? "LUCKY SEVEN!" : "ROLLED " + (a + b);

        static string Name(int n) => n switch { 2 => "TWOS", 3 => "THREES", 4 => "FOURS", 5 => "FIVES", _ => n.ToString() };

        /// <summary>How fast a die leaves something that hit it going this fast.</summary>
        public static float ScootFor(float speed) => Mathf.Clamp(speed * 0.6f + 4f, MinScoot, MaxScoot);

        /// <summary>The way face n looks out of the die as it is built (opposite faces add up to seven).</summary>
        public static Vector3 FaceNormal(int n) => n switch
        {
            1 => Vector3.up, 6 => Vector3.down, 2 => Vector3.right, 5 => Vector3.left, 3 => Vector3.forward, _ => Vector3.back,
        };

        /// <summary>The turn that puts face n on top.</summary>
        public static Quaternion FaceUp(int n) => Quaternion.FromToRotation(FaceNormal(n), Vector3.up);

        /// <summary>Where the pips of face n are, on a three by three grid (-1, 0, 1 each way).</summary>
        public static List<Vector2Int> Pips(int n)
        {
            var p = new List<Vector2Int>();
            if (n % 2 == 1)
                p.Add(Vector2Int.zero);
            if (n >= 2)
            {
                p.Add(new Vector2Int(-1, -1));
                p.Add(new Vector2Int(1, 1));
            }
            if (n >= 4)
            {
                p.Add(new Vector2Int(-1, 1));
                p.Add(new Vector2Int(1, -1));
            }
            if (n == 6)
            {
                p.Add(new Vector2Int(-1, 0));
                p.Add(new Vector2Int(1, 0));
            }
            return p;
        }

        /// <summary>
        /// Where they sit: in a park - the middle of one with nothing else in it if there is one, else a corner of
        /// one, clear of everything in avoid - side by side on open grass. Seeded.
        /// </summary>
        public static bool Place(World world, int seed, IEnumerable<Vector3> avoid, out Vector3 at, out Vector3 side) =>
            Place(world, seed, avoid, out at, out side, out _);

        /// <summary>The same; own: they have the park to themselves (the middle of an empty one).</summary>
        public static bool Place(World world, int seed, IEnumerable<Vector3> avoid, out Vector3 at, out Vector3 side, out bool own)
        {
            own = false;
            var rng = new System.Random(seed ^ 0xD1CE);
            at = default;
            side = rng.Next(2) == 0 ? Vector3.right : Vector3.forward;
            var keep = new List<Vector3>();
            if (avoid != null)
                keep.AddRange(avoid);
            var parks = new List<Vector3>();
            for (int by = 0; by < World.BlocksPerSide; by++)
                for (int bx = 0; bx < World.BlocksPerSide; bx++)
                {
                    var c = World.BlockCenter(bx, by);
                    c.y = 0f;
                    if (world.DistrictAt(c) == District.Park)
                        parks.Add(c);
                }
            for (int i = parks.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (parks[i], parks[j]) = (parks[j], parks[i]);
            }
            // First the middles of the parks (only a park with nothing else in it), then the corners.
            for (int pass = 0; pass < 2; pass++)
                foreach (var park in parks)
                {
                    int first = rng.Next(4);
                    for (int k = 0; k < (pass == 0 ? 1 : 4); k++)
                    {
                        int corner = (first + k) % 4;
                        var c = pass == 0 ? park : park + new Vector3(corner % 2 == 0 ? -13f : 13f, 0f, corner / 2 == 0 ? -13f : 13f);
                        float clearOf = pass == 0 ? 40f : KeepClear;
                        if (keep.Exists(p => Vector3.Distance(new Vector3(p.x, 0f, p.z), c) < clearOf) || world.NearRail(c, 14f))
                            continue;
                        bool clear = true;
                        foreach (float s in new[] { -Apart * 0.5f, Apart * 0.5f })
                            clear &= Free(world, c + side * s, Side);
                        if (!clear)
                            continue;
                        at = c;
                        own = pass == 0;
                        return true;
                    }
                }
            return false;
        }

        /// <summary>Can a die be here? On the park's grass, off the roads, out of the water, not in anything solid.</summary>
        static bool Free(World world, Vector3 p, float radius)
        {
            // (Not on the pavement round the park either: FromRoad metres of grass between it and the road tiles.)
            foreach (var off in new[] { Vector3.zero, Vector3.right * FromRoad, Vector3.left * FromRoad, Vector3.forward * FromRoad, Vector3.back * FromRoad })
                if (world.DistrictAt(p + off) != District.Park || world.TileAt(World.TileOf(p + off)) != Tile.Lot)
                    return false;
            return !world.IsWater(p) && !world.NearRail(p, 3f) && !World.IsBlocked(p, radius);
        }

        public void Init(World world, int seed, IEnumerable<Vector3> avoid)
        {
            _world = world;
            if (avoid != null)
                _others.AddRange(avoid);
            if (!Place(world, seed, avoid, out var at, out var side, out bool own))
                return;
            Home = at;
            _confined = !own;
            world.ClearScenery(at, Apart + Side);
            var white = Materials.For(Palette.Hex("F7F3E8"));
            var red = Materials.For(Palette.Hex("D8322A"));
            var black = Materials.For(Palette.Hex("1D1F26"));
            for (int i = 0; i < 2; i++)
            {
                var d = new Die { Home = at + side * ((i == 0 ? -0.5f : 0.5f) * Apart), Face = i == 0 ? 5 : 2 };
                d.Pos = d.Home;
                d.T = new GameObject(i == 0 ? "WhiteDie" : "RedDie").transform;
                d.T.SetParent(transform, false);
                Part(d.T, PrimitiveType.Cube, Vector3.zero, Vector3.one * Side, i == 0 ? white : red, Quaternion.identity);
                for (int n = 1; n <= 6; n++)
                {
                    // The pips of this face: flat discs on a three by three grid.
                    var normal = FaceNormal(n);
                    var u = Mathf.Abs(normal.y) > 0.5f ? Vector3.right : Vector3.up;
                    var v = Vector3.Cross(normal, u);
                    foreach (var pip in Pips(n))
                        Part(d.T, PrimitiveType.Sphere, normal * (Side * 0.5f) + (u * pip.x + v * pip.y) * (Side * 0.27f), new Vector3(0.52f, 0.52f, 0.1f),
                            i == 0 ? black : white, Quaternion.LookRotation(normal, u));
                }
                d.To = Quaternion.Euler(0f, i == 0 ? 12f : -20f, 0f) * FaceUp(d.Face);
                d.T.SetPositionAndRotation(d.Pos + Vector3.up * (Side * 0.5f), d.To);
                _dice.Add(d);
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

        /// <summary>Something else has been put in their park after all: from now on they keep to their own patch of it.</summary>
        public void Confine() => _confined = true;

        /// <summary>Is this point inside the corner of a shared park that the dice keep to (a square round where they began)?</summary>
        public static bool InCorner(Vector3 home, Vector3 p) => Mathf.Abs(p.x - home.x) <= Roam && Mathf.Abs(p.z - home.z) <= Roam;

        /// <summary>Can a die slide on to here? (In the park, and not into whatever else is in it.)</summary>
        bool CanGo(Vector3 p, Die d)
        {
            if (!Free(_world, p, Side * 0.55f) || _others.Exists(o => Flat(o - p).sqrMagnitude < FromOthers * FromOthers))
                return false;
            // In a park they share, the dice keep to their own corner: everything else in the park is KeepClear or more
            // from the middle of it, and much of it (a row of dominoes, a castle, a band on the march) has no walls.
            if (_confined && !InCorner(Home, p))
                return false;
            foreach (var other in _dice)
                if (other != d && Flat(other.Pos - p).sqrMagnitude < Side * Side)
                    return false;
            return true;
        }

        void Hit(Die d, Vector3 dir, float speed, bool roll)
        {
            d.Dir = dir;
            d.Speed = speed;
            d.Rearm = Time.time + 0.4f;
            d.Settle = -1f;
            if (roll)
            {
                d.Tumbling = true;
                d.Fresh = false;
                d.To = d.T.rotation;        // (it tumbles on from however it is lying now)
                d.Turned = 0f;
                Sound.Play(Sfx.Thud, d.Pos, 0.8f, 0.8f);
            }
            else
                Sound.Play(Sfx.Thud, d.Pos, 0.5f, 0.6f);
            Effects.Dust(d.Pos, dir * 3f);
        }

        public void Tick(float dt, PlayerCar car, IReadOnlyList<PoliceCar> police, Vector3? where)
        {
            if (!Exists)
                return;
            float away = where.HasValue ? Flat(where.Value - Home).magnitude : float.MaxValue;
            foreach (var d in _dice)
            {
                if (d.Speed > 0f)
                {
                    // Off across the grass, slowing; off whatever is in the way (and the edge of the park) and back.
                    var next = d.Pos + d.Dir * (d.Speed * dt);
                    if (CanGo(next + d.Dir * (Side * 0.5f), d))
                        d.Pos = next;
                    else
                    {
                        if (d.Tumbling)
                        {
                            d.To = d.T.rotation;        // (it tumbles back from however it is lying now)
                            d.Turned = 0f;
                        }
                        d.Dir = -d.Dir;
                        d.Speed *= 0.5f;
                        Sound.Play(Sfx.Thud, d.Pos, 0.4f, 1.2f);
                    }
                    d.Speed = Mathf.Max(0f, d.Speed - Slows * dt);
                    if (d.Tumbling)
                    {
                        // End over end, with a little hop at each corner.
                        d.Spin += d.Speed * dt / (Side * 0.5f);
                        d.Turned += d.Speed * dt / (Side * 0.5f);
                        var turn = Quaternion.AngleAxis(d.Turned * Mathf.Rad2Deg, Vector3.Cross(Vector3.up, d.Dir));
                        float hop = Mathf.Abs(Mathf.Sin(d.Spin * 2f)) * Side * 0.21f;
                        d.T.SetPositionAndRotation(d.Pos + Vector3.up * (Side * 0.5f + hop), turn * d.To);
                        if (d.Speed <= StopsAt)
                        {
                            // Down it comes, on whatever chance says.
                            d.Speed = 0f;
                            d.Tumbling = false;
                            d.Face = Mathf.Clamp(Roller(), 1, 6);
                            d.From = d.T.rotation;
                            d.To = Quaternion.Euler(0f, Random.Range(-25f, 25f) + Vector3.SignedAngle(Vector3.forward, d.Dir, Vector3.up), 0f) * FaceUp(d.Face);
                            d.Settle = 0f;
                            d.Spin = 0f;
                            d.Turned = 0f;
                        }
                    }
                    else
                        d.T.position = d.Pos + Vector3.up * (Side * 0.5f);
                }
                else if (d.Settle >= 0f)
                {
                    d.Settle += dt;
                    float k = Mathf.Clamp01(d.Settle / SettleTime);
                    d.T.SetPositionAndRotation(d.Pos + Vector3.up * (Side * 0.5f + Mathf.Sin(k * Mathf.PI) * 0.3f), Quaternion.Slerp(d.From, d.To, k));
                    if (k >= 1f)
                    {
                        d.Settle = -1f;
                        d.Fresh = true;
                        d.FreshAt = Time.time;
                        Sound.Play(Sfx.Thud, d.Pos, 0.7f, 1.4f);
                        Effects.Dust(d.Pos, Vector3.up * 2f);
                        var other = _dice[d == _dice[0] ? 1 : 0];
                        if (other.Fresh && Time.time - other.FreshAt <= PairWindow)
                        {
                            // Both rolled: a throw. Then the dice rest.
                            d.Fresh = other.Fresh = false;
                            _restUntil = Time.time + Rest;
                            Throws++;
                            Effects.Sparkle((d.Pos + other.Pos) * 0.5f + Vector3.up * 2.5f, Palette.Hex("F2C230"), 20, 5f, Vector3.up * 3f);
                            Thrown?.Invoke(_dice[0].Face, _dice[1].Face);
                        }
                        else if (!other.Tumbling && other.Settle < 0f)
                            Rolled?.Invoke(d.Face);
                    }
                }
                else if (d.Fresh && Time.time - d.FreshAt > PairWindow)
                    d.Fresh = false;        // (too long ago to count with the other one)
                else if (away > 160f && (d.Pos - d.Home).sqrMagnitude > 1f && (!where.HasValue || Flat(where.Value - d.Pos).sqrMagnitude > 160f * 160f))
                {
                    // Put back where it began when nobody is about.
                    d.Pos = d.Home;
                    d.T.position = d.Pos + Vector3.up * (Side * 0.5f);
                }
                if (away > 220f || Time.time < d.Rearm)
                    continue;
                // The player's car: a ram sends it tumbling (or only sliding, if the dice are resting).
                if (car != null && !car.Flying && !car.Hidden && !car.IsBoatHull && car.Altitude < 1.5f && car.Speed >= RamSpeed)
                {
                    var to = Flat(d.Pos - car.transform.position);
                    if (to.sqrMagnitude < Reach * Reach && Vector3.Dot(Flat(car.Velocity), to) > 0f)
                    {
                        Hit(d, Flat(car.Velocity).normalized, ScootFor(car.Speed), !Resting);
                        continue;
                    }
                }
                // Police cars shove it along too (no roll).
                if (police == null || d.Speed > 2f || d.Tumbling || d.Settle >= 0f)
                    continue;
                foreach (var cop in police)
                {
                    if (cop == null || cop.Flies || cop.IsWrecked || cop.Speed < 3f)
                        continue;
                    var to = Flat(d.Pos - cop.transform.position);
                    var way = Flat(cop.Velocity);        // (the way it is going, not the way it is facing: it may be backing off)
                    if (to.sqrMagnitude > Reach * Reach || Vector3.Dot(way, to) <= 0f)
                        continue;
                    Hit(d, way.normalized, ScootFor(cop.Speed), false);
                    break;
                }
            }
        }
    }
}
