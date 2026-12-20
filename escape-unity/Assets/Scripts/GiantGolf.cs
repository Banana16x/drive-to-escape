using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Giant golf: out in the desert, a strip of green fairway with a golf ball the size of a small car on a
    /// tee at one end and a green with a hole and a flag at the other. Ram the ball and it flies the way the
    /// car was going - further the faster it was hit - comes down, rolls on a little and stops. Where it stops
    /// is the score: in the rough, on the fairway, on the green - or in the hole. Then it is back on its tee.
    /// The ball is moved by this script, not physics; nothing here is solid. Which block of desert, and which
    /// way the hole lies, come from the map seed.
    /// </summary>
    public class GiantGolf : MonoBehaviour
    {
        public const int HoleBonus = 250, GreenBonus = 50, FairwayBonus = 15;
        public const float HoleOut = 20f, BallSize = 2.4f, Reach = 2.7f, RamSpeed = 5f, PerSpeed = 2.2f, MinCarry = 8f, MaxCarry = 62f, RollOn = 0.15f, RollTime = 1.1f,
            HoleRadius = 2.5f, GreenRadius = 8f, FairwayHalf = 5f, PaysEvery = 25f, BackAfter = 3.5f, Footprint = 27f, KeepClear = 36f, Reaches = World.Lot * 0.5f + World.TileSize - 2f;

        enum State { OnTee, Flying, Rolling, Resting }

        World _world;
        Vector3 _centre, _dir, _tee, _hole, _from, _to, _rollTo, _pos;
        Transform _ball, _flag;
        State _state;
        float _t, _flight, _ready = -999f, _rest, _wave;
        bool _holed;

        public bool Exists { get; private set; }
        public Vector3 Centre => _centre;
        public Vector3 Tee => _tee;
        public Vector3 Hole => _hole;
        /// <summary>The way from the tee to the hole.</summary>
        public Vector3 Direction => _dir;
        public Vector3 BallAt => _pos;
        public bool OnTee => Exists && _state == State.OnTee;
        public int Shots { get; private set; }

        /// <summary>The ball has been hit.</summary>
        public event System.Action Struck;
        /// <summary>It has stopped: what to call the shot, and what it pays (0: nothing this time).</summary>
        public event System.Action<string, int> Stopped;
        public int HolesInOne { get; private set; }

        /// <summary>How far a ball hit by a car going this fast carries before it comes down.</summary>
        public static float CarryFor(float speed) => Mathf.Clamp(speed * PerSpeed, MinCarry, MaxCarry);

        /// <summary>How long a carry of this length takes.</summary>
        public static float FlightTime(float carry) => 0.9f + carry / 30f;

        /// <summary>How high the ball is, this far (0-1) through a carry of this length.</summary>
        public static float HeightAt(float through, float carry) => 4f * (carry * 0.28f) * through * (1f - through);

        /// <summary>What a ball that stops this far from the hole, this far to the side of the fairway's line and this far along it, pays.</summary>
        public static int PrizeFor(float fromHole, float aside, float along) =>
            fromHole <= HoleRadius ? HoleBonus : fromHole <= GreenRadius ? GreenBonus : Mathf.Abs(aside) <= FairwayHalf && along > 3f && along < HoleOut * 2f ? FairwayBonus : 0;

        /// <summary>
        /// What a shot worth this much really pays: the first hole in one of a run pays in full whenever it comes; after
        /// that a hole is worth what the green is, and nothing pays again until the last paid shot is PaysEvery old.
        /// </summary>
        public static int Pays(int worth, int holesBefore, float sinceLastPaid) =>
            worth == HoleBonus && holesBefore == 0 ? HoleBonus : sinceLastPaid < PaysEvery ? 0 : Mathf.Min(worth, GreenBonus);

        /// <summary>What to call it.</summary>
        public static string Call(float fromHole, float aside, float along) =>
            fromHole <= HoleRadius ? "HOLE IN ONE!" : fromHole <= GreenRadius ? "ON THE GREEN" : PrizeFor(fromHole, aside, along) > 0 ? "ON THE FAIRWAY" : "IN THE ROUGH";

        /// <summary>
        /// Which block of desert: one with nothing solid on it, not the airport, away from the railway and from
        /// everything in avoid. dir: the way from the tee to the hole (the course lies across the middle of the block).
        /// Seeded.
        /// </summary>
        public static bool Place(World world, int seed, IEnumerable<Vector3> avoid, out Vector3 centre, out Vector3 dir)
        {
            var rng = new System.Random(seed ^ 0x601F);
            centre = default;
            dir = Vector3.right;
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
            foreach (var c in blocks)
            {
                var d = Quaternion.Euler(0f, rng.Next(4) * 90f, 0f) * Vector3.forward;
                // (Nothing solid anywhere on the course - laying it out clears the scenery off it, and a mesa must not go that way.)
                if (World.IsBlocked(c, Footprint) || world.NearRail(c, 30f) || keep.Exists(k => Vector3.Distance(new Vector3(k.x, 0f, k.z), c) < KeepClear))
                    continue;
                bool clear = true;
                foreach (float s in new[] { -HoleOut, -HoleOut * 0.5f, 0f, HoleOut * 0.5f, HoleOut })
                    clear &= !World.IsBlocked(c + d * s, GreenRadius + 1f) && world.DistrictAt(c + d * s) == District.Desert && !world.IsWater(c + d * s, 4f);
                if (!clear)
                    continue;
                centre = c;
                dir = new Vector3(Mathf.Round(d.x), 0f, Mathf.Round(d.z));
                return true;
            }
            return false;
        }

        public void Init(World world, int seed, IEnumerable<Vector3> avoid)
        {
            _world = world;
            if (!Place(world, seed, avoid, out _centre, out _dir))
                return;
            _tee = _centre - _dir * HoleOut;
            _hole = _centre + _dir * HoleOut;
            world.ClearScenery(_centre, Footprint);
            var fairway = Materials.For(Palette.Hex("6FC24A"));
            var green = Materials.For(Palette.Hex("3FA83A"));
            var dark = Materials.For(Palette.Hex("15171C"));
            var white = Materials.For(Palette.Hex("F7F3E8"));
            var red = Materials.For(Palette.Hex("E8323C"));
            var dimple = Materials.For(Palette.Hex("C9CED6"));
            var root = new GameObject("GolfCourse").transform;
            root.SetParent(transform, false);
            root.SetPositionAndRotation(_centre + Vector3.up * World.LotGround, Quaternion.LookRotation(_dir));       // local z runs from the tee to the hole
            // The fairway, the tee box, the green, the hole and its flag.
            Part(root, PrimitiveType.Cube, new Vector3(0f, 0.02f, 0f), new Vector3(FairwayHalf * 2f, 0.03f, HoleOut * 2f + 4f), fairway, false);
            Part(root, PrimitiveType.Cube, new Vector3(0f, 0.04f, -HoleOut), new Vector3(5f, 0.04f, 5f), green, false);
            Part(root, PrimitiveType.Cylinder, new Vector3(0f, 0.04f, HoleOut), new Vector3(GreenRadius * 2f, 0.02f, GreenRadius * 2f), green, false);
            Part(root, PrimitiveType.Cylinder, new Vector3(0f, 0.07f, HoleOut), new Vector3(HoleRadius * 1.5f, 0.02f, HoleRadius * 1.5f), dark, false);
            Part(root, PrimitiveType.Cylinder, new Vector3(0f, 0.5f, -HoleOut), new Vector3(0.5f, 0.5f, 0.5f), red, true);       // the tee peg
            _flag = new GameObject("Flag").transform;
            _flag.SetParent(root, false);
            _flag.localPosition = new Vector3(2.2f, 0f, HoleOut);
            Part(_flag, PrimitiveType.Cylinder, new Vector3(0f, 3.2f, 0f), new Vector3(0.16f, 3.2f, 0.16f), white, true);
            Part(_flag, PrimitiveType.Cube, new Vector3(0.95f, 5.6f, 0f), new Vector3(1.8f, 1.2f, 0.08f), red, true);
            // The ball (white, with a scatter of dimples so that it can be seen to spin).
            _ball = new GameObject("GolfBall").transform;
            _ball.SetParent(transform, false);
            Part(_ball, PrimitiveType.Sphere, Vector3.zero, Vector3.one * BallSize, white, true);
            var rng = new System.Random(7);
            for (int i = 0; i < 26; i++)
            {
                var n = new Vector3((float)rng.NextDouble() - 0.5f, (float)rng.NextDouble() - 0.5f, (float)rng.NextDouble() - 0.5f).normalized;
                Part(_ball, PrimitiveType.Sphere, n * (BallSize * 0.47f), Vector3.one * 0.34f, dimple, false);
            }
            Exists = true;
            ToTee();
        }

        static Transform Part(Transform parent, PrimitiveType type, Vector3 local, Vector3 size, Material mat, bool shadow)
        {
            var go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            if (!shadow)
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go.transform;
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        void ToTee()
        {
            _state = State.OnTee;
            _holed = false;
            _pos = _tee;
            _ball.gameObject.SetActive(true);
            _ball.localScale = Vector3.one;
            _ball.SetPositionAndRotation(_tee + Vector3.up * (World.LotGround + 1f + BallSize * 0.5f), Quaternion.identity);
        }

        /// <summary>
        /// Can the ball lie here? Not in anything solid, in the water, or in a cactus or a rock (which have no walls) -
        /// and not beyond the roads round its own block, where other people's things are.
        /// </summary>
        bool CanLie(Vector3 p) => OnOwnBlock(_centre, p) && !World.IsBlocked(p, BallSize * 0.6f) && !_world.IsWater(p, 1f) && !_world.NearScenery(p, BallSize * 0.5f);

        /// <summary>Is a point on the course's own block or the roads round it?</summary>
        public static bool OnOwnBlock(Vector3 centre, Vector3 p) => Mathf.Abs(p.x - centre.x) <= Reaches && Mathf.Abs(p.z - centre.z) <= Reaches;

        public void Tick(float dt, PlayerCar car, Vector3? where)
        {
            if (!Exists)
                return;
            _wave += dt;
            _flag.localRotation = Quaternion.Euler(0f, Mathf.Sin(_wave * 1.7f) * 12f, 0f);
            switch (_state)
            {
                case State.OnTee:
                    if (car == null || car.Flying || car.Hidden || car.IsBoatHull || car.Altitude > 1.5f || car.Speed < RamSpeed)
                        break;
                    var to = Flat(_tee - car.transform.position);
                    if (to.sqrMagnitude > Reach * Reach || Vector3.Dot(Flat(car.Velocity), to) <= 0f)
                        break;
                    // Hit: off the way the car is going, as far as its speed sends it - short of anything solid.
                    var way = Flat(car.Velocity).normalized;
                    float carry = CarryFor(car.Speed);
                    while (carry > 4f && (!CanLie(_tee + way * carry) || !CanLie(_tee + way * (carry * (1f + RollOn * 0.5f))) || !CanLie(_tee + way * (carry * (1f + RollOn)))))
                        carry -= 2f;
                    _from = _tee;
                    _to = _tee + way * carry;
                    _rollTo = _tee + way * (carry * (1f + RollOn));
                    _flight = FlightTime(carry);
                    _t = 0f;
                    _state = State.Flying;
                    Shots++;
                    Sound.Play(Sfx.Impact, _tee, 0.9f, 1.5f);
                    Sound.Play(Sfx.Whoosh, _tee, 0.7f, 1.2f);
                    Effects.Dust(_tee, way * 4f);
                    Struck?.Invoke();
                    break;
                case State.Flying:
                {
                    _t += dt;
                    float through = Mathf.Clamp01(_t / _flight);
                    _pos = Vector3.Lerp(_from, _to, through);
                    float lift = HeightAt(through, (_to - _from).magnitude) + (1f - through) * 1f;
                    _ball.position = _pos + Vector3.up * (World.LotGround + BallSize * 0.5f + lift);
                    _ball.Rotate(Vector3.Cross(Vector3.up, (_to - _from).normalized), dt * 500f, Space.World);
                    if (through < 1f)
                        break;
                    _state = State.Rolling;
                    _t = 0f;
                    Sound.Play(Sfx.Thud, _pos, 0.8f, 1.1f);
                    Effects.Dust(_pos, Vector3.up * 2f);
                    break;
                }
                case State.Rolling:
                {
                    _t += dt;
                    float k = Mathf.Clamp01(_t / RollTime);
                    float eased = 1f - (1f - k) * (1f - k);
                    _pos = Vector3.Lerp(_to, _rollTo, eased);
                    _ball.position = _pos + Vector3.up * (World.LotGround + BallSize * 0.5f);
                    _ball.Rotate(Vector3.Cross(Vector3.up, (_rollTo - _to).normalized), dt * 300f * (1f - k), Space.World);
                    // Rolling over the hole: in it goes.
                    bool over = Flat(_pos - _hole).sqrMagnitude <= HoleRadius * HoleRadius;
                    if (k < 1f && !over)
                        break;
                    _state = State.Resting;
                    _rest = 0f;
                    _holed = over;
                    var rel = Flat(_pos - _tee);
                    float fromHole = Flat(_pos - _hole).magnitude, along = Vector3.Dot(rel, _dir), aside = Vector3.Dot(rel, Vector3.Cross(Vector3.up, _dir));
                    int prize = Pays(PrizeFor(fromHole, aside, along), HolesInOne, Time.time - _ready);
                    if (prize > 0)
                        _ready = Time.time;         // (_ready: when a shot last paid)
                    if (_holed)
                        HolesInOne++;
                    if (_holed)
                    {
                        Sound.Play(Sfx.Quest, null, 0.9f);
                        Effects.Sparkle(_hole + Vector3.up * 2f, Palette.Hex("F2C230"), 30, 6f, Vector3.up * 5f);
                    }
                    Stopped?.Invoke(Call(fromHole, aside, along), prize);
                    break;
                }
                case State.Resting:
                    _rest += dt;
                    if (_holed)
                    {
                        // Down the hole.
                        _pos = Vector3.Lerp(_pos, _hole, dt * 6f);
                        _ball.position = _pos + Vector3.up * (World.LotGround + BallSize * 0.5f - Mathf.Min(_rest, 1f) * BallSize);
                        _ball.localScale = Vector3.one * Mathf.Clamp01(1.2f - _rest);
                    }
                    if (_rest >= BackAfter)
                    {
                        Effects.Sparkle(_tee + Vector3.up * 2f, Palette.White, 10, 2f, Vector3.up * 2f);
                        Sound.Play(Sfx.Pop, _tee, 0.6f, 1.2f);
                        ToTee();
                    }
                    break;
            }
        }
    }
}
