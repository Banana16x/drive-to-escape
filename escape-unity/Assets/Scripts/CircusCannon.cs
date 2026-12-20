using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// The circus cannon in a park: a huge striped barrel on a wheeled carriage with a red loading pad
    /// behind it. Drive onto the pad, the fuse burns for a moment, and the car is fired high over the
    /// rooftops to land on a road a long way off. After each shot it swings round to a new target.
    /// Where it stands and where it aims come from the map's seed, so a daily is the same for everyone.
    /// </summary>
    public class CircusCannon : MonoBehaviour
    {
        public const float FuseTime = 0.9f, Cooldown = 12f, FlightHeight = 20f, MinRange = 110f, MaxRange = 190f, PadRadius = 2.6f;
        public const int FirstShot = 250, LaterShot = 100;
        const float PadBack = 7f, MuzzleAhead = 6.5f, TurnSpeed = 70f, LandingSpeed = 18f;

        World _world;
        System.Random _rng;
        Transform _root, _barrel;
        Vector3 _at, _target, _from;
        Quaternion _aim = Quaternion.identity;
        float _fuse, _ready, _flightT = -1f, _flightTime, _puff, _recoil;
        PlayerCar _loaded;

        public bool Exists { get; private set; }
        public Vector3 Position => _at;
        /// <summary>The middle of the loading pad (it swings round with the cannon).</summary>
        public Vector3 Pad => _at - (_root != null ? _root.forward : Vector3.forward) * PadBack;
        /// <summary>Where the next shot comes down.</summary>
        public Vector3 Target => _target;
        public int Shots { get; private set; }
        /// <summary>A car is on the pad with the fuse burning.</summary>
        public bool Loading => _loaded != null && _flightT < 0f;
        public bool InFlight => _flightT >= 0f;
        /// <summary>Turned to its target and rested: the pad will take a car.</summary>
        public bool Ready => Exists && !Loading && !InFlight && Time.time >= _ready && Quaternion.Angle(_root.rotation, _aim) < 2f;

        /// <summary>A car has rolled onto the pad: the fuse is lit.</summary>
        public event System.Action Lit;
        /// <summary>Bang (the shot number this run, from 1).</summary>
        public event System.Action<int> Fired;
        public event System.Action Landed;

        /// <summary>
        /// Where the cannon goes on this map and where its first shot lands: a corner of a park (the middle is where
        /// the jets and saucers stand), chosen from the seed alone. False if no park has room.
        /// avoid: things already standing in the parks and lots.
        /// </summary>
        public static bool Place(World world, int seed, IEnumerable<Vector3> avoid, out Vector3 at, out Vector3 target, out System.Random rng)
        {
            rng = new System.Random(seed ^ 0x5C1C05);
            at = target = default;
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
                int first = rng.Next(4);
                for (int k = 0; k < 4; k++)
                {
                    int corner = (first + k) % 4;
                    var c = park + new Vector3(corner % 2 == 0 ? -13f : 13f, 0f, corner / 2 == 0 ? -13f : 13f);
                    if (World.IsBlocked(c, 9f) || world.IsWater(c, 9f) || world.NearRail(c, 12f)
                        || keep.Exists(p => Vector3.Distance(new Vector3(p.x, 0f, p.z), c) < 14f))
                        continue;
                    var aim = FindTarget(world, rng, c);
                    if (aim == null)
                        continue;
                    at = c;
                    target = aim.Value;
                    return true;
                }
            }
            return false;
        }

        public void Init(World world, int seed, IEnumerable<Vector3> avoid)
        {
            _world = world;
            if (!Place(world, seed, avoid, out _at, out _target, out _rng))
                return;
            world.ClearScenery(_at, 10f);
            Build();
            _aim = AimAt(_target);
            _root.rotation = _aim;
            Exists = true;
        }

        Vector3? NextTarget() => FindTarget(_world, _rng, _at);

        /// <summary>A stretch of ordinary road a good way off: not a bridge, not by the railway, not the sea.</summary>
        public static Vector3? FindTarget(World world, System.Random rng, Vector3 from)
        {
            for (int tries = 0; tries < 80; tries++)
            {
                float angle = (float)rng.NextDouble() * Mathf.PI * 2f;
                float dist = Mathf.Lerp(MinRange, MaxRange, (float)rng.NextDouble());
                var p = from + new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle)) * dist;
                var tile = World.TileOf(p);
                if (tile.x < 2 || tile.y < 2 || tile.x > World.MapTiles - 3 || tile.y > World.MapTiles - 3)
                    continue;
                var centre = World.TileCenter(tile);
                if (world.TileAt(tile) != Tile.Road || world.IsBridge(tile) || world.NearRail(centre, 8f) || world.IsWater(centre, 3f)
                    || World.IsBlocked(centre, 2.5f))
                    continue;
                return centre;
            }
            return null;
        }

        Quaternion AimAt(Vector3 target)
        {
            var to = target - _at;
            to.y = 0f;
            return to.sqrMagnitude > 0.01f ? Quaternion.LookRotation(to) : Quaternion.identity;
        }

        void Build()
        {
            _root = new GameObject("Cannon").transform;
            _root.SetParent(transform, false);
            _root.position = _at + Vector3.up * 0.05f;
            _root.gameObject.layer = World.WallLayer;
            // The carriage is solid: you go round the cannon, not through it.
            var body = _root.gameObject.AddComponent<BoxCollider>();
            body.center = new Vector3(0f, 1f, 0.6f);
            body.size = new Vector3(3.6f, 2f, 4.6f);
            var red = Palette.Hex("D8322A");
            var gold = Palette.Hex("F2C230");
            var white = Palette.White;
            var dark = Palette.Hex("2A2C33");
            Part(_root, PrimitiveType.Cube, new Vector3(0f, 0.8f, 0.4f), new Vector3(2.6f, 1f, 3.6f), red, Quaternion.identity);
            foreach (float x in new[] { -1f, 1f })
            {
                Part(_root, PrimitiveType.Cylinder, new Vector3(x * 1.6f, 1.25f, 0.2f), new Vector3(2.5f, 0.16f, 2.5f), gold, Quaternion.Euler(0f, 0f, 90f));
                Part(_root, PrimitiveType.Cylinder, new Vector3(x * 1.72f, 1.25f, 0.2f), new Vector3(0.7f, 0.1f, 0.7f), dark, Quaternion.Euler(0f, 0f, 90f));
            }
            // The barrel: pitched up 40 degrees, striped red and white, a gold ring round the muzzle.
            _barrel = new GameObject("Barrel").transform;
            _barrel.SetParent(_root, false);
            _barrel.localPosition = new Vector3(0f, 1.9f, -0.6f);
            _barrel.localRotation = Quaternion.Euler(50f, 0f, 0f);       // (a cylinder's long axis is its Y)
            const float length = 8f, width = 3.3f;
            for (int i = 0; i < 8; i++)
                Part(_barrel, PrimitiveType.Cylinder, new Vector3(0f, (i + 0.5f) * length / 8f, 0f), new Vector3(width, length / 16f, width), i % 2 == 0 ? red : white, Quaternion.identity);
            Part(_barrel, PrimitiveType.Cylinder, new Vector3(0f, length, 0f), new Vector3(width * 1.12f, 0.18f, width * 1.12f), gold, Quaternion.identity);
            Part(_barrel, PrimitiveType.Cylinder, new Vector3(0f, length + 0.1f, 0f), new Vector3(width * 0.86f, 0.12f, width * 0.86f), dark, Quaternion.identity);   // the bore
            Part(_barrel, PrimitiveType.Sphere, new Vector3(0f, -0.2f, 0f), Vector3.one * width * 1.02f, red, Quaternion.identity);                                   // the breech
            // The loading pad behind it: red, a gold ring, a white arrow pointing at the cannon.
            var pad = new Vector3(0f, 0f, -PadBack);
            Part(_root, PrimitiveType.Cylinder, pad + Vector3.up * 0.1f, new Vector3(PadRadius * 2.2f, 0.02f, PadRadius * 2.2f), gold, Quaternion.identity);
            Part(_root, PrimitiveType.Cylinder, pad + Vector3.up * 0.12f, new Vector3(PadRadius * 2f, 0.02f, PadRadius * 2f), red, Quaternion.identity);
            Part(_root, PrimitiveType.Cube, pad + new Vector3(0f, 0.15f, -0.3f), new Vector3(0.7f, 0.02f, 2.2f), white, Quaternion.identity);
            foreach (float x in new[] { -1f, 1f })
                Part(_root, PrimitiveType.Cube, pad + new Vector3(x * 0.55f, 0.15f, 0.75f), new Vector3(0.7f, 0.02f, 1.5f), white, Quaternion.Euler(0f, x * 40f, 0f));
        }

        static void Part(Transform parent, PrimitiveType type, Vector3 local, Vector3 size, Color c, Quaternion rot)
        {
            var go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localRotation = rot;
            go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = Materials.For(c);
        }

        static float Flat(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

        public void Tick(float dt, PlayerCar car)
        {
            if (!Exists)
                return;
            // It swings round to wherever it is aiming next, and the barrel settles after a shot.
            _root.rotation = Quaternion.RotateTowards(_root.rotation, _aim, TurnSpeed * dt);
            _recoil = Mathf.MoveTowards(_recoil, 0f, dt * 2.5f);
            _barrel.localPosition = new Vector3(0f, 1.9f, -0.6f - _recoil * 1.2f);

            if (InFlight)
            {
                // Still the car we fired, and still up there?
                if (car == null || car != _loaded || !car.InCannonFlight)
                {
                    Touchdown(car == _loaded ? car : null);
                    return;
                }
                _flightT += dt / _flightTime;
                // Held to the line from the muzzle to the landing spot (nothing can knock it off course up there, but
                // the engine and the steering would otherwise nudge it): it comes down where the cannon was aimed.
                var p = Vector3.Lerp(_from, _target, Mathf.Clamp01(_flightT));
                car.Rb.position = new Vector3(p.x, car.Rb.position.y, p.z);
                if ((_puff -= dt) <= 0f)
                {
                    _puff = 0.05f;
                    Effects.DamageSmoke(car.transform.position + Vector3.up * car.Altitude, 1);
                }
                return;
            }

            if (Loading)
            {
                // Got out, swapped cars or took off: the fuse fizzles.
                if (car == null || car != _loaded || car.Flying || car.Hopping)
                {
                    _loaded = null;
                    _ready = Time.time + 1.5f;
                    return;
                }
                // Held on the pad while the fuse burns.
                var pad = Pad;
                car.Rb.linearVelocity = Vector3.zero;
                car.Rb.angularVelocity = Vector3.zero;
                car.Rb.position = Vector3.MoveTowards(car.Rb.position, new Vector3(pad.x, car.Rb.position.y, pad.z), 10f * dt);
                if ((_puff -= dt) <= 0f)
                {
                    _puff = 0.06f;
                    Effects.Sparkle(_barrel.position + Vector3.up * 0.9f, Palette.Hex("FFD27A"), 3, 1.5f, Vector3.up * 2f);
                }
                if ((_fuse -= dt) <= 0f)
                    Fire(car);
                return;
            }

            if (car == null || car.Flying || car.Hopping || car.IsBoatHull || car.Hidden || !Ready || Flat(car.transform.position, Pad) > PadRadius)
                return;
            _loaded = car;
            _fuse = FuseTime;
            Sound.Play(Sfx.Rocket, _at, 0.5f, 1.6f);
            Lit?.Invoke();
        }

        void Fire(PlayerCar car)
        {
            var start = _at + _root.forward * MuzzleAhead;
            start.y = car.transform.position.y;
            car.Teleport(start, _root.rotation);
            _from = start;
            float dist = Flat(_target, start);
            _flightTime = Mathf.Clamp(dist / 50f, 2.4f, 3.8f);
            car.Cannonball((_target - start) / _flightTime, FlightHeight, _flightTime);
            if (!car.InCannonFlight)
            {
                // (It could not take off: let it go.)
                _loaded = null;
                _ready = Time.time + Cooldown;
                return;
            }
            _flightT = 0f;
            _recoil = 1f;
            Shots++;
            var muzzle = _barrel.position + _barrel.up * 8f;
            Effects.Fire(muzzle, _barrel.up * 6f, 14, 1.4f);
            for (int i = 0; i < 6; i++)
                Effects.DamageSmoke(muzzle + Random.insideUnitSphere * 1.5f, 3);
            Effects.Shake(0.9f);
            Sound.Play(Sfx.Explosion, _at, 1f, 0.8f);
            Sound.Play(Sfx.Whoosh, null, 0.9f, 0.7f);
            Fired?.Invoke(Shots);
        }

        void Touchdown(PlayerCar car)
        {
            if (car != null)
            {
                // Set down square on the road it was aimed at, rolling along it at a speed it can handle (it came in
                // at an angle and far too fast: left alone it would go straight into the nearest wall).
                var tile = World.TileOf(_target);
                bool eastWest = tile.y % World.Block == 0, northSouth = tile.x % World.Block == 0;
                var flight = _target - _from;
                var along = eastWest && (!northSouth || Mathf.Abs(flight.x) >= Mathf.Abs(flight.z))
                    ? new Vector3(Mathf.Sign(flight.x), 0f, 0f) : new Vector3(0f, 0f, Mathf.Sign(flight.z));
                car.Teleport(new Vector3(_target.x, car.transform.position.y, _target.z), Quaternion.LookRotation(along));
                car.Rb.linearVelocity = along * LandingSpeed;
            }
            _flightT = -1f;
            _loaded = null;
            _ready = Time.time + Cooldown;
            // Round to the next target.
            var next = NextTarget();
            if (next != null)
                _target = next.Value;
            _aim = AimAt(_target);
            Landed?.Invoke();
        }
    }
}
