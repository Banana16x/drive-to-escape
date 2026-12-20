using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Newton's cradle: five giant steel balls hanging in a row from a tall frame in a park. The row is solid.
    /// Ram the ball at one end and - clack! - the ball at the far end swings out: the harder the ram, the
    /// higher it goes. Any police car standing where it swings is whacked and sent rolling. Then it swings
    /// back, and the ball at the near end comes out the other way - at whoever is still sitting there, the
    /// car that rammed it included (a shove, no damage) - and so on, less each time, until it hangs still.
    /// Ramming it never hurts the car. Which park comes from the map seed.
    /// </summary>
    public class NewtonsCradle : MonoBehaviour
    {
        public const int Balls = 5, SwingBonus = 20, WhackBonus = 50, MostWhacked = 2;
        public const float Gap = 2.2f, BallSize = 2.2f, PivotHeight = 5.9f, Wire = 4.5f, RailsApart = 3.8f, Touching = 0.9f, RamSpeed = 6f, FullSpeed = 18f, Rearm = 0.9f, SwingTime = 1.3f,
            Fades = 0.62f, Stops = 0.2f, WhacksFrom = 0.45f, ReachOut = 4.5f, ReachAside = 2.4f, StunFor = 2.5f, PaysEvery = 30f, KeepClear = 17f;

        Vector3 _at, _along;
        readonly Transform[] _hang = new Transform[Balls];
        readonly List<PoliceCar> _near = new();
        PlayerCar _boxOf;
        BoxCollider _box;
        float _rearm, _wasClosing, _swing = -1f, _amplitude, _ready;      // _swing: seconds into the swing going on (< 0: hanging still)
        int _end;       // which end is out on this swing: +1 the far end along the row, -1 the near one

        public bool Exists { get; private set; }
        public Vector3 Position => _at;
        /// <summary>The way the row runs.</summary>
        public Vector3 Along => _along;
        public bool Swinging => _swing >= 0f;
        public int Rams { get; private set; }

        /// <summary>The middle of the ball at this end of the row (+1 or -1), hanging still.</summary>
        public Vector3 EndBall(int end) => _at + _along * (end * Gap * (Balls - 1) * 0.5f);

        /// <summary>An end ball has been rammed: how far the far one swings (0-1), and whether this one pays.</summary>
        public event System.Action<float, bool> Struck;
        /// <summary>A police car in the way of a swing has been whacked.</summary>
        public event System.Action<PoliceCar> Whacked;
        /// <summary>The ball came back out at the player's car and shoved it.</summary>
        public event System.Action CameBack;

        /// <summary>How far out (0-1 of the most it can) a ram at this speed sends the far ball.</summary>
        public static float SwingFor(float speed) => Mathf.Lerp(0.35f, 1f, Mathf.InverseLerp(RamSpeed, FullSpeed, speed));

        /// <summary>How far out a ball is (0-1 of its swing), this long after it left the row: out and back in SwingTime.</summary>
        public static float OutAt(float since) => since <= 0f || since >= SwingTime ? 0f : Mathf.Sin(since / SwingTime * Mathf.PI);

        /// <summary>How big the nth swing after a ram is (the first is n = 0): each less than the last.</summary>
        public static float SwingOf(float first, int n) => first * Mathf.Pow(Fades, n);

        /// <summary>Is a point (so far beyond the end ball along the row, so far to the side of it) where that ball swings?</summary>
        public static bool InSwing(float beyond, float aside) => beyond > 0f && beyond < ReachOut && Mathf.Abs(aside) < ReachAside;

        /// <summary>
        /// Where it stands: in a park - towards a corner or the middle of a side - on clear grass, away from the
        /// railway and from everything in avoid. along: the way the row runs. Seeded.
        /// </summary>
        public static bool Place(World world, int seed, IEnumerable<Vector3> avoid, out Vector3 at, out Vector3 along)
        {
            var rng = new System.Random(seed ^ 0xC2AD1E);
            at = default;
            along = Vector3.right;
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
            var offsets = new[]
            {
                new Vector3(-13f, 0f, -13f), new Vector3(13f, 0f, -13f), new Vector3(-13f, 0f, 13f), new Vector3(13f, 0f, 13f),
                // (Along a side, but to one side of the path that comes in at its middle.)
                new Vector3(-14f, 0f, 9f), new Vector3(14f, 0f, -9f), new Vector3(9f, 0f, -14f), new Vector3(-9f, 0f, 14f),
            };
            float half = Gap * Balls * 0.5f;
            // (The corners first: there it is clear of the park's paths. The middle of a side only if no park has a corner free.)
            int[] firsts = new int[parks.Count];
            bool[] turns = new bool[parks.Count];
            for (int i = 0; i < parks.Count; i++)
            {
                firsts[i] = rng.Next(4);
                turns[i] = rng.Next(2) == 0;
            }
            for (int pass = 0; pass < 2; pass++)
            for (int i = 0; i < parks.Count; i++)
            {
                var park = parks[i];
                bool turned = turns[i];
                for (int k = 0; k < 4; k++)
                {
                    var o = offsets[pass * 4 + (firsts[i] + k) % 4];
                    var c = park + o;
                    // (Beside a side the row runs along that side; in a corner, either way.)
                    var a = Mathf.Abs(o.x) > Mathf.Abs(o.z) ? Vector3.forward : Mathf.Abs(o.z) > Mathf.Abs(o.x) ? Vector3.right : turned ? Vector3.right : Vector3.forward;
                    if (world.NearRail(c, 14f) || World.IsBlocked(c, half + 3f) || world.IsWater(c, 3f) || world.DistrictAt(c) != District.Park || world.TileAt(World.TileOf(c)) != Tile.Lot
                        || world.TileAt(World.TileOf(c + a * (half + 2f))) != Tile.Lot || world.TileAt(World.TileOf(c - a * (half + 2f))) != Tile.Lot
                        || keep.Exists(q => Vector3.Distance(new Vector3(q.x, 0f, q.z), c) < KeepClear))
                        continue;
                    at = c;
                    along = a;
                    return true;
                }
            }
            return false;
        }

        public void Init(World world, int seed, IEnumerable<Vector3> avoid)
        {
            if (!Place(world, seed, avoid, out _at, out _along))
                return;
            float half = Gap * Balls * 0.5f;
            world.ClearScenery(_at, half + ReachOut + 1f);
            var steel = Materials.For(Palette.Hex("C9CED6"));
            var dark = Materials.For(Palette.Hex("23262E"));
            var wood = Materials.For(Palette.Hex("8A5A2E"));
            var root = new GameObject("NewtonsCradle").transform;
            root.SetParent(transform, false);
            root.SetPositionAndRotation(_at + Vector3.up * World.Curb, Quaternion.LookRotation(_along));      // local z runs along the row
            // It is solid: the row of balls as they hang.
            var wall = root.gameObject.AddComponent<BoxCollider>();
            wall.center = new Vector3(0f, BallSize * 0.5f + 0.3f, 0f);
            wall.size = new Vector3(BallSize, BallSize + 0.6f, Gap * Balls);
            // The frame: a wooden base, four posts, two rails along the top.
            Part(root, PrimitiveType.Cube, new Vector3(0f, 0.08f, 0f), new Vector3(RailsApart + 1f, 0.16f, half * 2f + 2.4f), wood, Quaternion.identity);
            foreach (float x in new[] { -1f, 1f })
            {
                Part(root, PrimitiveType.Cube, new Vector3(x * RailsApart * 0.5f, PivotHeight, 0f), new Vector3(0.22f, 0.22f, half * 2f + 2.2f), dark, Quaternion.identity);
                foreach (float z in new[] { -1f, 1f })
                    Part(root, PrimitiveType.Cube, new Vector3(x * RailsApart * 0.5f, PivotHeight * 0.5f, z * (half + 1f)), new Vector3(0.24f, PivotHeight, 0.24f), dark, Quaternion.identity);
            }
            // The balls: each on two wires, one from each rail, turning about the line between its two hooks.
            float lean = Mathf.Atan2(RailsApart * 0.5f, Wire) * Mathf.Rad2Deg, wireLength = Mathf.Sqrt(Wire * Wire + RailsApart * RailsApart * 0.25f);
            for (int i = 0; i < Balls; i++)
            {
                var h = new GameObject("Ball").transform;
                h.SetParent(root, false);
                h.localPosition = new Vector3(0f, PivotHeight, (i - (Balls - 1) * 0.5f) * Gap);
                Part(h, PrimitiveType.Sphere, new Vector3(0f, -Wire, 0f), Vector3.one * BallSize, steel, Quaternion.identity);
                foreach (float x in new[] { -1f, 1f })
                    Part(h, PrimitiveType.Cube, new Vector3(x * RailsApart * 0.25f, -Wire * 0.5f, 0f), new Vector3(0.05f, wireLength, 0.05f), dark, Quaternion.Euler(0f, 0f, -x * lean));
                _hang[i] = h;
            }
            Exists = true;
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

        /// <summary>The end balls where they are just now (the three in the middle never move).</summary>
        void Show()
        {
            float out_ = Swinging ? OutAt(_swing) * _amplitude * 62f : 0f;       // degrees
            // (Turning about local x: a positive turn carries the ball towards -z.)
            _hang[Balls - 1].localRotation = Quaternion.Euler(_end > 0 ? -out_ : 0f, 0f, 0f);
            _hang[0].localRotation = Quaternion.Euler(_end < 0 ? out_ : 0f, 0f, 0f);
        }

        /// <summary>The run is over: every ball hanging still.</summary>
        public void Clear()
        {
            if (!Exists)
                return;
            _swing = -1f;
            _wasClosing = 0f;
            Show();
        }

        /// <summary>A ball swings out at this end: police standing there are whacked, and the player's car (if that is where it is) shoved.</summary>
        void SwingOut(int end, PlayerCar car, IReadOnlyList<PoliceCar> police, bool shovePlayer)
        {
            _end = end;
            _swing = 0f;
            Sound.Play(Sfx.Note, _at, 1f, 3f);
            Sound.Play(Sfx.Thud, _at, 0.8f, 1.4f);
            if (_amplitude < WhacksFrom)
                return;
            var ball = EndBall(end);
            var outward = _along * end;
            var aside = Vector3.Cross(Vector3.up, _along);
            if (police != null)
            {
                _near.Clear();
                foreach (var cop in police)
                {
                    if (cop == null || cop.Flies || cop.IsBoat || cop.IsWrecked || cop.HeldByMagnet || cop.Disabled || cop.Lifted > 1f)
                        continue;
                    var rel = Flat(cop.transform.position - ball);
                    if (InSwing(Vector3.Dot(rel, outward), Vector3.Dot(rel, aside)))
                        _near.Add(cop);
                }
                _near.Sort((a, b) => Flat(a.transform.position - ball).sqrMagnitude.CompareTo(Flat(b.transform.position - ball).sqrMagnitude));
                for (int i = 0; i < _near.Count && i < MostWhacked; i++)
                {
                    var cop = _near[i];
                    cop.Knock(outward * (8f + 6f * _amplitude), 0.5f);
                    cop.Disable(StunFor);
                    Effects.Debris(cop.transform.position + Vector3.up * 1.2f, Palette.Hex("C9CED6"), 8, Vector3.up * 3f + outward * 3f);
                    Sound.Play(Sfx.ImpactHeavy, cop.transform.position, 0.9f, 1f);
                    Whacked?.Invoke(cop);
                }
            }
            if (!shovePlayer || car == null || car.Flying || car.Hidden || car.IsBoatHull || car.InCannonFlight)
                return;
            var me = Flat(car.transform.position - ball);
            if (!InSwing(Vector3.Dot(me, outward), Vector3.Dot(me, aside)))
                return;
            car.Cushion(0.8f);
            car.Rb.linearVelocity = outward * (5f + 5f * _amplitude);
            Effects.Shake(0.3f);
            CameBack?.Invoke();
        }

        public void Tick(float dt, PlayerCar car, IReadOnlyList<PoliceCar> police, Vector3? where)
        {
            if (!Exists)
                return;
            if (Swinging)
            {
                _swing += dt;
                if (_swing >= SwingTime)
                {
                    // Back in the row - clack - and the other end goes out, less far; or, too little left, all still.
                    _amplitude *= Fades;
                    if (_amplitude < Stops)
                        _swing = -1f;
                    else
                        SwingOut(-_end, car, police, true);
                }
                Show();
            }
            _rearm -= dt;
            // (A car that is only hopping is still on the ground as far as the cradle is concerned: it hits it like any other.)
            if (car == null || car.Flying || car.Hidden || car.IsBoatHull || car.InCannonFlight || (car.Altitude > 2f && !car.Hopping))
            {
                _wasClosing = 0f;
                return;
            }
            if (_rearm > 0f)
                return;
            // A ram: the car's own body against the end of the row, coming at it fast this frame or the last.
            if (car != _boxOf)
            {
                _boxOf = car;
                _box = car.GetComponent<BoxCollider>();
                _wasClosing = 0f;
            }
            var asideDir = Vector3.Cross(Vector3.up, _along);
            var nearest = _box != null ? _box.ClosestPoint(_at + Vector3.up * car.transform.position.y) : car.transform.position;
            float dx = Vector3.Dot(nearest - _at, asideDir), dz = Vector3.Dot(nearest - _at, _along);
            float halfW = BallSize * 0.5f, halfL = Gap * Balls * 0.5f;
            float ox = dx - Mathf.Clamp(dx, -halfW, halfW), oz = dz - Mathf.Clamp(dz, -halfL, halfL);
            float gap = Mathf.Sqrt(ox * ox + oz * oz);
            var face = gap > 0.01f ? (asideDir * ox + _along * oz) / gap : halfW - Mathf.Abs(dx) < halfL - Mathf.Abs(dz) ? asideDir * Mathf.Sign(dx) : _along * Mathf.Sign(dz);
            float closing = -Vector3.Dot(Flat(car.Velocity), face);
            gap -= _box != null ? 0f : 2.2f;
            float fastest = Mathf.Max(closing, _wasClosing);
            _wasClosing = closing;
            if (gap > Touching + Mathf.Max(0f, fastest) * Mathf.Max(dt, Time.fixedDeltaTime) || fastest < RamSpeed)
                return;
            _wasClosing = 0f;
            _rearm = Rearm;
            car.Cushion(0.8f);
            Effects.Dust(car.transform.position, face * 3f);
            // (Only a ram on an end ball, along the row, sets it going - and not while it is still swinging.)
            float endOn = Vector3.Dot(face, _along);
            if (Swinging || Mathf.Abs(endOn) < 0.7f)
            {
                Sound.Play(Sfx.Thud, _at, 0.6f, 0.8f);
                return;
            }
            Rams++;
            _amplitude = SwingFor(fastest);
            bool pays = fastest >= FullSpeed && Time.time >= _ready;
            if (pays)
                _ready = Time.time + PaysEvery;
            Struck?.Invoke(_amplitude, pays);
            // The ball at the other end from the car goes out.
            SwingOut(endOn > 0f ? -1 : 1, car, police, false);
            Show();
        }
    }
}
