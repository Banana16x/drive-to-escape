using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// After dark a flying saucer hangs over the middle of a farm field with a beam of light under it.
    /// Drive into the beam: the car is held for a moment, lifted, carried off high over the map with the
    /// saucer above it, and set down on a road a long way away. Then the saucer drifts back to its field.
    /// By day it is not there. The field, and where each ride ends, come from the map's seed.
    /// </summary>
    public class AbductionUfo : MonoBehaviour
    {
        public const float NightFrom = 0.6f, BeamRadius = 3.2f, HoldTime = 0.9f, Rest = 25f, HoverHeight = 14f, CarryHeight = 24f;
        public const int FirstRide = 150, LaterRide = 50;
        const float AwayHeight = 60f, LandingSpeed = 18f;

        World _world;
        System.Random _rng;
        Transform _saucer, _lights, _beam, _pool;
        Material _beamMat, _poolMat;
        Vector3 _spot, _target, _from;
        float _presence, _hold, _ready, _flightT = -1f, _flightTime;
        PlayerCar _held;

        public bool Exists { get; private set; }
        /// <summary>The middle of the beam, on the ground.</summary>
        public Vector3 Spot => _spot;
        /// <summary>Where the next ride ends.</summary>
        public Vector3 Target => _target;
        /// <summary>Over its field with the beam on (it is night and it is not away on a ride).</summary>
        public bool Present => Exists && _presence > 0.95f && _flightT < 0f;
        /// <summary>A car is in the beam, about to be lifted.</summary>
        public bool Holding => _held != null && _flightT < 0f;
        public bool Carrying => _flightT >= 0f;
        public int Rides { get; private set; }

        /// <summary>A car has driven into the beam and is caught.</summary>
        public event System.Action Caught;
        /// <summary>Up and away (the ride number this run, from 1).</summary>
        public event System.Action<int> Abducted;

        /// <summary>
        /// Which field it hangs over: the middle of a farm block, on clear ground, away from everything in avoid; and a
        /// first place to set a car down. False if there is no such field. Seeded.
        /// </summary>
        public static bool Place(World world, int seed, IEnumerable<Vector3> avoid, out Vector3 spot, out Vector3 target, out System.Random rng)
        {
            rng = new System.Random(seed ^ 0x0F0A11E5);
            spot = target = default;
            var keep = new List<Vector3>();
            if (avoid != null)
                keep.AddRange(avoid);
            var farms = new List<Vector3>();
            for (int by = 0; by < World.BlocksPerSide; by++)
                for (int bx = 0; bx < World.BlocksPerSide; bx++)
                {
                    var c = World.BlockCenter(bx, by);
                    c.y = 0f;
                    if (world.DistrictAt(c) == District.Farm)
                        farms.Add(c);
                }
            for (int i = farms.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (farms[i], farms[j]) = (farms[j], farms[i]);
            }
            foreach (var c in farms)
            {
                if (World.IsBlocked(c, 6f) || world.IsWater(c, 8f) || world.NearRail(c, 12f)
                    || keep.Exists(k => Vector3.Distance(new Vector3(k.x, 0f, k.z), c) < 34f))
                    continue;
                var aim = CircusCannon.FindTarget(world, rng, c);
                if (aim == null)
                    continue;
                spot = c;
                target = aim.Value;
                return true;
            }
            return false;
        }

        public void Init(World world, int seed, IEnumerable<Vector3> avoid)
        {
            _world = world;
            if (!Place(world, seed, avoid, out _spot, out _target, out _rng))
                return;
            Build();
            Exists = true;
        }

        void Build()
        {
            _saucer = new GameObject("Saucer").transform;
            _saucer.SetParent(transform, false);
            _saucer.position = _spot + Vector3.up * AwayHeight;
            var hull = Materials.For(Palette.Hex("B8C0CC"));
            var dark = Materials.For(Palette.Hex("5A6270"));
            var dome = Materials.Glow(new Color(0.55f, 1f, 0.9f, 0.75f));
            _domeMat = dome;
            Part(_saucer, PrimitiveType.Sphere, Vector3.zero, new Vector3(11f, 1.9f, 11f), hull);
            Part(_saucer, PrimitiveType.Cylinder, new Vector3(0f, -0.5f, 0f), new Vector3(6.5f, 0.35f, 6.5f), dark);
            Part(_saucer, PrimitiveType.Sphere, new Vector3(0f, 1f, 0f), new Vector3(4.6f, 3.2f, 4.6f), dome);
            // A ring of running lights round the rim.
            _lights = new GameObject("Lights").transform;
            _lights.SetParent(_saucer, false);
            var colours = new[] { Palette.Hex("6BFF7A"), Palette.Hex("4AF0FF"), Palette.Hex("FFE04A"), Palette.Hex("FF4FE0") };
            for (int i = 0; i < 12; i++)
            {
                float a = i * Mathf.PI * 2f / 12f;
                var lamp = Part(_lights, PrimitiveType.Sphere, new Vector3(Mathf.Sin(a), -0.05f, Mathf.Cos(a)) * 5.1f, Vector3.one * 0.7f, null);
                lamp.GetComponent<MeshRenderer>().sharedMaterial = Materials.Emissive(colours[i % colours.Length], 2.5f);
            }
            // The beam, and the pool of light where it meets the ground.
            _beamMat = Materials.Glow(new Color(0.5f, 1f, 0.8f, 0.2f));
            _beam = Part(transform, PrimitiveType.Cylinder, Vector3.zero, Vector3.one, _beamMat);
            _poolMat = Materials.Glow(new Color(0.6f, 1f, 0.85f, 0.45f));
            _pool = Part(transform, PrimitiveType.Cylinder, Vector3.zero, new Vector3(BeamRadius * 2f, 0.02f, BeamRadius * 2f), _poolMat);
            _beam.gameObject.SetActive(false);
            _pool.gameObject.SetActive(false);
        }

        Material _domeMat;

        static Transform Part(Transform parent, PrimitiveType type, Vector3 local, Vector3 size, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            if (mat != null)
                r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return go.transform;
        }

        static float Flat(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

        /// <summary>The beam between the saucer and the ground under it.</summary>
        void ShowBeam(bool on, Vector3 ground)
        {
            if (_beam.gameObject.activeSelf != on)
            {
                _beam.gameObject.SetActive(on);
                _pool.gameObject.SetActive(on);
            }
            if (!on)
                return;
            float top = _saucer.position.y - 0.6f;
            _beam.position = new Vector3(_saucer.position.x, top * 0.5f, _saucer.position.z);
            float pulse = 1f + 0.06f * Mathf.Sin(Time.time * 9f);
            _beam.localScale = new Vector3(BeamRadius * 2f * pulse, top * 0.5f, BeamRadius * 2f * pulse);
            _pool.position = new Vector3(ground.x, 0.4f, ground.z);
        }

        public void Tick(float dt, PlayerCar car, bool night)
        {
            if (!Exists)
                return;
            _lights.Rotate(0f, 120f * dt, 0f, Space.Self);

            if (Carrying)
            {
                // Still the car we took, and still up there?
                if (car == null || car != _held || !car.InCannonFlight)
                {
                    SetDown(car == _held ? car : null);
                    return;
                }
                _flightT += dt / _flightTime;
                var p = Vector3.Lerp(_from, _target, Mathf.Clamp01(_flightT));
                car.Rb.position = new Vector3(p.x, car.Rb.position.y, p.z);
                // The saucer rides above the car, beam on it, all the way.
                _saucer.position = new Vector3(p.x, car.Altitude + 9f, p.z);
                ShowBeam(true, p);
                return;
            }

            // In at dusk, out at dawn - and back to the field after a ride.
            // (After a ride it stays up and away until it will take a car again: a lit beam always means it works.)
            bool wanted = night && Time.time >= _ready || Holding;
            _presence = Mathf.MoveTowards(_presence, wanted ? 1f : 0f, dt / 3f);
            var home = _spot + Vector3.up * Mathf.Lerp(AwayHeight, HoverHeight, Mathf.SmoothStep(0f, 1f, _presence));
            _saucer.position = Vector3.MoveTowards(_saucer.position, home + Vector3.up * (Mathf.Sin(Time.time * 1.4f) * 0.4f), 60f * dt);
            bool overField = _presence > 0.95f && Flat(_saucer.position, _spot) < 1.5f;
            ShowBeam(overField, _spot);

            if (Holding)
            {
                // Got out, swapped cars or drove out of the light: it lets go.
                if (car == null || car != _held || car.Flying || car.Hopping)
                {
                    _held = null;
                    _ready = Time.time + 2f;
                    return;
                }
                car.Rb.linearVelocity = Vector3.zero;
                car.Rb.angularVelocity = Vector3.zero;
                car.Rb.position = Vector3.MoveTowards(car.Rb.position, new Vector3(_spot.x, car.Rb.position.y, _spot.z), 8f * dt);
                car.Rb.rotation *= Quaternion.Euler(0f, 220f * dt, 0f);            // turning slowly in the light
                if (Random.value < dt * 40f)
                    Effects.Sparkle(_spot + new Vector3(Random.Range(-2.5f, 2.5f), Random.Range(0.5f, 6f), Random.Range(-2.5f, 2.5f)), Palette.Hex("A8FFD8"), 1, 0.5f, Vector3.up * 3f);
                if ((_hold -= dt) <= 0f)
                    Lift(car);
                return;
            }

            if (!overField || car == null || car.Flying || car.Hopping || car.Hidden || car.IsBoatHull || Time.time < _ready
                || Flat(car.transform.position, _spot) > BeamRadius)
                return;
            _held = car;
            _hold = HoldTime;
            Sound.Play(Sfx.Portal, _spot, 0.9f, 1.4f);
            Caught?.Invoke();
        }

        void Lift(PlayerCar car)
        {
            var start = new Vector3(_spot.x, car.transform.position.y, _spot.z);
            _from = start;
            float dist = Flat(_target, start);
            _flightTime = Mathf.Clamp(dist / 45f, 2.8f, 4.2f);
            car.Cannonball((_target - start) / _flightTime, CarryHeight, _flightTime);
            if (!car.InCannonFlight)
            {
                _held = null;
                _ready = Time.time + Rest;
                return;
            }
            _flightT = 0f;
            Rides++;
            Sound.Play(Sfx.Whoosh, null, 0.9f, 0.6f);
            Effects.Shake(0.5f);
            Abducted?.Invoke(Rides);
        }

        void SetDown(PlayerCar car)
        {
            if (car != null)
            {
                // Put down square on the road, rolling along it (as the circus cannon does).
                var tile = World.TileOf(_target);
                bool eastWest = tile.y % World.Block == 0, northSouth = tile.x % World.Block == 0;
                var flight = _target - _from;
                var along = eastWest && (!northSouth || Mathf.Abs(flight.x) >= Mathf.Abs(flight.z))
                    ? new Vector3(Mathf.Sign(flight.x), 0f, 0f) : new Vector3(0f, 0f, Mathf.Sign(flight.z));
                car.Teleport(new Vector3(_target.x, car.transform.position.y, _target.z), Quaternion.LookRotation(along));
                car.Rb.linearVelocity = along * LandingSpeed;
            }
            _flightT = -1f;
            _held = null;
            _ready = Time.time + Rest;
            _presence = 0.3f;                   // it climbs away, and comes back down over its field in its own time
            ShowBeam(false, _spot);
            var next = CircusCannon.FindTarget(_world, _rng, _spot);
            if (next != null)
                _target = next.Value;
        }

        void OnDestroy()
        {
            foreach (var m in new[] { _beamMat, _poolMat, _domeMat })
                if (m != null)
                    Destroy(m);
        }
    }
}
