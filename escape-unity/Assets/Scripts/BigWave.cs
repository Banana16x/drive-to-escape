using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// The big wave: every so often a long ridge of water with a white crest rises out of the bay and rolls
    /// along a stretch of open sea before sinking back. Get a boat on to its crest, going its way, and the
    /// wave takes it: it carries the boat along at its own speed, and every second ridden pays; ride it all
    /// the way in and there is more. Steering off the end of the crest, or braking, gets off it. A boat that sits still is simply lifted as the crest goes under it. Nothing here
    /// is solid. Which stretch of sea, and which way the wave runs, comes from the map seed.
    /// </summary>
    public class BigWave : MonoBehaviour
    {
        public const int PerSecond = 6, AllTheWay = 40, MostSeconds = 14;
        public const float Length = 160f, Width = 36f, Speed = 10f, CrestHalf = 4f, Rise = 2f, High = 1.7f, Lift = 1.1f, Push = 30f, Hold = 90f, Interval = 40f, FirstAfter = 15f, MinRide = 2f, FullRide = 0.85f,
            AwakeWithin = 320f, FromOthers = 45f;

        Vector3 _from, _dir, _side;
        Transform _ridge;
        float _timer = FirstAfter, _t = -1f, _ridden;       // _t: seconds since this wave rose (< 0: no wave)
        bool _on, _met;

        public bool Exists { get; private set; }
        /// <summary>Where the wave rises, and the way it runs.</summary>
        public Vector3 From => _from;
        public Vector3 Dir => _dir;
        public bool Rolling => _t >= 0f;
        /// <summary>The middle of the crest just now.</summary>
        public Vector3 Crest => _from + _dir * (Rolling ? Travelled(_t) : 0f);
        /// <summary>Seconds until the next wave (when none is rolling).</summary>
        public float NextIn { get => _timer; set => _timer = value; }
        public float Ridden => _ridden;
        public int Waves { get; private set; }

        /// <summary>A wave has risen.</summary>
        public event System.Action Rose;
        /// <summary>The player's boat is on the crest (the first time on this wave).</summary>
        public event System.Action Caught;
        /// <summary>The wave has sunk back: how many seconds the player rode it, what that pays, and whether it was all the way.</summary>
        public event System.Action<float, int, bool> Sank;

        /// <summary>How long a wave lasts.</summary>
        public static float Life => Length / Speed;

        /// <summary>How far the crest has gone, this long after the wave rose.</summary>
        public static float Travelled(float since) => Mathf.Clamp(since, 0f, Life) * Speed;

        /// <summary>How high the wave stands (0-1), this long after it rose: up over Rise seconds, down again over the last Rise.</summary>
        public static float HeightAt(float since) => since <= 0f || since >= Life ? 0f : Mathf.Clamp01(Mathf.Min(since, Life - since) / Rise);

        /// <summary>Is a boat this far ahead of the crest (behind: negative), and this far along it from its middle, on it?</summary>
        public static bool OnCrest(float ahead, float along) => Mathf.Abs(ahead) < CrestHalf && Mathf.Abs(along) < Width * 0.5f - 1f;

        /// <summary>What riding it for this many seconds pays; all the way in (nearly the wave's whole life) pays extra.</summary>
        public static int PrizeFor(float seconds) =>
            seconds < MinRide ? 0 : PerSecond * Mathf.Min(MostSeconds, Mathf.FloorToInt(seconds)) + (IsAllTheWay(seconds) ? AllTheWay : 0);

        public static bool IsAllTheWay(float seconds) => seconds >= Life * FullRide;

        /// <summary>
        /// Which stretch: a straight line of open sea, east-west, Length long with room for the wave's width either
        /// side of it, no bridge over it, clear of everything in avoid. Seeded.
        /// </summary>
        public static bool Place(World world, int seed, IEnumerable<Vector3> avoid, out Vector3 from, out Vector3 dir)
        {
            var rng = new System.Random(seed ^ 0xB16A7E);
            from = default;
            dir = Vector3.right;
            var keep = new List<Vector3>();
            if (avoid != null)
                keep.AddRange(avoid);
            var spots = new List<Vector3>();
            for (int by = 0; by < World.SeaRows; by++)
                for (int bx = 0; bx < World.BlocksPerSide; bx++)
                {
                    var start = World.BlockCenter(bx, by);
                    start.y = 0f;
                    bool open = true;
                    for (float s = 0f; s <= Length && open; s += 16f)
                        foreach (float k in new[] { -1f, 0f, 1f })
                        {
                            var p = start + Vector3.right * s + Vector3.forward * (k * Width * 0.5f);
                            open &= world.IsBoatWater(p, 3f) && !world.UnderBridge(p) && !keep.Exists(o => Vector3.Distance(new Vector3(o.x, 0f, o.z), p) < FromOthers);
                        }
                    if (open)
                        spots.Add(start);
                }
            if (spots.Count == 0)
                return false;
            from = spots[rng.Next(spots.Count)];
            // (East or west: if west, it rises at the far end of the same stretch.)
            if (rng.Next(2) == 0)
            {
                from += Vector3.right * Length;
                dir = Vector3.left;
            }
            return true;
        }

        public void Init(World world, int seed, IEnumerable<Vector3> avoid)
        {
            if (!Place(world, seed, avoid, out _from, out _dir))
                return;
            _side = Vector3.Cross(Vector3.up, _dir);
            var water = Materials.For(Palette.Hex("7FD4F7"));
            var deep = Materials.For(Palette.Hex("2F86C8"));
            var foam = Materials.For(Palette.Hex("F4FAFF"));
            _ridge = new GameObject("BigWave").transform;
            _ridge.SetParent(transform, false);
            _ridge.rotation = Quaternion.LookRotation(_dir);      // local z: the way it runs; local x: along the crest
            // A long rounded ridge lying across the way it runs, a darker shoulder behind it, a line of foam along the top.
            Part(_ridge, new Vector3(0f, 0f, 0f), new Vector3(2f, Width * 0.5f, 5f), water);
            Part(_ridge, new Vector3(0f, -0.15f, -3f), new Vector3(1.3f, Width * 0.5f, 5f), deep);
            Part(_ridge, new Vector3(0f, 0.9f, 0.6f), new Vector3(0.45f, Width * 0.5f - 0.5f, 0.9f), foam);
            _ridge.gameObject.SetActive(false);
            Exists = true;
        }

        /// <summary>A cylinder lying along the crest (local x): size is its height, half its length, and its depth front to back.</summary>
        static void Part(Transform parent, Vector3 local, Vector3 size, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);       // (the cylinder's axis along local x)
            go.transform.localScale = new Vector3(size.x, size.y, size.z);
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        /// <summary>The run is over: no wave standing in the bay.</summary>
        public void Clear()
        {
            if (!Exists)
                return;
            _t = -1f;
            _on = false;
            _ridge.gameObject.SetActive(false);
        }

        public void Tick(float dt, PlayerCar car, Vector3? where)
        {
            if (!Exists)
                return;
            if (!Rolling)
            {
                _timer -= dt;
                if (_timer > 0f)
                    return;
                _timer = Interval;
                // (Nobody near enough to see it: no wave this time.)
                if (!where.HasValue || Flat(where.Value - (_from + _dir * (Length * 0.5f))).magnitude > AwakeWithin)
                    return;
                _t = 0f;
                _ridden = 0f;
                _on = false;
                _met = false;
                Waves++;
                _ridge.gameObject.SetActive(true);
                Sound.Play(Sfx.Splash, _from, 1f, 0.6f);
                Rose?.Invoke();
            }
            _t += dt;
            float high = HeightAt(_t);
            var crest = Crest;
            _ridge.position = crest + Vector3.up * (World.SeaLevel - 0.3f);
            _ridge.localScale = new Vector3(1f, Mathf.Max(0.05f, high) * High, 1f);
            if (Random.value < dt * 14f * high)
                Effects.Splash(crest + _side * Random.Range(-Width * 0.45f, Width * 0.45f) + _dir * 1.5f, 0.8f);
            // The player's boat on the crest: lifted, helped along, and the seconds counted.
            bool on = false;
            if (car != null && car.IsBoatHull && !car.Flying && !car.Hidden && !car.Hopping && high > 0.3f)
            {
                var rel = car.transform.position - crest;
                on = OnCrest(Vector3.Dot(rel, _dir), Vector3.Dot(rel, _side));
                if (on)
                {
                    car.RideSwell(Lift * high);
                    // (The wave carries a boat that is going its way: up to its own speed, and a little more for one that has
                    // slipped back off the top, to bring it up again.)
                    // (...and a little slower for one that has run ahead of the top, so that it settles on it.)
                    float along = Vector3.Dot(car.Velocity, _dir), carried = Speed - Mathf.Clamp(Vector3.Dot(rel, _dir), -CrestHalf, CrestHalf) * 1.2f;
                    // (Only a boat pointing the wave's way: one cutting across the crest is lifted and nothing more.)
                    bool withIt = Vector3.Dot(Flat(car.transform.forward).normalized, _dir) > 0.8f;
                    if (withIt && along > 1f && along < carried)
                        car.Rb.linearVelocity += _dir * Mathf.Min(Push * dt, carried - along);
                    // (And it holds a boat that would run on over the top - the boats here go flat out unless they are braked -
                    // so that catching it is enough: steer off the end of it, or brake, to get off.)
                    else if (withIt && along > carried)
                        car.Rb.linearVelocity -= _dir * Mathf.Min(Hold * dt, along - carried);
                    // (Riding is going with it: a boat the crest merely passes under, or one crossing it, earns nothing.)
                    if (withIt && along > Speed * 0.6f)
                        _ridden += dt;
                    if (!_met && _ridden > 0.5f)
                    {
                        _met = true;
                        Caught?.Invoke();
                    }
                }
            }
            _on = on;
            if (_t < Life)
                return;
            // It sinks back.
            _t = -1f;
            _on = false;
            _ridge.gameObject.SetActive(false);
            Sank?.Invoke(_ridden, PrizeFor(_ridden), IsAllTheWay(_ridden));
        }
    }
}
