using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Tumbleweed bowling: a pale lane laid out on a block of open desert, ten giant skittles in a triangle at
    /// one end and, on a mark at the other, a tumbleweed as big as a car. Drive into the tumbleweed and it
    /// rolls away the way the car was going, a little faster than the car: aim it down the lane, and steer off
    /// before the skittles. The ones it knocks down - and the ones those knock down in turn - are the score;
    /// all ten is a strike. Skittles the car knocks down itself do not count. Then the skittles are set up
    /// again and another tumbleweed blows in. Nothing here is solid. Which block, and which way the lane runs,
    /// comes from the map seed; how the skittles fall is partly luck.
    /// </summary>
    public class SkittleAlley : MonoBehaviour
    {
        public const int Pins = 10, PerPin = 8, StrikeBonus = 120;
        public const float BallBack = 14f, HeadPin = 10f, PinGap = 2.2f, BallRadius = 1.2f, PinRadius = 0.55f, PinTall = 2.4f, BowlSpeed = 5f, Faster = 1.2f, MaxRoll = 42f, Slows = 0.25f,
            PerPinSlows = 0.08f, Topples = 0.7f, ToppleReach = 2.7f, RollTime = 6f, Rests = 20f, LaneHalf = 3.2f, KeepClear = 40f, FromStart = 120f;

        enum State { Ready, Rolling, Resting }

        class Pin
        {
            public Vector3 At, Dir;
            public Transform T;
            public bool Down, Foul;
            public float Fall, FallAt = -1f;      // 0 standing .. 1 flat; the time it is due to go over (< 0: not)
        }

        Vector3 _centre, _dir;
        readonly Pin[] _pins = new Pin[Pins];
        Transform _ball;
        PlayerCar _boxOf;
        BoxCollider _box;
        Vector3 _ballAt, _ballVel;
        State _state;
        float _t, _rest, _stopped = -1f;

        public bool Exists { get; private set; }
        /// <summary>The middle of the block, and the way the lane runs (from the tumbleweed to the skittles).</summary>
        public Vector3 Centre => _centre;
        public Vector3 Dir => _dir;
        /// <summary>Where the tumbleweed waits.</summary>
        public Vector3 Mark => _centre - _dir * BallBack;
        public Vector3 BallAt => _ballAt;
        public Vector3 PinSpot(int i) => PinAt(_centre + _dir * HeadPin, _dir, i);
        public bool Rolling => _state == State.Rolling;
        public bool Ready => _state == State.Ready;
        public int Standing { get { int n = 0; foreach (var p in _pins) if (!p.Down && p.FallAt < 0f) n++; return n; } }

        /// <summary>The tumbleweed has been bowled.</summary>
        public event System.Action Bowled;
        /// <summary>The skittles have stopped falling: how many the tumbleweed (and the skittles it felled) took, and how many the car knocked down itself.</summary>
        public event System.Action<int, int> Counted;

        /// <summary>Where skittle i stands: a triangle of four rows behind the head pin, its point towards the tumbleweed.</summary>
        public static Vector3 PinAt(Vector3 head, Vector3 dir, int i)
        {
            int row = i < 1 ? 0 : i < 3 ? 1 : i < 6 ? 2 : 3, first = row * (row + 1) / 2;
            var side = Vector3.Cross(Vector3.up, dir);
            return head + dir * (row * PinGap * 0.866f) + side * ((i - first - row * 0.5f) * PinGap);
        }

        /// <summary>How fast the tumbleweed rolls off, for a car that hit it at this speed.</summary>
        public static float RollSpeed(float carSpeed) => Mathf.Min(MaxRoll, carSpeed * Faster);

        /// <summary>What knocking down this many pays: so much a skittle, and more for all ten.</summary>
        public static int PrizeFor(int pins) => pins >= Pins ? StrikeBonus : PerPin * Mathf.Max(0, pins);

        /// <summary>Is the tumbleweed, this far from a skittle, touching it?</summary>
        public static bool Hits(float distance) => distance < BallRadius + PinRadius;

        /// <summary>Could a skittle falling this way knock over one standing at this offset from it? (Close by, and in the way it falls.)</summary>
        public static bool InTheWay(Vector3 offset, Vector3 falling)
        {
            offset.y = 0f;
            return offset.sqrMagnitude > 0.01f && offset.magnitude < ToppleReach && Vector3.Dot(offset.normalized, falling) > 0.55f;
        }

        /// <summary>
        /// Where: a block of desert (not the airport) with open sand all along the lane, away from the railway, the
        /// water, the start and everything in avoid. Seeded.
        /// </summary>
        public static bool Place(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid, out Vector3 centre, out Vector3 dir)
        {
            var rng = new System.Random(seed ^ 0x5C177E);
            centre = default;
            dir = Vector3.forward;
            var keep = new List<Vector3>();
            if (avoid != null)
                keep.AddRange(avoid);
            var blocks = new List<Vector3>();
            for (int by = 0; by < World.BlocksPerSide; by++)
                for (int bx = 0; bx < World.BlocksPerSide; bx++)
                {
                    var c = World.BlockCenter(bx, by);
                    c.y = 0f;
                    if (world.DistrictAt(c) == District.Desert && !world.IsAirport(c))
                        blocks.Add(c);
                }
            for (int i = blocks.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (blocks[i], blocks[j]) = (blocks[j], blocks[i]);
            }
            var axes = new[] { Vector3.forward, Vector3.right, Vector3.back, Vector3.left };
            foreach (var c in blocks)
            {
                int first = rng.Next(axes.Length);
                if (world.NearRail(c, 30f) || world.IsWater(c, World.Lot * 0.5f) || Vector3.Distance(c, new Vector3(start.x, 0f, start.z)) < FromStart
                    || keep.Exists(k => Vector3.Distance(new Vector3(k.x, 0f, k.z), c) < KeepClear))
                    continue;
                bool desert = true;
                foreach (var corner in new[] { new Vector3(1f, 0f, 1f), new Vector3(-1f, 0f, 1f), new Vector3(1f, 0f, -1f), new Vector3(-1f, 0f, -1f) })
                    desert &= world.DistrictAt(c + corner * 20f) == District.Desert && world.TileAt(World.TileOf(c + corner * 20f)) == Tile.Lot;
                if (!desert)
                    continue;
                for (int k = 0; k < axes.Length; k++)
                {
                    var d = axes[(first + k) % axes.Length];
                    // (Open sand for the run-up, the tumbleweed, the lane and the whole triangle of skittles.)
                    if (World.IsBlocked(c - d * (BallBack + 5f), 4f) || World.IsBlocked(c - d * BallBack, 4f) || World.IsBlocked(c - d * 3f, 5f) || World.IsBlocked(c + d * 5f, 5f)
                        || World.IsBlocked(c + d * (HeadPin + 3f), 7f))
                        continue;
                    centre = c;
                    dir = d;
                    return true;
                }
            }
            return false;
        }

        public void Init(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid)
        {
            if (!Place(world, seed, start, avoid, out _centre, out _dir))
                return;
            for (float s = -BallBack - 5f; s <= HeadPin + 8f; s += 5f)
                world.ClearScenery(_centre + _dir * s, 6f);
            var lane = Materials.For(Palette.Hex("F1E2B8"));
            var line = Materials.For(Palette.Hex("E8323C"));
            var white = Materials.For(Palette.Hex("F7F3E8"));
            var red = Materials.For(Palette.Hex("E8323C"));
            var twig = Materials.For(Palette.Hex("B08A4A"));
            var twigDark = Materials.For(Palette.Hex("8A6A32"));
            // The lane: a pale strip on the sand from the mark to behind the skittles, a red line where the skittles begin.
            var ground = new GameObject("SkittleLane").transform;
            ground.SetParent(transform, false);
            ground.SetPositionAndRotation(_centre + Vector3.up * World.LotGround, Quaternion.LookRotation(_dir));
            float from = -BallBack - 2f, to = HeadPin + 8.5f;
            Part(ground, PrimitiveType.Cube, new Vector3(0f, 0.02f, (from + to) * 0.5f), new Vector3(LaneHalf * 2f, 0.02f, to - from), lane, Quaternion.identity);
            Part(ground, PrimitiveType.Cube, new Vector3(0f, 0.035f, HeadPin - 2.2f), new Vector3(LaneHalf * 2f, 0.02f, 0.3f), line, Quaternion.identity);
            Part(ground, PrimitiveType.Cylinder, new Vector3(0f, 0.035f, -BallBack), new Vector3(2.8f, 0.01f, 2.8f), line, Quaternion.identity);
            // The skittles: white, a red band round the neck, a round head.
            for (int i = 0; i < Pins; i++)
            {
                var p = new Pin { At = PinSpot(i) };
                p.T = new GameObject("Skittle").transform;
                p.T.SetParent(transform, false);
                Part(p.T, PrimitiveType.Cylinder, new Vector3(0f, PinTall * 0.36f, 0f), new Vector3(PinRadius * 2f, PinTall * 0.36f, PinRadius * 2f), white, Quaternion.identity);
                Part(p.T, PrimitiveType.Cylinder, new Vector3(0f, PinTall * 0.76f, 0f), new Vector3(PinRadius * 1.1f, PinTall * 0.06f, PinRadius * 1.1f), red, Quaternion.identity);
                Part(p.T, PrimitiveType.Sphere, new Vector3(0f, PinTall * 0.9f, 0f), Vector3.one * PinRadius * 1.5f, white, Quaternion.identity);
                _pins[i] = p;
            }
            // The tumbleweed: a ball of hoops of twig.
            _ball = new GameObject("BowlingTumbleweed").transform;
            _ball.SetParent(transform, false);
            for (int k = 0; k < 6; k++)
                Part(_ball, PrimitiveType.Cylinder, Vector3.zero, new Vector3(BallRadius * 2f, 0.07f, BallRadius * 2f), k % 2 == 0 ? twig : twigDark, Quaternion.Euler(k * 30f, k * 55f, k * 17f));
            Part(_ball, PrimitiveType.Sphere, Vector3.zero, Vector3.one * BallRadius * 1.5f, twigDark, Quaternion.identity);
            Exists = true;
            SetUp();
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

        /// <summary>Every skittle standing, the tumbleweed on its mark.</summary>
        void SetUp()
        {
            _state = State.Ready;
            _stopped = -1f;
            _ballAt = Mark;
            _ballVel = Vector3.zero;
            _ball.gameObject.SetActive(true);
            _ball.SetPositionAndRotation(Mark + Vector3.up * (World.LotGround + BallRadius), Quaternion.identity);
            foreach (var p in _pins)
            {
                p.Down = p.Foul = false;
                p.Fall = 0f;
                p.FallAt = -1f;
                p.T.SetPositionAndRotation(p.At + Vector3.up * World.LotGround, Quaternion.identity);
            }
        }

        /// <summary>The run is over: the alley as it was.</summary>
        public void Clear()
        {
            if (Exists)
                SetUp();
        }

        /// <summary>Over goes a skittle (now, this way) - and it may take others standing in its way with it, a moment later.</summary>
        void Fell(Pin p, Vector3 way, bool foul)
        {
            if (p.Down)
                return;
            p.Down = true;
            p.Foul = foul;
            p.FallAt = -1f;
            p.Dir = way.sqrMagnitude > 0.01f ? Flat(way).normalized : _dir;
            Sound.Play(Sfx.Thud, p.At, 0.7f, 1.3f + Random.value * 0.4f);
            foreach (var q in _pins)
            {
                if (q.Down || q.FallAt >= 0f || !InTheWay(q.At - p.At, p.Dir) || Random.value > Topples)
                    continue;
                q.FallAt = Time.time + 0.12f;
                q.Dir = Flat(q.At - p.At).normalized;
                q.Foul = foul;
            }
        }

        public void Tick(float dt, PlayerCar car, Vector3? where)
        {
            if (!Exists)
                return;
            // Skittles due to fall, falling, and lying.
            bool settling = false;
            foreach (var p in _pins)
            {
                if (p.FallAt >= 0f)
                {
                    settling = true;
                    if (Time.time >= p.FallAt)
                        Fell(p, p.Dir, p.Foul);
                }
                if (!p.Down || p.Fall >= 1f)
                    continue;
                settling = true;
                p.Fall = Mathf.Min(1f, p.Fall + dt / 0.3f);
                p.T.rotation = Quaternion.AngleAxis(p.Fall * 86f, Vector3.Cross(Vector3.up, p.Dir));
            }
            if (_state == State.Resting)
            {
                if ((_rest -= dt) <= 0f)
                    SetUp();
                return;
            }
            bool driving = car != null && !car.Flying && !car.Hidden && !car.IsBoatHull && !car.InCannonFlight;
            if (driving && car != _boxOf)
            {
                _boxOf = car;
                _box = car.GetComponent<BoxCollider>();
            }
            // The car itself among the skittles: over they go, but they do not count.
            if (driving && !car.Hopping)
                foreach (var p in _pins)
                {
                    if (p.Down)
                        continue;
                    var nearest = _box != null ? _box.ClosestPoint(p.At + Vector3.up * car.transform.position.y) : car.transform.position;
                    if (Flat(nearest - p.At).sqrMagnitude < PinRadius * PinRadius * 1.6f)
                        Fell(p, car.Velocity, true);
                }
            if (_state == State.Ready)
            {
                // Into the tumbleweed: off it rolls, the way the car was going and a little faster.
                if (driving && !car.Hopping && car.Speed >= BowlSpeed)
                {
                    var nearest = _box != null ? _box.ClosestPoint(_ballAt + Vector3.up * car.transform.position.y) : car.transform.position;
                    if (Flat(nearest - _ballAt).sqrMagnitude < BallRadius * BallRadius)
                    {
                        _state = State.Rolling;
                        _t = 0f;
                        _stopped = -1f;
                        _ballVel = Flat(car.Velocity).normalized * RollSpeed(car.Speed);
                        Sound.Play(Sfx.Whoosh, _ballAt, 0.8f, 0.8f);
                        Effects.Dust(_ballAt, _ballVel.normalized * 3f);
                        Bowled?.Invoke();
                    }
                }
                // (Skittles knocked down by the car with nothing bowled: set up again after a rest.)
                if (_state == State.Ready && !settling && Standing < Pins)
                {
                    _state = State.Resting;
                    _rest = Rests * 0.5f;
                    Counted?.Invoke(0, Pins - Standing);
                }
                return;
            }
            // Rolling: the tumbleweed on its way, slowing; whatever it touches goes over.
            _t += dt;
            if (_stopped < 0f)
            {
                _ballAt += _ballVel * dt;
                _ballVel *= Mathf.Max(0f, 1f - Slows * dt);
                _ball.position = _ballAt + Vector3.up * (World.LotGround + BallRadius + Mathf.Abs(Mathf.Sin(_t * 9f)) * 0.25f);
                if (_ballVel.sqrMagnitude > 0.01f)
                    _ball.Rotate(Vector3.Cross(Vector3.up, _ballVel.normalized), _ballVel.magnitude * dt / BallRadius * Mathf.Rad2Deg, Space.World);
                foreach (var p in _pins)
                    if (!p.Down && Hits(Flat(p.At - _ballAt).magnitude))
                    {
                        Fell(p, Flat(p.At - _ballAt) + _ballVel.normalized * 2f, false);
                        _ballVel *= 1f - PerPinSlows;
                    }
                var off = _ballAt - _centre;
                bool gone = Mathf.Abs(off.x) > World.Lot * 0.5f + 6f || Mathf.Abs(off.z) > World.Lot * 0.5f + 6f;
                if (gone || _ballVel.magnitude < 2f || _t > RollTime)
                {
                    _stopped = Time.time;
                    if (gone)
                        _ball.gameObject.SetActive(false);
                }
                return;
            }
            // Stopped (or gone): when the last skittle has finished falling, count them.
            if (settling || Time.time - _stopped < 0.6f)
                return;
            int pins = 0, fouls = 0;
            foreach (var p in _pins)
            {
                if (!p.Down)
                    continue;
                if (p.Foul)
                    fouls++;
                else
                    pins++;
            }
            _state = State.Resting;
            _rest = Rests;
            Counted?.Invoke(pins, fouls);
        }
    }
}
