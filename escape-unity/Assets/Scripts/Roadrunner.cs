using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// The roadrunner: a giant brown desert bird, taller than a car is long - crest up, long tail - standing on the shoulder of a long
    /// straight desert road, just past a junction. Come up behind it at any speed and it is off, sprinting
    /// down the shoulder for the junction at the far end of the stretch - very nearly as fast as a car flat
    /// out. Be over the line before it for a prize. Either way it stops there to get its breath back, and the
    /// next race is back the other way. It is not solid, and never in the way. Which road comes from the map
    /// seed.
    /// </summary>
    public class Roadrunner : MonoBehaviour
    {
        public const int WinBonus = 70, MostBlocks = 3, FewestBlocks = 2;
        public const float Speed = 29f, Accel = 40f, Shoulder = 7.3f, EndGap = 12f, StartBehind = 14f, StartAhead = 4f, StartSpeed = 8f, OnRoad = 9f, NearRoad = 20f, Rests = 30f,
            FromStart = 150f, Scale = 1.8f;

        enum State { Waiting, Racing, RunningOn, Resting }

        Vector3 _from, _dir, _side;
        float _length, _s, _v, _rest, _stride, _dust, _turn;
        int _way = 1;
        State _state;
        Transform _bird, _legL, _legR, _neck, _tail;

        public bool Exists { get; private set; }
        /// <summary>The middle of the junction the stretch starts from, the way it runs, and how long it is (to the middle of the far junction).</summary>
        public Vector3 From => _from;
        public Vector3 Along => _dir;
        public float Length => _length;
        /// <summary>Where the bird is.</summary>
        public Vector3 Position => SpotAt(_from, _dir, _side, _s);
        /// <summary>The way the next race (or this one) goes: +1 along, -1 back.</summary>
        public int Way => _way;
        public bool Racing => _state == State.Racing;
        public bool Waiting => _state == State.Waiting;
        public int Races { get; private set; }

        /// <summary>It is off: the race is on.</summary>
        public event System.Action Off;
        /// <summary>The race is over: did the car win?</summary>
        public event System.Action<bool> Over;

        /// <summary>Where the bird is when it is this far along the stretch: on the shoulder of the road.</summary>
        public static Vector3 SpotAt(Vector3 from, Vector3 dir, Vector3 side, float s) => from + dir * s + side * Shoulder;

        /// <summary>How long the bird takes over a race on a stretch this long, from standing.</summary>
        public static float TimeFor(float length)
        {
            float run = Mathf.Max(0f, length - EndGap * 2f), spinUp = Speed * Speed / (2f * Accel);
            return run <= spinUp ? Mathf.Sqrt(2f * run / Accel) : Speed / Accel + (run - spinUp) / Speed;
        }

        /// <summary>Does a car that comes up behind the bird at this steady speed, and holds it, get to the line first?</summary>
        public static bool Beats(float carSpeed, float length) =>
            carSpeed >= StartSpeed && (Mathf.Max(0f, length - EndGap * 2f) + StartBehind) / carSpeed < TimeFor(length);

        /// <summary>Does a car here (so far along the stretch, so far to the side of the middle of the road, going this fast along it) set the bird off?</summary>
        public static bool SetsOff(float birdAt, int way, float carAt, float carAside, float carAlongSpeed)
        {
            float behind = (birdAt - carAt) * way;
            return behind <= StartBehind && behind >= -StartAhead && Mathf.Abs(carAside) < OnRoad && carAlongSpeed * way >= StartSpeed;
        }

        /// <summary>Is a straight stretch this many blocks long, from this junction, all open desert road?</summary>
        static bool Open(World world, int bx, int by, bool eastWest, int blocks)
        {
            if ((eastWest ? bx : by) + blocks >= World.BlocksPerSide)
                return false;
            var across = eastWest ? Vector3.forward : Vector3.right;
            for (int i = 0; i <= blocks * World.Block; i++)
            {
                var t = eastWest ? new Vector2Int(bx * World.Block + i, by * World.Block) : new Vector2Int(bx * World.Block, by * World.Block + i);
                var c = World.TileCenter(t);
                c.y = 0f;
                if (world.TileAt(t) != Tile.Road || world.IsBridge(t) || world.NearRail(c, 10f))
                    return false;
                if (i % World.Block == 0)
                    continue;       // (a junction: what matters is the stretches between)
                foreach (float k in new[] { -14f, 14f })
                    if (world.DistrictAt(c + across * k) != District.Desert || world.IsAirport(c + across * k))
                        return false;
            }
            return true;
        }

        /// <summary>
        /// Which road: a straight stretch of road with desert on both sides, three blocks long if there is one (two
        /// if not), no bridge or railway on it, not near the start. Seeded.
        /// </summary>
        public static bool Place(World world, int seed, Vector3 start, out Vector3 from, out Vector3 dir, out Vector3 side, out float length)
        {
            var rng = new System.Random(seed ^ 0x40AD5);
            from = default;
            dir = Vector3.right;
            side = Vector3.forward;
            length = 0f;
            for (int blocks = MostBlocks; blocks >= FewestBlocks; blocks--)
            {
                var found = new List<(int bx, int by, bool eastWest)>();
                for (int by = 1; by < World.BlocksPerSide; by++)
                    for (int bx = 1; bx < World.BlocksPerSide; bx++)
                        foreach (bool eastWest in new[] { true, false })
                        {
                            if (!Open(world, bx, by, eastWest, blocks))
                                continue;
                            var mid = World.TileCenter(new Vector2Int(bx * World.Block, by * World.Block)) + (eastWest ? Vector3.right : Vector3.forward) * (blocks * World.Block * World.TileSize * 0.5f);
                            if (Vector3.Distance(new Vector3(mid.x, 0f, mid.z), new Vector3(start.x, 0f, start.z)) >= FromStart)
                                found.Add((bx, by, eastWest));
                        }
                if (found.Count == 0)
                    continue;
                var pick = found[rng.Next(found.Count)];
                from = World.TileCenter(new Vector2Int(pick.bx * World.Block, pick.by * World.Block));
                from.y = 0f;
                dir = pick.eastWest ? Vector3.right : Vector3.forward;
                side = (pick.eastWest ? Vector3.forward : Vector3.right) * (rng.Next(2) == 0 ? 1f : -1f);
                length = blocks * World.Block * World.TileSize;
                return true;
            }
            return false;
        }

        public void Init(World world, int seed, Vector3 start)
        {
            if (!Place(world, seed, start, out _from, out _dir, out _side, out _length))
                return;
            var brown = Materials.For(Palette.Hex("B5722E"));
            var cream = Materials.For(Palette.Hex("FFF1CF"));
            var dark = Materials.For(Palette.Hex("2A1C14"));
            var legs = Materials.For(Palette.Hex("3F8FE0"));
            var beak = Materials.For(Palette.Hex("4A4A4A"));
            var eye = Materials.For(Palette.Hex("F28A1E"));
            _bird = new GameObject("Roadrunner").transform;
            _bird.SetParent(transform, false);
            _bird.localScale = Vector3.one * Scale;
            // (Drawn big: taller than a car is long, to be seen from the air. Local z is the way it faces.)
            Part(_bird, PrimitiveType.Sphere, new Vector3(0f, 1.55f, 0f), new Vector3(0.95f, 0.9f, 1.7f), brown, Quaternion.identity);
            Part(_bird, PrimitiveType.Sphere, new Vector3(0f, 1.4f, 0.15f), new Vector3(0.8f, 0.7f, 1.3f), cream, Quaternion.identity);
            foreach (float x in new[] { -1f, 1f })
                Part(_bird, PrimitiveType.Cube, new Vector3(x * 0.46f, 1.65f, -0.1f), new Vector3(0.1f, 0.5f, 1.2f), dark, Quaternion.Euler(-8f, 0f, 0f));      // folded wings
            _tail = new GameObject("Tail").transform;
            _tail.SetParent(_bird, false);
            _tail.localPosition = new Vector3(0f, 1.75f, -0.75f);
            Part(_tail, PrimitiveType.Cube, new Vector3(0f, 0f, -0.9f), new Vector3(0.34f, 0.08f, 1.9f), dark, Quaternion.identity);
            Part(_tail, PrimitiveType.Cube, new Vector3(0f, 0.02f, -1.75f), new Vector3(0.4f, 0.09f, 0.3f), cream, Quaternion.identity);
            _neck = new GameObject("Neck").transform;
            _neck.SetParent(_bird, false);
            _neck.localPosition = new Vector3(0f, 1.75f, 0.6f);
            Part(_neck, PrimitiveType.Cube, new Vector3(0f, 0.4f, 0.1f), new Vector3(0.3f, 0.9f, 0.3f), brown, Quaternion.Euler(14f, 0f, 0f));
            Part(_neck, PrimitiveType.Sphere, new Vector3(0f, 0.95f, 0.25f), new Vector3(0.6f, 0.55f, 0.75f), brown, Quaternion.identity);
            Part(_neck, PrimitiveType.Cube, new Vector3(0f, 0.92f, 0.85f), new Vector3(0.14f, 0.12f, 0.7f), beak, Quaternion.identity);
            foreach (float x in new[] { -1f, 1f })
                Part(_neck, PrimitiveType.Sphere, new Vector3(x * 0.27f, 1.02f, 0.4f), Vector3.one * 0.17f, eye, Quaternion.identity);
            for (int k = 0; k < 4; k++)
                Part(_neck, PrimitiveType.Cube, new Vector3(0f, 1.3f + k * 0.03f, 0.22f - k * 0.15f), new Vector3(0.1f, 0.42f, 0.12f), dark, Quaternion.Euler(-25f - k * 10f, 0f, 0f));       // the crest
            _legL = Leg(-0.25f, legs);
            _legR = Leg(0.25f, legs);
            _s = EndGap;
            Exists = true;
            Show(0f);
        }

        Transform Leg(float x, Material mat)
        {
            var hip = new GameObject("Leg").transform;
            hip.SetParent(_bird, false);
            hip.localPosition = new Vector3(x, 1.2f, 0f);
            Part(hip, PrimitiveType.Cube, new Vector3(0f, -0.58f, 0f), new Vector3(0.1f, 1.16f, 0.1f), mat, Quaternion.identity);
            Part(hip, PrimitiveType.Cube, new Vector3(0f, -1.16f, 0.16f), new Vector3(0.16f, 0.06f, 0.5f), mat, Quaternion.identity);
            return hip;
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

        /// <summary>The bird where it is: legs going if it is running, neck out, tail up; pecking about if it is not.</summary>
        void Show(float dt)
        {
            float fast = Mathf.Clamp01(_v / Speed);
            _stride += _v * dt * 0.7f;
            float swing = Mathf.Sin(_stride) * 55f * Mathf.Clamp01(_v / 6f);
            _legL.localRotation = Quaternion.Euler(swing, 0f, 0f);
            _legR.localRotation = Quaternion.Euler(-swing, 0f, 0f);
            bool panting = _state == State.Resting;
            float peck = _state == State.Waiting ? Mathf.Max(0f, Mathf.Sin(Time.time * 1.3f) - 0.7f) * 180f : 0f;
            _neck.localRotation = Quaternion.Euler(fast * 55f + peck + (panting ? Mathf.Sin(Time.time * 9f) * 4f : 0f), 0f, 0f);
            _tail.localRotation = Quaternion.Euler(fast * -8f + (1f - fast) * 28f + Mathf.Sin(Time.time * 2.1f) * 5f, 0f, 0f);
            // (It turns round on the spot when it stops; _turn runs from 1 down to 0 as it comes about.)
            var facing = Quaternion.LookRotation(_dir * _way) * Quaternion.Euler(0f, 180f * _turn, 0f);
            _bird.SetPositionAndRotation(Position + Vector3.up * (0.02f + Mathf.Abs(Mathf.Sin(_stride)) * 0.2f * fast), facing);
        }

        /// <summary>The run is over: the bird stands at whichever end it was heading for, ready for the next.</summary>
        public void Clear()
        {
            if (!Exists)
                return;
            if (_state == State.Racing || _state == State.RunningOn)
            {
                _s = _way > 0 ? _length - EndGap : EndGap;
                _way = -_way;
            }
            _state = State.Waiting;
            _v = 0f;
            _turn = 0f;
            Show(0f);
        }

        public void Tick(float dt, PlayerCar car, Vector3? where)
        {
            if (!Exists)
                return;
            bool driving = car != null && !car.Flying && !car.Hidden && !car.IsBoatHull;
            float carAt = 0f, carAside = 0f, carSpeed = 0f;
            if (car != null)
            {
                var rel = car.transform.position - _from;
                carAt = Vector3.Dot(rel, _dir);
                carAside = Vector3.Dot(rel, Vector3.Cross(Vector3.up, _dir));
                carSpeed = Vector3.Dot(car.Velocity, _dir);
            }
            float finish = _way > 0 ? _length - EndGap : EndGap;
            switch (_state)
            {
                case State.Waiting:
                    if (!driving || car.Hopping || !SetsOff(_s, _way, carAt, carAside, carSpeed))
                        break;
                    _state = State.Racing;
                    _v = 0f;
                    Races++;
                    Sound.Play(Sfx.Note, Position, 0.9f, 2.4f);
                    Sound.Play(Sfx.Note, Position, 0.7f, 3f);
                    Off?.Invoke();
                    break;
                case State.Racing:
                case State.RunningOn:
                {
                    _v = Mathf.MoveTowards(_v, Speed, Accel * dt);
                    _s += _way * _v * dt;
                    if ((_dust -= dt) <= 0f)
                    {
                        _dust = 0.07f;
                        Effects.Dust(Position - _dir * (_way * 0.9f), Vector3.up * 1.5f - _dir * (_way * 2f));
                    }
                    bool birdThere = (_s - finish) * _way >= 0f;
                    if (_state == State.Racing)
                    {
                        // The car over the line first (on the road or near it): it wins - and the bird runs on in to the end.
                        if (driving && (carAt - finish) * _way >= 0f && Mathf.Abs(carAside) < NearRoad)
                        {
                            _state = State.RunningOn;
                            Over?.Invoke(true);
                        }
                        else if (birdThere)
                            Over?.Invoke(false);
                    }
                    if (!birdThere)
                        break;
                    // There: it stops, comes about, and gets its breath back.
                    _s = finish;
                    _v = 0f;
                    _way = -_way;
                    _turn = 1f;
                    _rest = Rests;
                    _state = State.Resting;
                    break;
                }
                case State.Resting:
                    _turn = Mathf.MoveTowards(_turn, 0f, dt * 2f);
                    if ((_rest -= dt) <= 0f)
                        _state = State.Waiting;
                    break;
            }
            if (where.HasValue && (where.Value - Position).sqrMagnitude < 300f * 300f)
                Show(dt);
        }
    }
}
