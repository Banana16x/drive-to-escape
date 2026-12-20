using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// The tug of war: a team of four straw dummies in a park, leaning back on a thick rope whose other end
    /// lies on the grass with an iron ring on it. Drive over the ring, away from them, and the car is hooked
    /// on: now it is the car against the team. They pull back all the time and heave in rhythm; the car has
    /// to drag them, a heave at a time, until the ribbon on the rope is well over to its side - and then
    /// the whole team goes over on its face. Let them drag the car back, or take too long, and the team has
    /// won. A heavy vehicle is hard for them to hold. A police car that runs into the
    /// taut rope is tripped by it. Nothing here is solid. Which park comes from the map seed.
    /// </summary>
    public class TugOfWar : MonoBehaviour
    {
        public const int Team = 4, WinBonus = 80, TripBonus = 40, MostTripped = 2;
        public const float Rope = 9f, Slack = 1f, Win = 8f, Lose = 4f, HoldPull = 22f, HeavePull = 46f, Give = 5f, OrdinaryCar = 1.3f, HeaveEvery = 1.3f, HeaveFor = 0.4f, TimeLimit = 20f, Wide = 8f, HookRadius = 1.8f, HookSpeed = 3f, Snatch = 2f,
            Rests = 30f, StunFor = 2.5f, Spacing = 2.1f, Big = 1.4f, KeepClear = 12f, Stretch = 22f;

        enum State { Idle, Pulling, Down }

        Vector3 _home, _axis, _side;        // where the front of the team stands, the way the car pulls, and across
        readonly Transform[] _dummies = new Transform[Team];
        readonly HashSet<PoliceCar> _tripped = new();
        Transform _rope, _ribbon, _ring;
        State _state;
        float _gain, _t, _restUntil = -99f, _fall;       // _gain: how far the team has been dragged the car's way (negative: the car theirs)
        bool _taut;

        public bool Exists { get; private set; }
        /// <summary>Where the front dummy stands, and the way the car has to pull.</summary>
        public Vector3 Home => _home;
        public Vector3 Axis => _axis;
        /// <summary>Where the ring lies.</summary>
        public Vector3 Ring => _home + _axis * (Rope - Slack);
        public bool Pulling => _state == State.Pulling;
        public bool Resting => Time.time < _restUntil;
        /// <summary>How far the car has dragged the team (negative: how far they have dragged the car).</summary>
        public float Gain => _gain;
        public float TimeLeft => Pulling ? Mathf.Max(0f, TimeLimit - _t) : 0f;

        /// <summary>The car is hooked on.</summary>
        public event System.Action Hooked;
        /// <summary>The team is over the line and on its face.</summary>
        public event System.Action Won;
        /// <summary>The team has won (true: by the clock; false: they dragged the car back).</summary>
        public event System.Action<bool> Lost;
        /// <summary>The car left the rope (drove off to the side, or its driver got out): nobody won.</summary>
        public event System.Action LetGo;
        /// <summary>A police car has run into the taut rope.</summary>
        public event System.Action<PoliceCar> Tripped;

        /// <summary>How hard the team is pulling (m/s2 on an ordinary car), this long into the tug: a steady hold, and a heave in rhythm.</summary>
        public static float PullAt(float since) => Heaving(since) ? HeavePull : HoldPull;

        /// <summary>Are they heaving just now? (The last part of each beat: the tug begins with a hold.)</summary>
        public static bool Heaving(float since) => Mathf.Repeat(since, HeaveEvery) >= HeaveEvery - HeaveFor;

        /// <summary>What that does to a vehicle of this mass: a heavy one is hard to hold (a light one is no easier than an ordinary car).</summary>
        public static float PullOn(float pull, float mass) => pull * Mathf.Sqrt(OrdinaryCar / Mathf.Max(OrdinaryCar, mass));

        /// <summary>
        /// The pull on the car, for a team pulling this hard on a car that is getting away from them this fast (coming
        /// back to them: negative): the faster it goes the harder they dig in, so nothing is settled in a rush.
        /// </summary>
        public static float Resisting(float pull, float away) => Mathf.Max(0f, pull + Give * away);

        /// <summary>How far the team has been dragged, for a car this far from where the front of the team stood (the rope taut).</summary>
        public static float GainFor(float carAlong) => Mathf.Clamp(carAlong - Rope, -Lose, Win);

        /// <summary>Does a car here (so far from the ring, going this fast the way of the pull) hook on?</summary>
        public static bool Hooks(float fromRing, float speedAlong) => fromRing <= HookRadius && speedAlong >= HookSpeed;

        /// <summary>How far a point is from the stretch of rope between a and b.</summary>
        public static float FromRope(Vector3 a, Vector3 b, Vector3 p)
        {
            a.y = b.y = p.y = 0f;
            var ab = b - a;
            float t = ab.sqrMagnitude > 0.0001f ? Mathf.Clamp01(Vector3.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
            return Vector3.Distance(p, a + ab * t);
        }

        /// <summary>
        /// Where: in a park, the team towards one corner and the pull along one side of it towards the next corner -
        /// clear grass all along the stretch, away from the railway and from everything in avoid. Seeded.
        /// </summary>
        public static bool Place(World world, int seed, IEnumerable<Vector3> avoid, out Vector3 home, out Vector3 axis)
        {
            var rng = new System.Random(seed ^ 0x7069A2);
            home = default;
            axis = Vector3.right;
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
            foreach (var park in parks)
            {
                int first = rng.Next(8);
                for (int k = 0; k < 8; k++)
                {
                    int way = (first + k) % 8;
                    float sx = way % 2 == 0 ? -1f : 1f, sz = way / 2 % 2 == 0 ? -1f : 1f;
                    bool alongX = way / 4 == 0;
                    // (The team in a corner; the pull along the side from there, towards the middle and on.)
                    var h = park + new Vector3(sx * 13f, 0f, sz * 13f);
                    var a = alongX ? Vector3.right * -sx : Vector3.forward * -sz;
                    bool open = !world.NearRail(h, 14f);
                    for (float s = -Spacing * Team; s <= Stretch && open; s += 4f)
                    {
                        var p = h + a * s;
                        open = !World.IsBlocked(p, 3.5f) && !world.IsWater(p, 3f) && world.DistrictAt(p) == District.Park && world.TileAt(World.TileOf(p)) == Tile.Lot
                            && !keep.Exists(o => Vector3.Distance(new Vector3(o.x, 0f, o.z), p) < KeepClear);
                    }
                    if (!open)
                        continue;
                    home = h;
                    axis = a;
                    return true;
                }
            }
            return false;
        }

        public void Init(World world, int seed, IEnumerable<Vector3> avoid)
        {
            if (!Place(world, seed, avoid, out _home, out _axis))
                return;
            _side = Vector3.Cross(Vector3.up, _axis);
            for (float s = -Spacing * Team; s <= Stretch; s += 4f)
                world.ClearScenery(_home + _axis * s, 3.5f);
            var sack = Materials.For(Palette.Hex("D9B77A"));
            var straw = Materials.For(Palette.Hex("E8C84A"));
            var wood = Materials.For(Palette.Hex("8A5A2E"));
            var dark = Materials.For(Palette.Hex("23262E"));
            var white = Materials.For(Palette.Hex("F7F3E8"));
            var red = Materials.For(Palette.Hex("E8323C"));
            var shirts = new[] { Palette.Hex("2F6FD8"), Palette.Hex("E8323C"), Palette.Hex("2FBF71"), Palette.Hex("9B4FE0") };
            // The team: each a post and a cross-piece in an old shirt, a sack head, a straw hat, facing the way the rope runs.
            for (int i = 0; i < Team; i++)
            {
                var d = new GameObject("TugDummy").transform;
                d.SetParent(transform, false);
                var shirt = Materials.For(shirts[i % shirts.Length]);
                Part(d, PrimitiveType.Cube, new Vector3(0f, 0.9f, 0f), new Vector3(0.22f, 1.8f, 0.22f), wood, Quaternion.identity);
                Part(d, PrimitiveType.Cube, new Vector3(0f, 1.45f, 0f), new Vector3(0.9f, 0.9f, 0.5f), shirt, Quaternion.identity);
                foreach (float x in new[] { -1f, 1f })
                    Part(d, PrimitiveType.Cube, new Vector3(x * 0.5f, 1.45f, 0.45f), new Vector3(0.22f, 0.22f, 0.9f), shirt, Quaternion.Euler(18f, 0f, 0f));
                Part(d, PrimitiveType.Sphere, new Vector3(0f, 2.25f, 0f), Vector3.one * 0.75f, sack, Quaternion.identity);
                Part(d, PrimitiveType.Cylinder, new Vector3(0f, 2.62f, 0f), new Vector3(1.25f, 0.04f, 1.25f), straw, Quaternion.identity);
                Part(d, PrimitiveType.Cylinder, new Vector3(0f, 2.78f, 0f), new Vector3(0.62f, 0.16f, 0.62f), straw, Quaternion.identity);
                foreach (float x in new[] { -0.16f, 0.16f })
                    Part(d, PrimitiveType.Sphere, new Vector3(x, 2.3f, 0.34f), Vector3.one * 0.12f, dark, Quaternion.identity);
                d.localScale = Vector3.one * Big;      // (drawn big, to be seen from the air)
                _dummies[i] = d;
            }
            // The rope, the ribbon on it, the ring at its end, and a white line on the grass under where the ribbon starts.
            _rope = Part(transform, PrimitiveType.Cube, Vector3.zero, Vector3.one, Materials.For(Palette.Hex("C9A45A")), Quaternion.identity);
            _ribbon = Part(transform, PrimitiveType.Cube, Vector3.zero, new Vector3(0.12f, 0.7f, 0.5f), red, Quaternion.identity);
            _ring = Part(transform, PrimitiveType.Cylinder, Vector3.zero, new Vector3(1.5f, 0.06f, 1.5f), dark, Quaternion.identity);
            Part(_ring, PrimitiveType.Cylinder, new Vector3(0f, 0.2f, 0f), new Vector3(0.72f, 1f, 0.72f), Materials.For(Palette.Hex("6FBF5A")), Quaternion.identity);     // (the grass showing through it)
            var line = Part(transform, PrimitiveType.Cube, Vector3.zero, new Vector3(6f, 0.02f, 0.3f), white, Quaternion.identity);
            line.SetPositionAndRotation(_home + _axis * (Rope * 0.5f) + Vector3.up * (World.Curb + 0.02f), Quaternion.LookRotation(_axis));
            Exists = true;
            Show(null);
        }

        static Transform Part(Transform parent, PrimitiveType type, Vector3 local, Vector3 size, Material mat, Quaternion rot)
        {
            var go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localRotation = rot;
            go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return go.transform;
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        /// <summary>Where the rope is made fast to the car: at its tail.</summary>
        static Vector3 Hitch(PlayerCar car) => car.transform.position - Flat(car.transform.forward).normalized * 1.8f;

        /// <summary>The front of the team's hands on the rope, as things stand.</summary>
        Vector3 Hands => _home + _axis * _gain + Vector3.up * (World.Curb + 1.3f * Big);

        /// <summary>The team, the rope, the ribbon and the ring where they are just now.</summary>
        void Show(PlayerCar car)
        {
            bool heaving = Pulling && _taut && Heaving(_t);
            for (int i = 0; i < Team; i++)
            {
                // Leaning back on the rope (further on the heave); on their faces when they have been pulled over.
                float lean = _state == State.Down ? Mathf.Lerp(-16f, 86f, Mathf.Clamp01(_fall * 3f - i * 0.25f)) : Pulling && _taut ? (heaving ? -32f : -20f) : -8f;
                _dummies[i].SetPositionAndRotation(_home + _axis * (_gain - i * Spacing) + Vector3.up * World.Curb, Quaternion.LookRotation(_axis) * Quaternion.Euler(lean, 0f, 0f));
            }
            // The rope: from the last dummy's hands, through the front one's, to the car's tail - or to the ring on the grass.
            var from = _home + _axis * (_gain - (Team - 1) * Spacing) + Vector3.up * (World.Curb + 1.3f * Big);
            var ringAt = Ring + Vector3.up * (World.Curb + 0.05f);
            var to = Pulling && car != null ? Hitch(car) + Vector3.up * 0.7f : ringAt;
            var along = to - from;
            _rope.SetPositionAndRotation((from + to) * 0.5f, Quaternion.LookRotation(along.sqrMagnitude > 0.001f ? along : _axis));
            _rope.localScale = new Vector3(0.14f, 0.14f, along.magnitude);
            _ribbon.SetPositionAndRotation(Vector3.Lerp(Hands, to, Mathf.Clamp01(Rope * 0.5f / Mathf.Max(0.1f, Vector3.Distance(Hands, to)))) + Vector3.down * 0.3f, Quaternion.LookRotation(_axis));
            _ring.gameObject.SetActive(!Pulling);
            _ring.position = ringAt;
        }

        /// <summary>The run is over: the team on its feet where it started, the ring on the grass.</summary>
        public void Clear()
        {
            if (!Exists)
                return;
            _state = State.Idle;
            _gain = 0f;
            _taut = false;
            Show(null);
        }

        /// <summary>How long the rope is left alone after a tug that was not won: longer if it tripped anyone (hooking on only to trip the police is not a living).</summary>
        float RestAfter() => _tripped.Count > 0 ? Rests : Rests * 0.5f;

        void End(float rest)
        {
            _restUntil = Time.time + rest;
            _taut = false;
        }

        public void Tick(float dt, PlayerCar car, IReadOnlyList<PoliceCar> police, Vector3? where)
        {
            if (!Exists)
                return;
            bool driving = car != null && !car.Flying && !car.Hidden && !car.IsBoatHull && !car.InCannonFlight;
            switch (_state)
            {
                case State.Down:
                    // On their faces for a while; then up, and back to where they started.
                    _fall += dt;
                    if (!Resting)
                    {
                        _state = State.Idle;
                        _gain = 0f;
                    }
                    break;
                case State.Idle:
                    if (_gain != 0f && !Resting)
                        _gain = 0f;     // (rested: back to the mark)
                    if (!driving || car.Hopping || Resting || !Hooks(Flat(car.transform.position - Ring).magnitude, Vector3.Dot(car.Velocity, _axis)))
                        break;
                    _state = State.Pulling;
                    _t = 0f;
                    _gain = 0f;
                    _taut = false;
                    _tripped.Clear();
                    Sound.Play(Sfx.Thud, Ring, 0.9f, 1.5f);
                    Hooked?.Invoke();
                    break;
                case State.Pulling:
                {
                    var hitch = driving ? Hitch(car) : default;
                    float along = Vector3.Dot(hitch - _home, _axis), aside = Vector3.Dot(hitch - _home, _side);
                    // Off the rope: out of the car, or round to the side of the team.
                    if (!driving || Mathf.Abs(aside) > Wide || along < -Spacing)
                    {
                        _state = State.Idle;
                        End(RestAfter());
                        LetGo?.Invoke();
                        break;
                    }
                    if (!_taut && along >= Rope)
                    {
                        // The rope comes taut with a snatch: whatever speed the car had, the tug starts from a standstill.
                        _taut = true;
                        float running = Vector3.Dot(car.Rb.linearVelocity, _axis);
                        if (running > Snatch)
                            car.Rb.linearVelocity -= _axis * (running - Snatch);
                        car.Cushion(0.5f);
                        Effects.Shake(0.4f);
                        Sound.Play(Sfx.Thud, hitch, 1f, 0.8f);
                    }
                    if (!_taut)
                        break;
                    _t += dt;
                    // The team: a steady pull back along the rope, and a heave in rhythm. Where the car goes, they are dragged - or it is.
                    var back = Flat(Hands - hitch);
                    if (back.sqrMagnitude > 0.01f)
                    {
                        back.Normalize();
                        float pull = PullOn(Resisting(PullAt(_t), -Vector3.Dot(car.Rb.linearVelocity, back)), car.Vehicle != null ? car.Vehicle.Mass : OrdinaryCar);
                        car.Rb.linearVelocity += back * (pull * dt);
                    }
                    if (Heaving(_t) && !Heaving(_t - dt))
                        Sound.Play(Sfx.Thud, _home, 0.5f, 0.7f);
                    _gain = GainFor(along);
                    // A police car into the taut rope: over it goes.
                    if (police != null && _tripped.Count < MostTripped)
                        foreach (var cop in police)
                        {
                            if (cop == null || cop.Flies || cop.IsBoat || cop.IsWrecked || cop.HeldByMagnet || cop.Disabled || cop.Lifted > 1f || _tripped.Contains(cop)
                                || FromRope(Hands, hitch, cop.transform.position) > 1.4f)
                                continue;
                            _tripped.Add(cop);
                            cop.Knock(Flat(cop.transform.forward).normalized * 6f, 0.6f);
                            cop.Disable(StunFor);
                            Sound.Play(Sfx.ImpactHeavy, cop.transform.position, 0.8f, 1.1f);
                            Tripped?.Invoke(cop);
                            if (_tripped.Count >= MostTripped)
                                break;
                        }
                    if (_gain >= Win)
                    {
                        // Over they go.
                        _state = State.Down;
                        _fall = 0f;
                        End(Rests);
                        Sound.Play(Sfx.Jingle, _home, 1f, 1f);
                        Effects.Dust(_home + _axis * _gain, _axis * 3f);
                        Won?.Invoke();
                    }
                    else if (_gain <= -Lose || _t >= TimeLimit)
                    {
                        bool clock = _gain > -Lose;
                        _state = State.Idle;
                        End(RestAfter());
                        // (A car that turned round and drove back to the team was not dragged: it let go.)
                        if (!clock && Vector3.Dot(Flat(car.transform.forward), _axis) < 0f && Vector3.Dot(car.Rb.linearVelocity, _axis) < -HookSpeed)
                            LetGo?.Invoke();
                        else
                            Lost?.Invoke(clock);
                    }
                    break;
                }
            }
            if (where.HasValue && Flat(where.Value - _home).sqrMagnitude < 170f * 170f)
                Show(driving ? car : null);
        }
    }
}
