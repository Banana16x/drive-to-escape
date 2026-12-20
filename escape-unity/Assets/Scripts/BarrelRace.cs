using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// The barrel race: a rodeo course in a farm field - a gate with a chequered banner, and beyond it three
    /// giant barrels in a triangle. Drive in through the gate and the clock starts: go right round each of
    /// the three barrels (either way, any order) and get back out through the gate before the time runs out.
    /// The more time left, the more it pays. Touch a barrel and it goes over, which costs three seconds.
    /// Nothing here is solid. Then the course is left alone a while. Which field comes from the map seed.
    /// </summary>
    public class BarrelRace : MonoBehaviour
    {
        public const int Barrels = 3, BasePrize = 60, PerSecond = 10, MostPrize = 160;
        public const float GateHalf = 5f, FirstRow = 10f, Aside = 6.5f, LastRow = 24f, Zone = 6f, Round = 270f, BarrelRadius = 0.9f, TimeLimit = 22f, Penalty = 3f, Warn = 5f, Rests = 25f,
            StartSpeed = 3f, LeavesAt = 60f, KeepClear = 30f, CowsClear = 36f, FromStart = 100f;

        enum State { Idle, Racing, Resting }

        class Barrel
        {
            public Vector3 At;
            public Transform Body, Flag;
            public bool Done, Down;
            public float Turned, Last;     // degrees gone round it so far; the bearing of the car last frame
            public bool Near;
        }

        Vector3 _origin, _dir, _side;
        readonly Barrel[] _barrels = new Barrel[Barrels];
        Material _flagOff, _flagOn;
        PlayerCar _boxOf;
        BoxCollider _box;
        State _state;
        float _clock, _rest, _wasAlong, _wasAside;
        bool _hadAlong;
        int _done;

        public bool Exists { get; private set; }
        /// <summary>The middle of the gate, and the way in.</summary>
        public Vector3 Gate => _origin;
        public Vector3 Dir => _dir;
        /// <summary>The middle of the course.</summary>
        public Vector3 Centre => _origin + _dir * (LastRow * 0.6f);
        public Vector3 BarrelSpot(int i) => BarrelAt(_origin, _dir, i);
        public bool Racing => _state == State.Racing;
        public float TimeLeft => Racing ? Mathf.Max(0f, _clock) : 0f;
        public int Rounded => _done;

        /// <summary>In through the gate: the clock is running.</summary>
        public event System.Action Started;
        /// <summary>A barrel has been gone right round (how many that makes).</summary>
        public event System.Action<int> RoundedOne;
        /// <summary>A barrel has been knocked over.</summary>
        public event System.Action Knocked;
        /// <summary>Five seconds left.</summary>
        public event System.Action Hurry;
        /// <summary>Out through the gate with all three done: the time left, and what it pays.</summary>
        public event System.Action<float, int> Finished;
        /// <summary>The race is off: the time ran out (false), or the car left (true).</summary>
        public event System.Action<bool> Failed;

        /// <summary>Where barrel i stands: two side by side a little way in from the gate, the third beyond them in the middle.</summary>
        public static Vector3 BarrelAt(Vector3 gate, Vector3 dir, int i)
        {
            var side = Vector3.Cross(Vector3.up, dir);
            return i == 0 ? gate + dir * FirstRow - side * Aside : i == 1 ? gate + dir * FirstRow + side * Aside : gate + dir * LastRow;
        }

        /// <summary>What finishing with this much time left pays.</summary>
        public static int PrizeFor(float timeLeft) => Mathf.Min(MostPrize, BasePrize + PerSecond * Mathf.Max(0, Mathf.FloorToInt(timeLeft)));

        /// <summary>
        /// Through the gate? +1 in, -1 out, 0 neither: the car's distance past the gate line before and now, and how far
        /// it is to the side of the middle of the gate.
        /// </summary>
        public static int Through(float before, float now, float aside) => Mathf.Abs(aside) >= GateHalf ? 0 : before < 0f && now >= 0f ? 1 : before >= 0f && now < 0f ? -1 : 0;

        /// <summary>How much further round a barrel the car has gone: the change in its bearing from the barrel, in degrees, the short way.</summary>
        public static float Swept(float lastBearing, float bearing) => Mathf.DeltaAngle(lastBearing, bearing);

        /// <summary>Is that right round it?</summary>
        public static bool IsRound(float turned) => Mathf.Abs(turned) >= Round;

        /// <summary>
        /// Where: half of a farm field, away from its barn - the gate towards one end, the barrels up the middle - on
        /// open ground, away from the railway, the water, the start, the cattle and everything in avoid. Seeded.
        /// </summary>
        public static bool Place(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid, IEnumerable<Vector3> grazing, out Vector3 gate, out Vector3 dir)
        {
            var rng = new System.Random(seed ^ 0xBA22E1);
            gate = default;
            dir = Vector3.forward;
            var keep = new List<Vector3>();
            if (avoid != null)
                keep.AddRange(avoid);
            var cows = new List<Vector3>();
            if (grazing != null)
                cows.AddRange(grazing);
            var blocks = new List<Vector3>();
            for (int by = 0; by < World.BlocksPerSide; by++)
                for (int bx = 0; bx < World.BlocksPerSide; bx++)
                {
                    var c = World.BlockCenter(bx, by);
                    c.y = 0f;
                    if (world.DistrictAt(c) == District.Farm)
                        blocks.Add(c);
                }
            for (int i = blocks.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (blocks[i], blocks[j]) = (blocks[j], blocks[i]);
            }
            // (Eight ways to lay it in a field: in either half, across either axis, facing either way.)
            var halves = new[] { new Vector3(-10f, 0f, 0f), new Vector3(10f, 0f, 0f), new Vector3(0f, 0f, -10f), new Vector3(0f, 0f, 10f) };      // (in from the fence along the edge of the field)
            foreach (var c in blocks)
            {
                int first = rng.Next(8);
                if (world.NearRail(c, 30f) || world.IsWater(c, World.Lot * 0.5f) || Vector3.Distance(c, new Vector3(start.x, 0f, start.z)) < FromStart
                    || cows.Exists(o => Vector3.Distance(new Vector3(o.x, 0f, o.z), c) < CowsClear))
                    continue;
                for (int k = 0; k < 8; k++)
                {
                    int way = (first + k) % 8;
                    var h = halves[way / 2];
                    var d = (h.x != 0f ? Vector3.forward : Vector3.right) * (way % 2 == 0 ? 1f : -1f);
                    var g = c + h - d * 17f;
                    var middle = g + d * (LastRow * 0.6f);
                    bool open = !World.IsBlocked(g, 5f) && !World.IsBlocked(middle, 8f) && !keep.Exists(o => Vector3.Distance(new Vector3(o.x, 0f, o.z), middle) < KeepClear);
                    for (int i = 0; i < Barrels && open; i++)
                    {
                        var b = BarrelAt(g, d, i);
                        open = !World.IsBlocked(b, Zone + 0.5f) && world.DistrictAt(b) == District.Farm && world.TileAt(World.TileOf(b)) == Tile.Lot;
                    }
                    open = open && world.TileAt(World.TileOf(g)) == Tile.Lot && world.TileAt(World.TileOf(g + d * (LastRow + Zone))) == Tile.Lot && world.DistrictAt(g) == District.Farm;
                    if (!open)
                        continue;
                    gate = g;
                    dir = d;
                    return true;
                }
            }
            return false;
        }

        public void Init(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid, IEnumerable<Vector3> grazing)
        {
            if (!Place(world, seed, start, avoid, grazing, out _origin, out _dir))
                return;
            _side = Vector3.Cross(Vector3.up, _dir);
            world.ClearScenery(Centre, LastRow * 0.6f + Zone);
            world.ClearScenery(_origin, GateHalf + 2f);
            var white = Materials.For(Palette.Hex("F7F3E8"));
            var dark = Materials.For(Palette.Hex("23262E"));
            var wood = Materials.For(Palette.Hex("8A5A2E"));
            _flagOff = Materials.For(Palette.Hex("E8323C"));
            _flagOn = Materials.Emissive(Palette.Hex("2FBF71"), 1.6f);
            var colours = new[] { Palette.Hex("E8323C"), Palette.Hex("2F6FD8"), Palette.Hex("FFD21F") };
            // The gate: two posts and a chequered banner between them.
            var gate = new GameObject("BarrelGate").transform;
            gate.SetParent(transform, false);
            gate.SetPositionAndRotation(_origin + Vector3.up * World.LotGround, Quaternion.LookRotation(_dir));
            foreach (float x in new[] { -1f, 1f })
                Part(gate, PrimitiveType.Cube, new Vector3(x * GateHalf, 2.5f, 0f), new Vector3(0.4f, 5f, 0.4f), wood);
            for (int k = 0; k < 10; k++)
                for (int row = 0; row < 2; row++)
                    Part(gate, PrimitiveType.Cube, new Vector3(-GateHalf + 0.5f + k, 4.4f + row * 0.5f, 0f), new Vector3(1f, 0.5f, 0.12f), (k + row) % 2 == 0 ? white : dark);
            // The barrels (drawn big): a drum in its colour with two white bands, and a flag on a pole that goes green when it has been rounded.
            for (int i = 0; i < Barrels; i++)
            {
                var b = new Barrel { At = BarrelAt(_origin, _dir, i) };
                b.Body = new GameObject("Barrel").transform;
                b.Body.SetParent(transform, false);
                b.Body.position = b.At + Vector3.up * World.LotGround;
                Part(b.Body, PrimitiveType.Cylinder, new Vector3(0f, 1.1f, 0f), new Vector3(BarrelRadius * 2f, 1.1f, BarrelRadius * 2f), Materials.For(colours[i]));
                foreach (float y in new[] { 0.6f, 1.6f })
                    Part(b.Body, PrimitiveType.Cylinder, new Vector3(0f, y, 0f), new Vector3(BarrelRadius * 2f + 0.08f, 0.1f, BarrelRadius * 2f + 0.08f), white);
                Part(b.Body, PrimitiveType.Cube, new Vector3(0f, 3.2f, 0f), new Vector3(0.12f, 2f, 0.12f), dark);
                b.Flag = Part(b.Body, PrimitiveType.Cube, new Vector3(0.6f, 3.8f, 0f), new Vector3(1.2f, 0.7f, 0.08f), _flagOff);
                _barrels[i] = b;
            }
            Exists = true;
        }

        static Transform Part(Transform parent, PrimitiveType type, Vector3 local, Vector3 size, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return go.transform;
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        /// <summary>Every barrel standing, every flag red, no race on.</summary>
        void Reset_()
        {
            _done = 0;
            foreach (var b in _barrels)
            {
                b.Done = b.Down = b.Near = false;
                b.Turned = 0f;
                b.Body.SetPositionAndRotation(b.At + Vector3.up * World.LotGround, Quaternion.identity);
                b.Flag.GetComponent<MeshRenderer>().sharedMaterial = _flagOff;
            }
        }

        /// <summary>The run is over: the course as it was.</summary>
        public void Clear()
        {
            if (!Exists)
                return;
            _state = State.Idle;
            _hadAlong = false;
            Reset_();
        }

        void End()
        {
            _state = State.Resting;
            _rest = Rests;
        }

        public void Tick(float dt, PlayerCar car, Vector3? where)
        {
            if (!Exists)
                return;
            if (_state == State.Resting && (_rest -= dt) <= 0f)
            {
                _state = State.Idle;
                Reset_();
            }
            bool driving = car != null && !car.Flying && !car.Hidden && !car.IsBoatHull && !car.InCannonFlight;
            if (!driving)
            {
                _hadAlong = false;
                if (_state == State.Racing)
                {
                    End();
                    Failed?.Invoke(true);
                }
                return;
            }
            // Through the gate?
            var rel = car.transform.position - _origin;
            float along = Vector3.Dot(rel, _dir), aside = Vector3.Dot(rel, _side);
            // (A hop over the line is seen when the car comes down: where it was is only noted on the ground.)
            // (...and it is between the posts or not where its path crossed the line, not where it landed.)
            float crossedAt = aside;
            if (_hadAlong && (_wasAlong < 0f) != (along < 0f) && !Mathf.Approximately(_wasAlong, along))
                crossedAt = Mathf.Lerp(_wasAside, aside, _wasAlong / (_wasAlong - along));
            int through = _hadAlong && !car.Hopping ? Through(_wasAlong, along, crossedAt) : 0;
            if (!car.Hopping)
            {
                _wasAlong = along;
                _wasAside = aside;
                _hadAlong = true;
            }
            if (_state == State.Idle)
            {
                if (through > 0 && car.Speed >= StartSpeed)
                {
                    _state = State.Racing;
                    _clock = TimeLimit;
                    Reset_();
                    Sound.Play(Sfx.Note, _origin, 1f, 1.5f);
                    Started?.Invoke();
                }
                return;
            }
            if (_state != State.Racing)
                return;
            float before = _clock;
            _clock -= dt;
            if (before > Warn && _clock <= Warn)
                Hurry?.Invoke();
            if (_clock <= 0f)
            {
                End();
                Sound.Play(Sfx.Thud, _origin, 0.8f, 0.6f);
                Failed?.Invoke(false);
                return;
            }
            if (Flat(car.transform.position - Centre).sqrMagnitude > LeavesAt * LeavesAt)
            {
                End();
                Failed?.Invoke(true);
                return;
            }
            if (car != _boxOf)
            {
                _boxOf = car;
                _box = car.GetComponent<BoxCollider>();
            }
            foreach (var b in _barrels)
            {
                var to = Flat(car.transform.position - b.At);
                // Touched: over it goes (once a race), and the clock pays for it.
                if (!b.Down && !car.Hopping)
                {
                    var nearest = _box != null ? _box.ClosestPoint(b.At + Vector3.up * car.transform.position.y) : car.transform.position;
                    if (Flat(nearest - b.At).sqrMagnitude < BarrelRadius * BarrelRadius)
                    {
                        b.Down = true;
                        var away = to.sqrMagnitude > 0.01f ? -to.normalized : _dir;
                        // (On its side on the ground, not half sunk in it.)
                        b.Body.SetPositionAndRotation(b.At + Vector3.up * (World.LotGround + BarrelRadius * 0.95f), Quaternion.AngleAxis(84f, Vector3.Cross(Vector3.up, away)));
                        if (_clock > Warn && _clock - Penalty <= Warn && _clock - Penalty > 0f)
                            Hurry?.Invoke();
                        _clock -= Penalty;
                        Sound.Play(Sfx.Thud, b.At, 0.9f, 1.1f);
                        Effects.Dust(b.At, away * 3f);
                        Knocked?.Invoke();
                    }
                }
                // Round it: the bearing of the car from the barrel, added up for as long as the car stays close.
                if (to.sqrMagnitude > Zone * Zone || to.sqrMagnitude < 0.04f)
                {
                    b.Near = false;
                    if (!b.Done)
                        b.Turned = 0f;
                    continue;
                }
                float bearing = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
                if (b.Near && !b.Done)
                {
                    b.Turned += Swept(b.Last, bearing);
                    if (IsRound(b.Turned))
                    {
                        b.Done = true;
                        _done++;
                        b.Flag.GetComponent<MeshRenderer>().sharedMaterial = _flagOn;
                        Sound.Play(Sfx.Note, b.At, 1f, Mathf.Pow(2f, _done * 4 / 12f));
                        RoundedOne?.Invoke(_done);
                    }
                }
                b.Last = bearing;
                b.Near = true;
            }
            // Back out through the gate with all three done: home.
            if (through < 0 && _done >= Barrels)
            {
                float left = Mathf.Max(0f, _clock);
                End();
                Sound.Play(Sfx.Jingle, _origin, 1f, 1f);
                Finished?.Invoke(left, PrizeFor(left));
            }
        }
    }
}
