using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// Pinball in a car park: three fat rubber bumpers down the aisle of a downtown car park, each with a
    /// light on top. Any car that drives into one is flung straight back off it, faster than it came - the
    /// player for points (and a prize for bouncing off all three in a few seconds), a police car into a spin.
    /// Nothing here is a wall: a bumper is a push, worked by this script, so it never costs the player a
    /// heart. Which car park it is comes from the map seed.
    /// </summary>
    public class PinballBumpers : MonoBehaviour
    {
        public const int Bumpers = 3, BounceBonus = 25, MultiballBonus = 150, TiltBonus = 20;
        public const float Radius = 1.1f, Reach = 2.3f, Gap = 6.2f, MinFling = 14f, MaxFling = 30f, Boost = 1.15f, MultiballWindow = 6f, Rearm = 0.4f, CushionFor = 1.2f, PaysEvery = 3f, MultiballEvery = 30f;

        static readonly Color[] Caps = { Palette.Hex("E8323C"), Palette.Hex("F2C230"), Palette.Hex("2F8FD8") };

        class Bumper
        {
            public Vector3 At;
            public Transform T, Light;
            public float Ready, Pulse, LastHit = -99f, Paid = -99f;
            public readonly Dictionary<int, float> Cars = new();        // when each other car may be flung again
        }

        readonly List<Bumper> _bumpers = new();
        static readonly Collider[] Hits = new Collider[12];
        bool _multiballPaid;
        float _multiballReady;

        public bool Exists => _bumpers.Count > 0;
        public Vector3 Centre { get; private set; }
        public int Bounces { get; private set; }
        public Vector3 Position(int i) => _bumpers[i].At;

        /// <summary>The player has been flung by a bumper (which one).</summary>
        public event System.Action<int> Bounced;
        /// <summary>The player has been off all three within a few seconds.</summary>
        public event System.Action Multiball;
        /// <summary>A police car has been flung.</summary>
        public event System.Action<PoliceCar> Tilt;

        /// <summary>Where bumper i stands in a car park whose middle is at lot: in a row down the aisle.</summary>
        public static Vector3 BumperAt(Vector3 lot, int i) => new Vector3(lot.x + (i - (Bumpers - 1) * 0.5f) * Gap, 0f, lot.z);

        /// <summary>
        /// The way a car is flung: straight back off the bumper's face (its speed along the line to the bumper is turned
        /// round), a little faster than it came, never slower than MinFling nor faster than MaxFling.
        /// </summary>
        public static Vector3 Fling(Vector3 velocity, Vector3 awayFromBumper)
        {
            var n = new Vector3(awayFromBumper.x, 0f, awayFromBumper.z).normalized;
            var v = new Vector3(velocity.x, 0f, velocity.z);
            float into = Vector3.Dot(v, n);
            if (into < 0f)
                v -= 2f * into * n;
            float speed = Mathf.Clamp(v.magnitude * Boost, MinFling, MaxFling);
            // (Always mostly away from the bumper, however glancing the touch.)
            var dir = v.sqrMagnitude > 0.01f ? v.normalized : n;
            if (Vector3.Dot(dir, n) < 0.5f)
                dir = (dir + n * 0.8f).normalized;
            return dir * speed;
        }

        /// <summary>Which car park: one away from the start and from everything in avoid. Seeded.</summary>
        public static bool Place(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid, out Vector3 lot)
        {
            var rng = new System.Random(seed ^ 0x9B0BA11);
            var keep = new List<Vector3>();
            if (avoid != null)
                keep.AddRange(avoid);
            var lots = new List<Vector3>(world.ParkingLots);
            for (int i = lots.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (lots[i], lots[j]) = (lots[j], lots[i]);
            }
            foreach (var c in lots)
            {
                var p = new Vector3(c.x, 0f, c.z);
                if (Vector3.Distance(p, start) < 60f || world.NearRail(p, 14f) || keep.Exists(k => Vector3.Distance(new Vector3(k.x, 0f, k.z), p) < 26f))
                    continue;
                lot = p;
                return true;
            }
            lot = default;
            return false;
        }

        public void Init(World world, int seed, Vector3 start, IEnumerable<Vector3> avoid)
        {
            if (!Place(world, seed, start, avoid, out var lot))
                return;
            Centre = lot;
            var rubber = Materials.For(Palette.Hex("2A2D34"));
            var white = Materials.For(Palette.White);
            for (int i = 0; i < Bumpers; i++)
            {
                var b = new Bumper { At = BumperAt(lot, i) };
                b.T = new GameObject("PinballBumper").transform;
                b.T.SetParent(transform, false);
                b.T.position = b.At + Vector3.up * World.Curb;
                // A fat black rubber drum with a white band, a coloured cap and a light on top.
                Part(b.T, new Vector3(0f, 0.6f, 0f), new Vector3(Radius * 2f, 0.6f, Radius * 2f), rubber);
                Part(b.T, new Vector3(0f, 0.75f, 0f), new Vector3(Radius * 2f + 0.12f, 0.14f, Radius * 2f + 0.12f), white);
                Part(b.T, new Vector3(0f, 1.3f, 0f), new Vector3(Radius * 2.3f, 0.12f, Radius * 2.3f), Materials.For(Caps[i]));
                b.Light = Part(b.T, new Vector3(0f, 1.55f, 0f), new Vector3(0.9f, 0.16f, 0.9f), Materials.Emissive(Caps[i], 2.2f));
                b.Light.gameObject.SetActive(false);
                _bumpers.Add(b);
            }
        }

        static Transform Part(Transform parent, Vector3 local, Vector3 size, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go.transform;
        }

        void Ping(Bumper b, int index)
        {
            b.Pulse = 0.25f;
            b.Light.gameObject.SetActive(true);
            Sound.Play(Sfx.Beep, b.At, 0.7f, 1.2f + index * 0.3f);
            Sound.Play(Sfx.Pop, b.At, 0.5f, 0.8f);
            Effects.Sparkle(b.At + Vector3.up * 1.6f, Caps[index], 8, 3f, Vector3.up * 3f);
        }

        public void Tick(float dt, PlayerCar car, Vector3? where)
        {
            if (!Exists)
                return;
            bool near = where.HasValue && new Vector2(where.Value.x - Centre.x, where.Value.z - Centre.z).sqrMagnitude < 90f * 90f;
            for (int index = 0; index < _bumpers.Count; index++)
            {
                var b = _bumpers[index];
                // The rubber gives and springs back; the light stays on for a moment.
                if (b.Pulse > 0f)
                {
                    b.Pulse -= dt;
                    float s = 1f + Mathf.Sin(Mathf.Clamp01(b.Pulse / 0.25f) * Mathf.PI) * 0.3f;
                    b.T.localScale = new Vector3(s, 1f, s);
                    if (b.Pulse <= 0f)
                    {
                        b.T.localScale = Vector3.one;
                        b.Light.gameObject.SetActive(false);
                    }
                }
                if (!near)
                    continue;
                // The player: flung off it, for points.
                if (car != null && !car.Flying && !car.Hidden && !car.IsBoatHull && car.Altitude < 1.5f && Time.time >= b.Ready)
                {
                    var rel = car.transform.position - b.At;
                    rel.y = 0f;
                    if (rel.sqrMagnitude < Reach * Reach && (Vector3.Dot(car.Velocity, rel) < 0f || rel.sqrMagnitude < Radius * Radius))
                    {
                        b.Ready = Time.time + Rearm;
                        car.Rb.linearVelocity = Fling(car.Velocity, rel.sqrMagnitude > 0.01f ? rel : -car.transform.forward);
                        car.Cushion(CushionFor);            // (flung into a parked car or the wall behind: that is the game, not a crash)
                        Ping(b, index);
                        Bounces++;
                        b.LastHit = Time.time;
                        // (It flings every time, but pays only now and then: a car left ping-ponging between two bumpers
                        // would otherwise be a fountain of points.)
                        if (Time.time - b.Paid >= PaysEvery)
                        {
                            b.Paid = Time.time;
                            Bounced?.Invoke(index);
                        }
                        // All three inside the window: multiball (once, until one of them has gone cold again).
                        bool all = true;
                        foreach (var other in _bumpers)
                            all &= Time.time - other.LastHit <= MultiballWindow;
                        if (all && !_multiballPaid && Time.time >= _multiballReady)
                        {
                            _multiballPaid = true;
                            _multiballReady = Time.time + MultiballEvery;
                            Multiball?.Invoke();
                        }
                        else if (!all)
                            _multiballPaid = false;
                    }
                }
                // Everybody else: police cars spin off it, traffic is nudged away.
                int n = Physics.OverlapSphereNonAlloc(b.At + Vector3.up, Reach - 0.3f, Hits, Layers.CarMask, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < n; i++)
                {
                    var body = Hits[i].attachedRigidbody;
                    if (body == null || car != null && body == car.Rb || !body.TryGetComponent(out Car hit))
                        continue;
                    int id = hit.GetHashCode();
                    if (b.Cars.TryGetValue(id, out float again) && Time.time < again)
                        continue;
                    var rel = body.position - b.At;
                    rel.y = 0f;
                    if (Vector3.Dot(body.linearVelocity, rel) >= 0f && rel.sqrMagnitude > Radius * Radius)
                        continue;                               // (already on its way out)
                    b.Cars[id] = Time.time + 1.2f;
                    var fling = Fling(body.linearVelocity, rel.sqrMagnitude > 0.01f ? rel : hit.transform.forward);
                    Ping(b, index);
                    if (hit is PoliceCar cop)
                    {
                        if (cop.Flies || cop.IsWrecked)
                            continue;
                        body.linearVelocity = fling * 0.5f;
                        cop.Knock(fling.normalized * 6f, 0.4f);
                        Tilt?.Invoke(cop);
                    }
                    else
                        body.linearVelocity = fling * 0.6f;
                }
            }
        }
    }
}
